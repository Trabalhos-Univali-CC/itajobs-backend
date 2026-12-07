"""
ItaJobs - teste de carga: 10.000 usuarios ativos usando o site ao mesmo tempo.

Cada "usuario virtual" navega como uma pessoa de verdade: buscar vagas, filtrar, abrir uma vaga
e ver a sessao, com uma pausa de 1 a 5 s entre os cliques (o tempo de ler a tela). Usuario ativo
ja esta logado (o token de sessao vale horas); 10% deles fazem login ao chegar. Os usuarios chegam
aos poucos durante a rampa e depois ficam todos ativos ao mesmo tempo. O teste mede vazao
(requisicoes por segundo), tempo medio, p95/p99 e erros.

Uso, na pasta itajobs-backend, com a API rodando (de preferencia em Release):
    python tests/testar_carga.py               # 10.000 usuarios (~2 min e meio)
    python tests/testar_carga.py 1000          # outro numero de usuarios

Nao precisa instalar nada (so Python).
Relatorio (abre sozinho no navegador no fim): TestResults/python/relatorio-carga.html
"""
import asyncio
import html
import http.client
import json
import multiprocessing
import os
import random
import sys
import time
import uuid
import webbrowser
from pathlib import Path

# ---------------------------------------------------------------- configuracao do teste
API_HOST, API_PORTA = "127.0.0.1", 8080
USUARIOS = int(sys.argv[1]) if len(sys.argv) > 1 else 10_000
RAMPA_SEGUNDOS = 60          # tempo para todos os usuarios chegarem (ninguem entra no site no mesmo milissegundo)
ATIVOS_SEGUNDOS = 60         # tempo com todos os usuarios ativos ao mesmo tempo
PAUSA_MIN, PAUSA_MAX = 1, 5  # segundos que a pessoa leva entre um clique e outro
PARCELA_QUE_FAZ_LOGIN = 0.10 # 10% fazem login ao chegar; os outros ja estao com a sessao aberta
LIMITE_P95_MS = 800          # criterio de aprovacao (igual ao script k6 do anexo)
LIMITE_ERROS = 0.05          # no maximo 5% de erros
RNF02_MS = 5000              # requisito: responder em ate 5 s
PROCESSOS = max(2, (os.cpu_count() or 8) // 4)   # o gerador de carga se divide em alguns processos

RESULTADOS = Path(__file__).resolve().parent.parent / "TestResults" / "python"
SENHA = "Teste@12345"

os.system("")  # liga as cores no terminal do Windows
VERDE, VERMELHO, CIANO, CINZA, FIM = "\033[92m", "\033[91m", "\033[96m", "\033[90m", "\033[0m"


# =============================================================================================
# Conexao HTTP de um usuario (uma conexao por usuario, reaproveitada como no navegador)
# =============================================================================================
class Conexao:
    def __init__(self, medicoes):
        self.medicoes = medicoes   # lista onde cada requisicao e anotada: (acao, ms, deu_certo, instante)
        self.leitor = self.escritor = None

    async def medir(self, acao, metodo, rota, corpo=None, token=None):
        """Faz a requisicao, cronometra e anota o resultado. Devolve o corpo da resposta em JSON."""
        inicio = time.perf_counter()
        try:
            status, dados = await self.requisicao(metodo, rota, corpo, token)
            deu_certo, detalhe = status < 400, f"HTTP {status}"
        except Exception as erro:
            dados, deu_certo, detalhe = None, False, type(erro).__name__
            self.fechar()  # a conexao caiu: a proxima requisicao abre outra
        self.medicoes.append((acao, (time.perf_counter() - inicio) * 1000, deu_certo, time.time(), detalhe))
        return dados

    async def requisicao(self, metodo, rota, corpo, token):
        if self.escritor is None:
            self.leitor, self.escritor = await asyncio.open_connection(API_HOST, API_PORTA)
        conteudo = json.dumps(corpo).encode() if corpo else b""
        cabecalhos = [f"{metodo} {rota} HTTP/1.1", f"Host: {API_HOST}:{API_PORTA}",
                      "Content-Type: application/json", f"Content-Length: {len(conteudo)}",
                      # o login tem limite de 5 por minuto por IP: cada usuario finge um IP diferente
                      f"X-Forwarded-For: 10.{random.randint(0, 255)}.{random.randint(0, 255)}.{random.randint(1, 254)}"]
        if token:
            cabecalhos.append("Authorization: Bearer " + token)
        self.escritor.write(("\r\n".join(cabecalhos) + "\r\n\r\n").encode() + conteudo)
        await self.escritor.drain()
        return await self.ler_resposta()

    async def ler_resposta(self):
        status = int((await self.leitor.readline()).split()[1])
        tamanho, em_partes = 0, False
        while (linha := await self.leitor.readline()) not in (b"\r\n", b""):
            nome, _, valor = linha.decode("latin-1").partition(":")
            if nome.lower() == "content-length":
                tamanho = int(valor)
            elif nome.lower() == "transfer-encoding" and "chunked" in valor.lower():
                em_partes = True
        if em_partes:  # resposta enviada em pedacos (Transfer-Encoding: chunked)
            corpo = b""
            while (pedaco := int((await self.leitor.readline()).split(b";")[0], 16)) > 0:
                corpo += (await self.leitor.readexactly(pedaco + 2))[:-2]
            while await self.leitor.readline() not in (b"\r\n", b""):
                pass
        else:
            corpo = await self.leitor.readexactly(tamanho)
        try:
            return status, json.loads(corpo) if corpo else None
        except ValueError:
            return status, None

    async def sair(self):
        """Sai do site pedindo para a API fechar a conexao. Quem fecha primeiro fica com a porta presa
        por 2 minutos (TIME_WAIT); se fosse o gerador, as ~16 mil portas de saida do Windows acabariam
        ao rodar o teste de 10 mil duas vezes seguidas."""
        try:
            if self.escritor is not None:
                self.escritor.write(f"GET /api/saude HTTP/1.1\r\nHost: {API_HOST}\r\nConnection: close\r\n\r\n".encode())
                await self.escritor.drain()
                await self.ler_resposta()
                await self.leitor.read()   # espera a API fechar
        except Exception:
            pass
        self.fechar()

    def fechar(self):
        if self.escritor is not None:
            self.escritor.close()
        self.leitor = self.escritor = None


# =============================================================================================
# O usuario virtual: chega, faz login e navega como uma pessoa ate o fim do teste
# =============================================================================================
async def pausa():
    await asyncio.sleep(random.uniform(PAUSA_MIN, PAUSA_MAX))


async def usuario_virtual(chegada, fim, email, token, ids_vagas, medicoes):
    await asyncio.sleep(max(0.0, chegada - time.time()))   # espera a sua vez de entrar no site
    conexao = Conexao(medicoes)

    if random.random() < PARCELA_QUE_FAZ_LOGIN:            # quem nao esta logado faz login primeiro
        login = await conexao.medir("Login", "POST", "/api/auth/login", {"email": email, "senha": SENHA})
        token = login.get("token") if isinstance(login, dict) else token
        await pausa()

    while time.time() < fim:
        await conexao.medir("Buscar vagas", "GET", "/api/vaga")
        await pausa()

        await conexao.medir("Filtrar vagas", "GET", "/api/vaga?tipoContrato=clt&pagina=1&tamanhoPagina=10")
        await pausa()

        await conexao.medir("Abrir uma vaga", "GET", f"/api/vaga/{random.choice(ids_vagas)}")
        await pausa()

        await conexao.medir("Ver minha sessao", "GET", "/api/auth/me", token=token)
        await pausa()
    await conexao.sair()


def processo_gerador(meus_usuarios, inicio, email, token, ids_vagas, fila):
    """Roda em um processo separado: controla uma parte dos usuarios e manda as medicoes para a fila."""
    async def principal():
        medicoes = []
        fim = inicio + RAMPA_SEGUNDOS + ATIVOS_SEGUNDOS
        usuarios = [usuario_virtual(inicio + n / USUARIOS * RAMPA_SEGUNDOS, fim, email, token, ids_vagas, medicoes)
                    for n in meus_usuarios]
        tarefa = asyncio.gather(*usuarios)
        while not tarefa.done():           # a cada segundo, entrega o que foi medido
            await asyncio.sleep(1)
            fila.put(medicoes[:])
            medicoes.clear()
        fila.put(medicoes[:])
        fila.put(None)                      # aviso de que este processo terminou
    asyncio.run(principal())


# =============================================================================================
# Preparacao e limpeza (um candidato so para o teste)
# =============================================================================================
def chamar(metodo, rota, corpo=None, token=None):
    conexao = http.client.HTTPConnection(API_HOST, API_PORTA, timeout=30)
    cabecalhos = {"Content-Type": "application/json"}
    if token:
        cabecalhos["Authorization"] = "Bearer " + token
    conexao.request(metodo, rota, body=json.dumps(corpo) if corpo else None, headers=cabecalhos)
    resposta = conexao.getresponse()
    dados = resposta.read()
    return resposta.status, (json.loads(dados) if dados else None)


def preparar():
    try:
        status, _ = chamar("GET", "/api/saude")
    except OSError:
        sys.exit(f"{VERMELHO}A API nao respondeu em {API_HOST}:{API_PORTA}. Rode 'dotnet run' no backend.{FIM}")
    if status != 200:
        sys.exit(f"{VERMELHO}/api/saude respondeu {status}: o banco esta ligado?{FIM}")

    _, vagas = chamar("GET", "/api/vaga?tamanhoPagina=100")
    ids_vagas = [v["id"] for v in vagas["itens"]] or [1]

    digitos = [random.randint(0, 9) for _ in range(9)]
    for _ in range(2):
        resto = sum(n * (len(digitos) + 1 - i) for i, n in enumerate(digitos)) * 10 % 11
        digitos.append(0 if resto == 10 else resto)
    email = f"carga.{uuid.uuid4().hex[:10]}@exemplo.com"
    status, candidato = chamar("POST", "/api/candidato", {
        "nome": "Usuario", "sobrenome": "Carga", "cpf": "".join(map(str, digitos)), "senha": SENHA,
        "endereco": {"cep": "88301-001", "numero": "1"}, "contato": {"email": email, "telefone": "47999990000"}})
    if status != 201:
        sys.exit(f"Nao consegui criar o usuario de teste: {status} {candidato}")
    _, login = chamar("POST", "/api/auth/login", {"email": email, "senha": SENHA})
    return email, candidato["id"], login["token"], ids_vagas


# =============================================================================================
# Estatisticas
# =============================================================================================
def percentil(valores, p):
    if not valores:
        return 0.0
    ordenados = sorted(valores)
    return ordenados[min(len(ordenados) - 1, int(len(ordenados) * p / 100))]


def resumir(lista, segundos):
    tempos = [m[1] for m in lista]
    erros = sum(1 for m in lista if not m[2])
    return {"requisicoes": len(lista), "vazao": len(lista) / max(segundos, 1e-9),
            "medio": sum(tempos) / max(len(tempos), 1), "p50": percentil(tempos, 50),
            "p95": percentil(tempos, 95), "p99": percentil(tempos, 99), "maximo": max(tempos, default=0),
            "erros": erros, "taxa_erro": erros / max(len(lista), 1)}


def usuarios_ativos(segundos_desde_o_inicio):
    return min(USUARIOS, int(USUARIOS * segundos_desde_o_inicio / RAMPA_SEGUNDOS))


# =============================================================================================
# Relatorio
# =============================================================================================
def gerar_relatorio(geral, todos_ativos, rampa, janelas, por_acao, frases, passou):
    def linha(nome, r):
        return (f"<tr><td>{nome}</td><td>{r['requisicoes']}</td><td>{r['vazao']:.0f}</td><td>{r['medio']:.0f} ms</td>"
                f"<td>{r['p50']:.0f} ms</td><td>{r['p95']:.0f} ms</td><td>{r['p99']:.0f} ms</td><td>{r['taxa_erro']:.2%}</td></tr>")

    maior_p95 = max((j["p95"] for j in janelas), default=1) or 1
    linhas_tempo = "".join(
        f"<tr><td>{j['de']}-{j['ate']} s</td><td>{j['usuarios']}</td><td>{j['vazao']:.0f}</td><td>{j['medio']:.0f} ms</td>"
        f"<td>{j['p95']:.0f} ms<div class='barra' style='width:{max(2, int(j['p95'] / maior_p95 * 100))}%'></div></td>"
        f"<td>{j['taxa_erro']:.2%}</td></tr>" for j in janelas)
    linhas_acoes = "".join(linha(html.escape(acao), r) for acao, r in sorted(por_acao.items(), key=lambda a: -a[1]["p95"]))

    pagina = f"""<!doctype html><html lang="pt-br"><head><meta charset="utf-8"><title>ItaJobs - teste de carga</title>
<style>body{{font-family:Segoe UI,Arial,sans-serif;margin:24px auto;max-width:1000px;color:#1d2939;padding:0 16px}}
h1,h2{{color:#1f3a5f}}table{{border-collapse:collapse;width:100%;font-size:14px}}th{{background:#1f3a5f;color:#fff;text-align:left}}
th,td{{padding:5px 8px;border:1px solid #d0d5dd}}tr:nth-child(even){{background:#f2f4f7}}
.ok{{color:#1e7b34;font-weight:600}}.falha{{color:#b42318;font-weight:700}}.resumo{{font-size:18px;margin:12px 0 20px}}
.barra{{height:6px;background:#2e90fa;border-radius:3px;margin-top:3px}}li{{margin:6px 0}}</style></head><body>
<h1>ItaJobs - teste de carga com {USUARIOS:,} usuarios ativos</h1>
<p>API: http://{API_HOST}:{API_PORTA} &middot; executado em {time.strftime('%d/%m/%Y %H:%M:%S')}</p>
<p class="resumo"><b class="{'ok' if passou else 'falha'}">{'Aprovado' if passou else 'Reprovado'}</b>
&middot; com todos os {USUARIOS:,} usuarios ativos: p95 de <b>{todos_ativos['p95']:.0f} ms</b>,
{todos_ativos['vazao']:.0f} requisicoes/s, {todos_ativos['taxa_erro']:.2%} de erros
&middot; criterio: p95 abaixo de {LIMITE_P95_MS} ms e menos de {LIMITE_ERROS:.0%} de erros</p>
<p>Os usuarios chegam aos poucos durante {RAMPA_SEGUNDOS} s (rampa) e depois ficam todos ativos por {ATIVOS_SEGUNDOS} s.
Cada um repete: buscar vagas, filtrar vagas, abrir uma vaga e ver a sessao, com {PAUSA_MIN} a {PAUSA_MAX} s
de pausa entre os cliques. Usuario ativo ja esta logado (a sessao vale horas); {PARCELA_QUE_FAZ_LOGIN:.0%} fazem login ao chegar. <b>p95</b> = 95% das respostas vieram abaixo desse tempo.
API e gerador de carga rodaram na mesma maquina ({os.cpu_count()} nucleos).</p>
<h2>Resumo</h2>
<table><tr><th>Fase</th><th>Requisicoes</th><th>Vazao (req/s)</th><th>Medio</th><th>p50</th><th>p95</th><th>p99</th><th>Erros</th></tr>
{linha(f"Rampa (0 a {USUARIOS:,} usuarios)", rampa)}{linha(f"Todos os {USUARIOS:,} ativos", todos_ativos)}{linha("Teste inteiro", geral)}</table>
<h2>Analise</h2><ul>{''.join(f'<li>{html.escape(f)}</li>' for f in frases)}</ul>
<h2>Linha do tempo (a cada 10 s)</h2>
<table><tr><th>Tempo</th><th>Usuarios ativos</th><th>Vazao (req/s)</th><th>Medio</th><th>p95</th><th>Erros</th></tr>{linhas_tempo}</table>
<h2>Tempo de cada acao (teste inteiro)</h2>
<table><tr><th>Acao</th><th>Requisicoes</th><th>Vazao (req/s)</th><th>Medio</th><th>p50</th><th>p95</th><th>p99</th><th>Erros</th></tr>{linhas_acoes}</table>
</body></html>"""
    arquivo = RESULTADOS / "relatorio-carga.html"
    arquivo.write_text(pagina, encoding="utf-8")
    return arquivo


# =============================================================================================
# Execucao
# =============================================================================================
def main():
    total_segundos = RAMPA_SEGUNDOS + ATIVOS_SEGUNDOS
    print(f"{CIANO}{'=' * 100}\n  ItaJobs - teste de carga: {USUARIOS:,} usuarios ativos   "
          f"(rampa {RAMPA_SEGUNDOS} s + {ATIVOS_SEGUNDOS} s com todos ativos)   {time.strftime('%d/%m/%Y %H:%M:%S')}\n{'=' * 100}{FIM}")
    RESULTADOS.mkdir(parents=True, exist_ok=True)
    email, id_candidato, token, ids_vagas = preparar()

    # Divide os usuarios entre os processos geradores (usuario 0, 4, 8... no primeiro; 1, 5, 9... no segundo...)
    inicio = time.time() + 2
    fila = multiprocessing.Queue()
    processos = [multiprocessing.Process(target=processo_gerador,
                                         args=(range(p, USUARIOS, PROCESSOS), inicio, email, token, ids_vagas, fila))
                 for p in range(PROCESSOS)]
    for p in processos:
        p.start()

    # Painel ao vivo: recebe as medicoes e mostra um resumo a cada 5 s
    medicoes, terminados, proximo_painel = [], 0, inicio + 5
    try:
        while terminados < PROCESSOS:
            lote = fila.get()
            if lote is None:
                terminados += 1
                continue
            medicoes.extend(lote)
            if time.time() >= proximo_painel:
                agora = time.time()
                ultimos = [m for m in medicoes if m[3] >= agora - 5]
                r = resumir(ultimos, 5)
                print(f"  [{agora - inicio:4.0f}s] {usuarios_ativos(agora - inicio):>6,} usuarios ativos | "
                      f"{r['vazao']:6.0f} req/s | medio {r['medio']:5.0f} ms | p95 {r['p95']:6.0f} ms | erros {r['erros']}")
                proximo_painel = agora + 5
    finally:
        for p in processos:
            p.join()
        chamar("DELETE", f"/api/candidato/{id_candidato}", token=token)   # apaga o usuario de teste

    # Numeros finais
    rampa = [m for m in medicoes if m[3] < inicio + RAMPA_SEGUNDOS]
    todos = [m for m in medicoes if m[3] >= inicio + RAMPA_SEGUNDOS]
    r_geral = resumir(medicoes, total_segundos)
    r_rampa = resumir(rampa, RAMPA_SEGUNDOS)
    r_todos = resumir(todos, ATIVOS_SEGUNDOS)
    janelas = []
    for de in range(0, total_segundos, 10):
        janela = [m for m in medicoes if inicio + de <= m[3] < inicio + de + 10]
        janelas.append({**resumir(janela, 10), "de": de, "ate": de + 10, "usuarios": usuarios_ativos(de + 10)})
    por_acao = {acao: resumir([m for m in medicoes if m[0] == acao], total_segundos)
                for acao in dict.fromkeys(m[0] for m in medicoes)}
    passou = r_todos["p95"] < LIMITE_P95_MS and r_geral["taxa_erro"] < LIMITE_ERROS

    acao_lenta, lenta = max(por_acao.items(), key=lambda a: a[1]["p95"])
    frases = [
        f"RNF02 (resposta em ate 5 s): {'atendido' if r_geral['p95'] < RNF02_MS else 'NAO atendido'}. "
        f"Com os {USUARIOS:,} usuarios ativos, 95% das respostas vieram em ate {r_todos['p95']:.0f} ms "
        f"(media de {r_todos['medio']:.0f} ms).",
        f"Vazao com todos ativos: {r_todos['vazao']:.0f} requisicoes por segundo, com {r_geral['erros']} erros "
        f"em {r_geral['requisicoes']:,} requisicoes ({r_geral['taxa_erro']:.2%}).",
        f"Acao mais lenta: {acao_lenta} (p95 {lenta['p95']:.0f} ms)."
        + (" O login calcula o hash PBKDF2 da senha, lento de proposito para dificultar ataque de forca bruta."
           if acao_lenta == "Login" else ""),
        f"Criterio do teste (p95 < {LIMITE_P95_MS} ms e erros < {LIMITE_ERROS:.0%}): {'aprovado' if passou else 'reprovado'}.",
    ]

    print(f"\n{CIANO}{'=' * 100}\n  RESULTADO\n{'=' * 100}{FIM}")
    print(f"  {'Fase':<28} {'Requisicoes':>12} {'Vazao':>10} {'Medio':>9} {'p95':>9} {'p99':>9} {'Erros':>8}")
    for nome, r in ((f"Rampa (0 a {USUARIOS:,})", r_rampa), (f"Todos os {USUARIOS:,} ativos", r_todos), ("Teste inteiro", r_geral)):
        print(f"  {nome:<28} {r['requisicoes']:>12,} {r['vazao']:>6.0f}/s {r['medio']:>6.0f} ms {r['p95']:>6.0f} ms "
              f"{r['p99']:>6.0f} ms {r['taxa_erro']:>8.2%}")
    print()
    for frase in frases:
        print(f"  - {frase}")
    tipos_de_erro = {}
    for m in medicoes:
        if not m[2]:
            tipos_de_erro[(m[0], m[4])] = tipos_de_erro.get((m[0], m[4]), 0) + 1
    for (acao, detalhe), quantidade in sorted(tipos_de_erro.items(), key=lambda e: -e[1]):
        print(f"  {CINZA}erro: {acao} -> {detalhe}: {quantidade}{FIM}")
    print(f"\n  {VERDE + 'APROVADO' if passou else VERMELHO + 'REPROVADO'}{FIM}")

    (RESULTADOS / "carga.json").write_text(json.dumps(
        {"data": time.strftime("%d/%m/%Y %H:%M:%S"), "usuarios": USUARIOS, "rampa": r_rampa, "todos_ativos": r_todos,
         "geral": r_geral, "linha_do_tempo": janelas, "por_acao": por_acao}, ensure_ascii=False, indent=2), encoding="utf-8")
    relatorio = gerar_relatorio(r_geral, r_todos, r_rampa, janelas, por_acao, frases, passou)
    print(f"  Relatorio: {relatorio}")
    webbrowser.open(relatorio.as_uri())
    sys.exit(0 if passou else 1)


if __name__ == "__main__":   # obrigatorio no Windows por causa dos processos geradores
    main()
