"""
ItaJobs - testa todos os endpoints da API com requisicoes HTTP de verdade.

Cada bloco abaixo faz UMA chamada e confere o codigo HTTP devolvido:
    r = post("/api/candidato", candidato)        # chama a API
    conferir("Cadastrar candidato", r, 201)      # confere se voltou 201

Uso, na pasta itajobs-backend, com a API rodando:
    python tests/testar_endpoints.py
    python tests/testar_endpoints.py http://localhost:5176     # outro endereco

Nao precisa instalar nada (so Python). O candidato e a empresa temporaria criados aqui sao
apagados no fim. A "Empresa Teste Endpoints" fica no banco, porque a RN09 nao deixa excluir
empresa com vaga no prazo; a vaga de teste dura 1 dia e e apagada na execucao seguinte.

Relatorio (abre sozinho no navegador no fim): TestResults/python/relatorio-endpoints.html
"""
import html
import json
import os
import random
import sys
import time
import urllib.error
import urllib.request
import uuid
import webbrowser
from pathlib import Path

API = sys.argv[1].rstrip("/") if len(sys.argv) > 1 else "http://localhost:5176"
RESULTADOS = Path(__file__).resolve().parent.parent / "TestResults" / "python"
VAGAS_ANTIGAS = RESULTADOS / "vagas-de-teste.json"

SENHA = "Teste@12345"
CEP_ITAJAI = "88301-001"
EMAIL_EMPRESA_FIXA = "empresa.endpoints@exemplo.com"

# Arquivos minimos validos (a API confere o conteudo, nao so a extensao)
PDF = b"%PDF-1.4\n1 0 obj<</Type/Catalog>>endobj\ntrailer<</Root 1 0 R>>\n%%EOF\n"
PNG = bytes.fromhex("89504e470d0a1a0a0000000d4948445200000001000000010806000000"
                    "1f15c4890000000d49444154789c6360000002000154a24f5d0000000049454e44ae426082")

os.system("")  # liga as cores no terminal do Windows
VERDE, VERMELHO, CIANO, CINZA, FIM = "\033[92m", "\033[91m", "\033[96m", "\033[90m", "\033[0m"


# =============================================================================================
# Ferramentas: fazer a chamada HTTP e conferir o resultado
# =============================================================================================
class Resposta:
    def __init__(self, metodo, rota, status, json, ms):
        self.metodo, self.rota, self.status, self.json, self.ms = metodo, rota, status, json, ms


def chamar(metodo, rota, dados=None, token=None, arquivo=None):
    cabecalhos = {"Accept": "application/json"}
    # A API limita 5 logins por minuto por IP; cada chamada finge um IP diferente para nao travar.
    cabecalhos["X-Forwarded-For"] = f"10.0.{random.randint(0, 255)}.{random.randint(1, 254)}"
    if token:
        cabecalhos["Authorization"] = "Bearer " + token

    corpo = None
    if dados is not None:
        corpo = json.dumps(dados).encode()
        cabecalhos["Content-Type"] = "application/json"
    if arquivo is not None:  # envio de arquivo (multipart/form-data, campo "arquivo")
        nome, conteudo, tipo = arquivo
        limite = uuid.uuid4().hex
        corpo = (f'--{limite}\r\nContent-Disposition: form-data; name="arquivo"; filename="{nome}"\r\n'
                 f"Content-Type: {tipo}\r\n\r\n").encode() + conteudo + f"\r\n--{limite}--\r\n".encode()
        cabecalhos["Content-Type"] = "multipart/form-data; boundary=" + limite

    pedido = urllib.request.Request(API + rota, data=corpo, method=metodo, headers=cabecalhos)
    inicio = time.perf_counter()
    try:
        with urllib.request.urlopen(pedido, timeout=30) as r:
            status, bruto = r.status, r.read()
    except urllib.error.HTTPError as erro:  # 4xx e 5xx tambem sao respostas validas para o teste
        status, bruto = erro.code, erro.read()
    ms = (time.perf_counter() - inicio) * 1000
    try:
        conteudo = json.loads(bruto) if bruto else None
    except ValueError:
        conteudo = None  # arquivo (PDF, imagem)
    return Resposta(metodo, rota, status, conteudo, ms)


def get(rota, token=None):                               return chamar("GET", rota, token=token)
def post(rota, dados=None, token=None, arquivo=None):    return chamar("POST", rota, dados, token, arquivo)
def put(rota, dados=None, token=None, arquivo=None):     return chamar("PUT", rota, dados, token, arquivo)
def patch(rota, dados, token=None):                      return chamar("PATCH", rota, dados, token)
def delete(rota, token=None):                            return chamar("DELETE", rota, token=token)


resultados = []
secao_atual = ""


def conferir(descricao, r, esperado):
    """Confere o codigo HTTP. 'esperado' pode ser um numero (201) ou varios aceitos ((401, 503))."""
    aceitos = esperado if isinstance(esperado, tuple) else (esperado,)
    passou = r.status in aceitos
    cor = VERDE if passou else VERMELHO
    esperado_txt = "/".join(map(str, aceitos))
    print(f"  {cor}{'[OK]   ' if passou else '[FALHA]'}{FIM} {descricao:<42} {r.metodo:<6} {r.rota:<50} "
          f"esperado {esperado_txt:<7} obtido {cor}{r.status}{FIM} {CINZA}{r.ms:4.0f} ms{FIM}")
    if not passou and r.json:
        print(f"          {VERMELHO}{r.json}{FIM}")
    resultados.append({"secao": secao_atual, "teste": descricao, "metodo": r.metodo, "rota": r.rota, "esperado": esperado_txt,
                       "obtido": r.status, "passou": passou, "ms": round(r.ms, 1)})


def secao(nome):
    global secao_atual
    secao_atual = nome
    print(f"\n{CIANO}  {nome}{FIM}")


# =============================================================================================
# Dados de teste
# =============================================================================================
def gerar_cpf():
    d = [random.randint(0, 9) for _ in range(9)]
    for _ in range(2):
        resto = sum(n * (len(d) + 1 - i) for i, n in enumerate(d)) * 10 % 11
        d.append(0 if resto == 10 else resto)
    return "".join(map(str, d))


def gerar_cnpj():
    d = [random.randint(0, 9) for _ in range(8)] + [0, 0, 0, 1]
    for pesos in ([5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2], [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]):
        resto = sum(n * p for n, p in zip(d, pesos)) % 11
        d.append(0 if resto < 2 else 11 - resto)
    return "".join(map(str, d))


def email_novo(prefixo):
    return f"{prefixo}.{uuid.uuid4().hex[:10]}@exemplo.com"


def novo_candidato(cpf=None, cep=CEP_ITAJAI, senha=SENHA, email=None):
    return {"nome": "Candidato", "sobrenome": "Teste Endpoints", "cpf": cpf or gerar_cpf(), "senha": senha,
            "endereco": {"cep": cep, "numero": "100"},
            "contato": {"email": email or email_novo("cand"), "telefone": "47999990000"}}


def nova_empresa(email=None, cnpj=None, site=None, nome="Empresa Teste Endpoints"):
    return {"nome": nome, "cnpj": cnpj or gerar_cnpj(), "senha": SENHA, "site": site,
            "ramoAtuacao": "Tecnologia", "descricaoCurta": "Criada pelo teste automatizado de endpoints.",
            "endereco": {"cep": CEP_ITAJAI, "numero": "200"},
            "contato": {"email": email or email_novo("emp"), "telefone": "4733330000"}}


def nova_vaga(id_empresa, prazo_dias=1, salario=2500.0):
    return {"idEmpresa": id_empresa, "cargo": "Vaga de teste automatizado",
            "descricao": "Vaga criada pelo teste de endpoints. Pode ignorar.",
            "salario": salario, "modalidade": "presencial", "tipoContrato": "clt", "jornada": "integral",
            "bairro": "Centro", "palavrasChave": ["teste"], "prazoDias": prazo_dias}


def fazer_login(email, tipo=None):
    r = post("/api/auth/login", {"email": email, "senha": SENHA, "tipo": tipo})
    return r.json["token"] if r.status == 200 else None


# =============================================================================================
# Preparacao
# =============================================================================================
print(f"{CIANO}{'=' * 100}\n  ItaJobs - teste de todos os endpoints   API: {API}   {time.strftime('%d/%m/%Y %H:%M:%S')}\n{'=' * 100}{FIM}")
try:
    get("/api/saude")
except OSError:
    sys.exit(f"{VERMELHO}A API nao respondeu em {API}. Rode 'dotnet run' no backend e tente de novo.{FIM}")
RESULTADOS.mkdir(parents=True, exist_ok=True)
inicio = time.time()

# Empresa fixa, dona da vaga de teste (cria na primeira vez)
token_empresa = fazer_login(EMAIL_EMPRESA_FIXA, "empresa")
if token_empresa is None:
    post("/api/empresa", nova_empresa(email=EMAIL_EMPRESA_FIXA))
    token_empresa = fazer_login(EMAIL_EMPRESA_FIXA, "empresa")
id_empresa = get("/api/auth/me", token_empresa).json["id"]
empresa_fixa = get(f"/api/empresa/{id_empresa}", token_empresa).json

# Apaga as vagas de teste de execucoes anteriores que ja venceram (as no prazo devolvem 409 e ficam)
vagas_no_prazo = []
if VAGAS_ANTIGAS.exists():
    for id_vaga_antiga in json.loads(VAGAS_ANTIGAS.read_text()):
        if delete(f"/api/vaga/{id_vaga_antiga}", token_empresa).status == 409:
            vagas_no_prazo.append(id_vaga_antiga)


# =============================================================================================
# Testes
# =============================================================================================
secao("Saude (RNF03)")
r = get("/api/saude")
conferir("API e banco no ar", r, 200)


secao("Cadastro de candidato (RF01)")
candidato = novo_candidato()
r = post("/api/candidato", candidato)
conferir("Cadastrar candidato", r, 201)
id_candidato = r.json["id"]
email_candidato = candidato["contato"]["email"]

r = post("/api/candidato", novo_candidato(cpf="111.111.111-11"))
conferir("CPF invalido", r, 400)

r = post("/api/candidato", novo_candidato(cpf=candidato["cpf"]))
conferir("CPF repetido", r, 409)

r = post("/api/candidato", novo_candidato(cep="88010-000"))
conferir("CEP fora de Itajai", r, 400)

r = post("/api/candidato", novo_candidato(senha="123"))
conferir("Senha curta", r, 400)


secao("Login e conta (RF03)")
r = post("/api/auth/login", {"email": email_candidato, "senha": SENHA})
conferir("Login do candidato", r, 200)
token_candidato = r.json["token"]

r = post("/api/auth/login", {"email": email_candidato, "senha": "errada123"})
conferir("Senha errada", r, 401)

r = post("/api/auth/login", {"email": "ninguem@exemplo.com", "senha": SENHA})
conferir("E-mail inexistente", r, 401)

r = get("/api/auth/me", token_candidato)
conferir("Usuario logado", r, 200)

r = get("/api/auth/me")
conferir("Sem login", r, 401)

r = get("/api/auth/me", "token.falso.123")
conferir("Token falso", r, 401)

r = put("/api/auth/senha", {"senhaAtual": SENHA, "novaSenha": "Nova@12345"}, token_candidato)
conferir("Trocar senha", r, 204)

r = put("/api/auth/senha", {"senhaAtual": "Nova@12345", "novaSenha": SENHA}, token_candidato)
conferir("Voltar a senha antiga", r, 204)

r = put("/api/auth/senha", {"senhaAtual": "errada123", "novaSenha": "Outra@12345"}, token_candidato)
conferir("Trocar senha com a atual errada", r, 400)

r = post("/api/auth/esqueci-senha", {"email": email_candidato})
conferir("Esqueci a senha", r, 202)

r = post("/api/auth/redefinir-senha", {"token": "token-que-nao-existe", "novaSenha": "Nova@12345"})
conferir("Redefinir senha com token invalido", r, 400)

r = post("/api/auth/google", {"idToken": "falso"})
conferir("Login Google com token falso", r, (401, 503))  # 503 = Google nao configurado no ambiente

r = post("/api/auth/google/vincular", {"idToken": "falso"}, token_candidato)
conferir("Vincular Google com token falso", r, (401, 503))

r = delete("/api/auth/google", token_candidato)
conferir("Desvincular Google sem vinculo", r, 404)


secao("Candidato")
r = get("/api/candidato", token_empresa)
conferir("Listar candidatos (empresa)", r, 200)

r = get("/api/candidato", token_candidato)
conferir("Listar candidatos (candidato)", r, 403)

r = get(f"/api/candidato/{id_candidato}", token_empresa)
conferir("Ver candidato", r, 200)

r = get(f"/api/candidato/{id_candidato}")
conferir("Ver candidato sem login", r, 401)

r = get("/api/candidato/999999", token_empresa)
conferir("Candidato inexistente", r, 404)

candidato["nome"] = "Candidata"
candidato["senha"] = None  # sem senha = mantem a atual
r = put(f"/api/candidato/{id_candidato}", candidato, token_candidato)
conferir("Editar o proprio cadastro", r, 200)

r = put(f"/api/candidato/{id_candidato}", candidato, token_empresa)
conferir("Empresa editando candidato", r, 403)


secao("Empresa (RF02)")
empresa_temporaria = nova_empresa(nome="Empresa Temporaria")
r = post("/api/empresa", empresa_temporaria)
conferir("Cadastrar empresa", r, 201)
id_empresa_temporaria = r.json["id"]

r = post("/api/empresa", nova_empresa(cnpj="11.111.111/1111-11"))
conferir("CNPJ invalido", r, 400)

r = post("/api/empresa", nova_empresa(cnpj=empresa_fixa["cnpj"]))
conferir("CNPJ repetido", r, 409)

r = post("/api/empresa", nova_empresa(email=email_candidato))
conferir("E-mail ja usado por um candidato", r, 409)

r = post("/api/empresa", nova_empresa(site="javascript:alert(1)"))
conferir("Site com javascript: (XSS)", r, 400)

r = get("/api/empresa", token_candidato)
conferir("Listar empresas", r, 200)

r = get(f"/api/empresa/{id_empresa}", token_candidato)
conferir("Ver empresa", r, 200)

r = get("/api/empresa/999999", token_candidato)
conferir("Empresa inexistente", r, 404)

dados_empresa = nova_empresa(email=EMAIL_EMPRESA_FIXA, cnpj=empresa_fixa["cnpj"], site="https://itajobs.exemplo.com")
dados_empresa["senha"] = None
r = put(f"/api/empresa/{id_empresa}", dados_empresa, token_empresa)
conferir("Editar a propria empresa", r, 200)

r = put(f"/api/empresa/{id_empresa}", dados_empresa, token_candidato)
conferir("Candidato editando empresa", r, 403)

token_temporaria = fazer_login(empresa_temporaria["contato"]["email"], "empresa")
r = delete(f"/api/empresa/{id_empresa_temporaria}", token_temporaria)
conferir("Excluir empresa sem vagas", r, 204)


secao("Vagas (RF05, RF09, RF10, RN08, RN09)")
r = post("/api/vaga", nova_vaga(id_empresa), token_empresa)
conferir("Publicar vaga", r, 201)
id_vaga = r.json["id"]
VAGAS_ANTIGAS.write_text(json.dumps(vagas_no_prazo + [id_vaga]))  # para apagar quando vencer

r = post("/api/vaga", nova_vaga(id_empresa, prazo_dias=0), token_empresa)
conferir("Prazo de 0 dias (limite)", r, 400)

r = post("/api/vaga", nova_vaga(id_empresa, prazo_dias=91), token_empresa)
conferir("Prazo de 91 dias (limite)", r, 400)

r = post("/api/vaga", nova_vaga(id_empresa, salario=-10), token_empresa)
conferir("Salario negativo", r, 400)

r = post("/api/vaga", nova_vaga(id_empresa), token_candidato)
conferir("Candidato publicando vaga", r, 403)

r = post("/api/vaga", nova_vaga(id_empresa))
conferir("Publicar vaga sem login", r, 401)

r = get("/api/vaga")
conferir("Buscar vagas (publico)", r, 200)

r = get("/api/vaga?cargo=teste&tipoContrato=clt&tamanhoPagina=5")
conferir("Filtrar por cargo e contrato", r, 200)

r = get("/api/vaga?cargo=%27%20OR%201%3D1%20--")  # cargo = ' OR 1=1 --
conferir("SQL injection na busca", r, 200)

r = get(f"/api/vaga/{id_vaga}")
conferir("Ver vaga", r, 200)

r = get("/api/vaga/999999")
conferir("Vaga inexistente", r, 404)

r = put(f"/api/vaga/{id_vaga}", nova_vaga(id_empresa, salario=2800.0), token_empresa)
conferir("Editar vaga", r, 200)

r = delete(f"/api/vaga/{id_vaga}", token_empresa)
conferir("Excluir vaga no prazo (RN09)", r, 409)


secao("Curriculo (RF04, RF12, RN06, RN13)")
r = post("/api/curriculo", {"idCandidato": id_candidato}, token_candidato)
conferir("Criar curriculo", r, 201)
id_curriculo = r.json["id"]
curriculo = f"/api/curriculo/{id_curriculo}"

r = post("/api/curriculo", {"idCandidato": id_candidato}, token_candidato)
conferir("Criar segundo curriculo", r, 409)

r = get(curriculo, token_candidato)
conferir("Ver curriculo", r, 200)

r = put(curriculo, {"tituloProfissional": "Desenvolvedor", "resumo": "Teste automatizado.",
                    "portfolio": "https://github.com/exemplo", "visibilidade": "publico"}, token_candidato)
conferir("Editar curriculo", r, 200)

r = put(curriculo, {"portfolio": "javascript:alert(1)"}, token_candidato)
conferir("Portfolio com javascript: (XSS)", r, 400)

r = put(curriculo, {"resumo": "invasao"}, token_empresa)
conferir("Empresa editando curriculo", r, 403)


secao("Itens do curriculo")
r = post(f"{curriculo}/experiencias", {"cargo": "Estagiario", "nomeEmpresa": "Porto", "dataInicio": "2024-01-10"}, token_candidato)
conferir("Adicionar experiencia", r, 201)
id_item = r.json["id"]
r = put(f"{curriculo}/experiencias/{id_item}", {"cargo": "Analista", "dataInicio": "2024-01-10"}, token_candidato)
conferir("Editar experiencia", r, 200)
r = delete(f"{curriculo}/experiencias/{id_item}", token_candidato)
conferir("Excluir experiencia", r, 204)
r = delete(f"{curriculo}/experiencias/{id_item}", token_candidato)
conferir("Excluir experiencia inexistente", r, 404)
r = post(f"{curriculo}/experiencias", {"dataInicio": "2024-01-10"}, token_candidato)
conferir("Experiencia sem cargo", r, 400)

r = post(f"{curriculo}/formacoes", {"instituicao": "Univali", "nivel": "superior", "dataInicio": "2022-02-01"}, token_candidato)
conferir("Adicionar formacao", r, 201)
id_item = r.json["id"]
r = put(f"{curriculo}/formacoes/{id_item}", {"instituicao": "Univali", "nivel": "superior", "dataInicio": "2022-02-01", "dataFim": "2026-12-01"}, token_candidato)
conferir("Editar formacao", r, 200)
r = delete(f"{curriculo}/formacoes/{id_item}", token_candidato)
conferir("Excluir formacao", r, 204)

r = post(f"{curriculo}/cursos", {"nome": "Excel", "instituicao": "Senai", "cargaHoraria": 40}, token_candidato)
conferir("Adicionar curso", r, 201)
id_item = r.json["id"]
r = put(f"{curriculo}/cursos/{id_item}", {"nome": "Excel Avancado", "cargaHoraria": 60}, token_candidato)
conferir("Editar curso", r, 200)
r = delete(f"{curriculo}/cursos/{id_item}", token_candidato)
conferir("Excluir curso", r, 204)

r = post(f"{curriculo}/projetos", {"titulo": "ItaJobs", "descricao": "Portal de vagas"}, token_candidato)
conferir("Adicionar projeto", r, 201)
id_item = r.json["id"]
r = put(f"{curriculo}/projetos/{id_item}", {"titulo": "ItaJobs API"}, token_candidato)
conferir("Editar projeto", r, 200)
r = delete(f"{curriculo}/projetos/{id_item}", token_candidato)
conferir("Excluir projeto", r, 204)

r = post(f"{curriculo}/idiomas", {"idioma": "Ingles", "nivel": "intermediario"}, token_candidato)
conferir("Adicionar idioma", r, 201)
id_item = r.json["id"]
r = put(f"{curriculo}/idiomas/{id_item}", {"idioma": "Ingles", "nivel": "avancado"}, token_candidato)
conferir("Editar idioma", r, 200)
r = delete(f"{curriculo}/idiomas/{id_item}", token_candidato)
conferir("Excluir idioma", r, 204)

r = post(f"{curriculo}/habilidades", {"descricao": "Python"}, token_candidato)
conferir("Adicionar habilidade", r, 201)
id_item = r.json["id"]
r = post(f"{curriculo}/habilidades", {"descricao": "Python"}, token_candidato)
conferir("Habilidade repetida", r, 409)
r = delete(f"{curriculo}/habilidades/{id_item}", token_candidato)
conferir("Excluir habilidade", r, 204)


secao("Arquivos do curriculo (PDF e foto)")
r = put(f"{curriculo}/arquivos/pdf", arquivo=("curriculo.pdf", PDF, "application/pdf"), token=token_candidato)
conferir("Enviar PDF", r, 200)

r = put(f"{curriculo}/arquivos/pdf", arquivo=("falso.pdf", b"nao sou um pdf", "application/pdf"), token=token_candidato)
conferir("PDF falso (texto renomeado)", r, 400)

r = put(f"{curriculo}/arquivos/pdf", {}, token_candidato)
conferir("JSON no lugar do arquivo", r, 415)

r = get(f"{curriculo}/arquivos/pdf", token_candidato)
conferir("Baixar PDF", r, 200)

r = put(f"{curriculo}/arquivos/foto", arquivo=("foto.png", PNG, "image/png"), token=token_candidato)
conferir("Enviar foto", r, 200)

r = get(f"{curriculo}/arquivos/foto", token_candidato)
conferir("Baixar foto", r, 200)

r = delete(f"{curriculo}/arquivos/foto", token_candidato)
conferir("Excluir foto", r, 204)

r = get(f"{curriculo}/arquivos/foto", token_candidato)
conferir("Foto inexistente", r, 404)


secao("Candidaturas (RF07, RF08, RN05, RN07)")
candidaturas = f"/api/vaga/{id_vaga}/candidaturas"
r = post(candidaturas, {"idCandidato": id_candidato}, token_candidato)
conferir("Candidatar", r, 201)

r = post(candidaturas, {"idCandidato": id_candidato}, token_candidato)
conferir("Candidatar de novo", r, 409)

r = post(candidaturas, {"idCandidato": id_candidato}, token_empresa)
conferir("Empresa se candidatando", r, 403)

r = post("/api/vaga/999999/candidaturas", {"idCandidato": id_candidato}, token_candidato)
conferir("Candidatar em vaga inexistente", r, 404)

r = get(candidaturas, token_empresa)
conferir("Inscritos da vaga (empresa dona)", r, 200)

r = get(candidaturas, token_candidato)
conferir("Inscritos da vaga (candidato)", r, 403)

r = get(f"/api/candidato/{id_candidato}/candidaturas", token_candidato)
conferir("Minhas candidaturas", r, 200)

r = patch(f"{candidaturas}/{id_candidato}/status", {"status": "emAnalise"}, token_empresa)
conferir("Alterar status para em analise", r, 200)

r = patch(f"{candidaturas}/{id_candidato}/status", {"status": "qualquer"}, token_empresa)
conferir("Status invalido", r, 400)


secao("Curriculo visto pela empresa (RN06, RN13)")
r = get(f"/api/candidato/{id_candidato}/curriculo", token_empresa)
conferir("Empresa le o curriculo do inscrito", r, 200)

r = get(f"{curriculo}/arquivos/pdf", token_empresa)
conferir("Empresa baixa o PDF", r, 200)

r = get(f"/api/candidato/{id_candidato}/curriculo/acessos", token_candidato)
conferir("Candidato ve quem acessou", r, 200)

r = get(f"/api/candidato/{id_candidato}/curriculo")
conferir("Curriculo sem login", r, 401)


secao("Avaliacao da empresa")
avaliacao = f"/api/empresa/{id_empresa}/avaliacoes/{id_candidato}"
r = put(avaliacao, {"nota": 5, "comentario": "Otima"}, token_candidato)
conferir("Avaliar empresa", r, 200)

r = put(avaliacao, {"nota": 6}, token_candidato)
conferir("Nota 6 (vai de 1 a 5)", r, 400)

r = put(avaliacao, {"nota": 5}, token_empresa)
conferir("Empresa se avaliando", r, 403)

r = get(f"/api/empresa/{id_empresa}/avaliacoes", token_candidato)
conferir("Listar avaliacoes", r, 200)

r = delete(avaliacao, token_candidato)
conferir("Excluir avaliacao", r, 204)

r = delete(avaliacao, token_candidato)
conferir("Excluir avaliacao inexistente", r, 404)


secao("Mensagens (RF13, RN12)")
mensagem = {"assunto": "Entrevista", "mensagem": "Ola! Gostariamos de marcar uma entrevista.",
            "chaveIdempotencia": uuid.uuid4().hex}
r = post(f"/api/candidato/{id_candidato}/mensagens", mensagem, token_empresa)
conferir("Enviar mensagem", r, 201)

r = post(f"/api/candidato/{id_candidato}/mensagens", mensagem, token_empresa)
conferir("Reenviar com a mesma chave (sem duplicar)", r, 200)

r = post(f"/api/candidato/{id_candidato}/mensagens", {"assunto": "Oi", "mensagem": "curta"}, token_empresa)
conferir("Mensagem curta demais", r, 400)

r = post(f"/api/candidato/{id_candidato}/mensagens", mensagem, token_candidato)
conferir("Candidato enviando mensagem", r, 403)

r = get(f"/api/empresa/{id_empresa}/mensagens", token_empresa)
conferir("Mensagens enviadas", r, 200)


secao("Comprovante de localizacao (RN11)")
comprovante = f"/api/empresa/{id_empresa}/comprovante"
r = put(comprovante, arquivo=("comprovante.pdf", PDF, "application/pdf"), token=token_empresa)
conferir("Enviar comprovante", r, 200)

r = put(comprovante, arquivo=("comprovante.txt", b"texto", "text/plain"), token=token_empresa)
conferir("Comprovante em .txt", r, 400)

r = put(comprovante, arquivo=("comprovante.pdf", PDF, "application/pdf"), token=token_candidato)
conferir("Candidato enviando comprovante", r, 403)

r = get(comprovante, token_empresa)
conferir("Ver comprovante", r, 200)

r = get(f"{comprovante}/arquivo", token_empresa)
conferir("Baixar comprovante", r, 200)

r = delete(comprovante, token_empresa)
conferir("Excluir comprovante", r, 204)

r = get(comprovante, token_empresa)
conferir("Comprovante inexistente", r, 404)


secao("Imagens da empresa (logo, banner, galeria)")
imagens = f"/api/empresa/{id_empresa}/imagens"
r = put(f"{imagens}/logo", arquivo=("logo.png", PNG, "image/png"), token=token_empresa)
conferir("Enviar logo", r, 200)

r = put(f"{imagens}/logo", arquivo=("logo.png", b"texto", "image/png"), token=token_empresa)
conferir("Logo que nao e imagem", r, 400)

r = get(f"{imagens}/logo")
conferir("Ver logo (publico)", r, 200)

r = put(f"{imagens}/banner", arquivo=("banner.png", PNG, "image/png"), token=token_empresa)
conferir("Enviar banner", r, 200)

r = post(f"{imagens}/galeria", arquivo=("foto.png", PNG, "image/png"), token=token_empresa)
conferir("Adicionar foto na galeria", r, 201)
id_foto = r.json["id"]

r = get(imagens)
conferir("Listar imagens (publico)", r, 200)

r = get(f"{imagens}/galeria/{id_foto}")
conferir("Ver foto da galeria", r, 200)

r = patch(f"{imagens}/galeria/{id_foto}", {"ordem": 2}, token_empresa)
conferir("Mudar ordem da foto", r, 204)

r = delete(f"{imagens}/galeria/{id_foto}", token_candidato)
conferir("Candidato apagando a foto", r, 403)

r = delete(f"{imagens}/galeria/{id_foto}", token_empresa)
conferir("Excluir foto da galeria", r, 204)

r = delete(f"{imagens}/banner", token_empresa)
conferir("Excluir banner", r, 204)

r = delete(f"{imagens}/logo", token_empresa)
conferir("Excluir logo", r, 204)

r = get(f"{imagens}/logo")
conferir("Logo inexistente", r, 404)


secao("Desistencia, encerramento e exclusao")
r = delete(f"{candidaturas}/{id_candidato}", token_candidato)
conferir("Desistir da candidatura", r, 204)

r = post(candidaturas, {"idCandidato": id_candidato}, token_candidato)
conferir("Candidatar de novo apos desistir (RN07)", r, 409)

r = patch(f"/api/vaga/{id_vaga}/status", {"status": "encerrada"}, token_empresa)
conferir("Encerrar vaga", r, 200)

r = patch(f"/api/vaga/{id_vaga}/status", {"status": "encerrada"}, token_candidato)
conferir("Candidato encerrando vaga", r, 403)

r = delete(f"/api/empresa/{id_empresa}", token_empresa)
conferir("Excluir empresa com vaga no prazo (RN09)", r, 409)

r = delete(curriculo, token_candidato)
conferir("Excluir curriculo", r, 204)

r = delete(f"/api/candidato/{id_candidato}", token_empresa)
conferir("Empresa excluindo candidato", r, 403)

r = delete(f"/api/candidato/{id_candidato}", token_candidato)
conferir("Excluir a propria conta", r, 204)

r = get(f"/api/candidato/{id_candidato}", token_empresa)
conferir("Candidato excluido", r, 404)


# =============================================================================================
# Resultado
# =============================================================================================
total = len(resultados)
passaram = sum(1 for t in resultados if t["passou"])
media_ms = sum(t["ms"] for t in resultados) / total
cor = VERDE if passaram == total else VERMELHO
print(f"\n{CIANO}{'=' * 100}{FIM}")
print(f"{cor}  RESULTADO: {passaram} de {total} passaram, {total - passaram} falharam "
      f"({time.time() - inicio:.1f} s, media de {media_ms:.0f} ms por chamada){FIM}")
for t in resultados:
    if not t["passou"]:
        print(f"  {VERMELHO}FALHOU: {t['teste']} - {t['metodo']} {t['rota']} esperado {t['esperado']}, obtido {t['obtido']}{FIM}")

arquivo = RESULTADOS / "endpoints.json"
arquivo.write_text(json.dumps({"data": time.strftime("%d/%m/%Y %H:%M:%S"), "api": API, "total": total,
                               "passaram": passaram, "testes": resultados}, ensure_ascii=False, indent=2),
                   encoding="utf-8")

# Relatorio HTML: resumo + uma tabela por secao, com cada chamada feita
linhas = ""
for t in resultados:
    if not linhas or t["secao"] != secao_da_linha_anterior:
        linhas += f'<tr class="secao"><td colspan="6">{html.escape(t["secao"])}</td></tr>'
        secao_da_linha_anterior = t["secao"]
    status = '<td class="ok">Passou</td>' if t["passou"] else '<td class="falha">FALHOU</td>'
    linhas += (f"<tr><td>{html.escape(t['teste'])}</td><td>{t['metodo']}</td><td><code>{html.escape(t['rota'])}</code></td>"
               f"<td>{t['esperado']}</td><td>{t['obtido']}</td>{status}</tr>")
pagina = f"""<!doctype html><html lang="pt-br"><head><meta charset="utf-8"><title>ItaJobs - teste dos endpoints</title>
<style>body{{font-family:Segoe UI,Arial,sans-serif;margin:24px auto;max-width:1100px;color:#1d2939;padding:0 16px}}
h1{{color:#1f3a5f}}table{{border-collapse:collapse;width:100%;font-size:14px}}th{{background:#1f3a5f;color:#fff;text-align:left}}
th,td{{padding:5px 8px;border:1px solid #d0d5dd}}.secao td{{background:#e4ebf5;font-weight:700;color:#1f3a5f}}
.ok{{color:#1e7b34;font-weight:600}}.falha{{color:#b42318;font-weight:700}}code{{font-size:12px}}
.resumo{{font-size:18px;margin:12px 0 20px}}</style></head><body>
<h1>ItaJobs - teste de todos os endpoints</h1>
<p>API: {html.escape(API)} &middot; executado em {time.strftime('%d/%m/%Y %H:%M:%S')}</p>
<p class="resumo"><b class="{'ok' if passaram == total else 'falha'}">{passaram} de {total} testes passaram</b>
&middot; media de {media_ms:.0f} ms por chamada</p>
<p>Cada linha e uma requisicao HTTP real. O teste passa quando o codigo devolvido e o esperado:
200/201/204 sucesso, 400 dado invalido, 401 sem login, 403 sem permissao, 404 nao existe, 409 regra de negocio.</p>
<table><tr><th>Teste</th><th>Metodo</th><th>Rota</th><th>Esperado</th><th>Obtido</th><th>Resultado</th></tr>{linhas}</table>
</body></html>"""
relatorio = RESULTADOS / "relatorio-endpoints.html"
relatorio.write_text(pagina, encoding="utf-8")
print(f"  Relatorio: {relatorio}")
webbrowser.open(relatorio.as_uri())
sys.exit(0 if passaram == total else 1)
