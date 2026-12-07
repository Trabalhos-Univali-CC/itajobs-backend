"""
ItaJobs - roda os testes unitarios do back-end e mostra a cobertura.

Uso, na pasta itajobs-backend:
    python tests/testar_unitarios.py                # 227 testes unitarios + cobertura (sem banco)
    python tests/testar_unitarios.py --integracao   # + 81 testes de integracao (precisa do PostgreSQL)

Relatorios (abrem sozinhos no navegador no fim):
    TestResults/python/relatorio-unitarios.html   resultado de cada teste + cobertura
    TestResults/python/cobertura/index.html       cobertura linha a linha de cada classe
"""
import html
import os
import re
import shutil
import subprocess
import sys
import time
import webbrowser
from pathlib import Path

# Pastas, sempre relativas a este arquivo (funciona em qualquer computador)
BACKEND = Path(__file__).resolve().parent.parent
PROJETO_DE_TESTES = BACKEND / "tests" / "Itajobs-API.Tests"
RESULTADOS = BACKEND / "TestResults" / "python"
COBERTURA_MINIMA = 60.0

os.system("")  # liga as cores no terminal do Windows
VERDE, VERMELHO, CIANO, FIM = "\033[92m", "\033[91m", "\033[96m", "\033[0m"


def titulo(texto):
    print(f"\n{CIANO}{'=' * 80}\n  {texto}\n{'=' * 80}{FIM}")


def rodar_testes(filtro, com_cobertura=False):
    """Roda o 'dotnet test' e mostra cada teste como [OK] ou [FALHA]. Devolve a lista [(nome, passou)]."""
    comando = ["dotnet", "test", str(PROJETO_DE_TESTES), "-c", "Release", "--nologo",
               "--filter", filtro,
               "--logger", "console;verbosity=normal"]
    if com_cobertura:
        comando += ["--collect:XPlat Code Coverage", "--results-directory", str(RESULTADOS / "bruto")]

    processo = subprocess.Popen(comando, cwd=BACKEND, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                text=True, encoding="utf-8", errors="replace")
    testes = []
    for linha in processo.stdout:
        linha = linha.strip()
        # Linha de resultado do dotnet: "Aprovado Candidatar(vaga: "vencida", esperado: 400) [3 ms]"
        aprovado = re.match(r"^(Aprovado|Passed) (.+) \[.+\]$", linha)
        reprovado = re.match(r"^(Com falha|Failed) (.+) \[.+\]$", linha)
        if aprovado:
            testes.append((aprovado.group(2), True))
            print(f"  {VERDE}[OK]{FIM}    {aprovado.group(2)}")
        elif reprovado:
            testes.append((reprovado.group(2), False))
            print(f"  {VERMELHO}[FALHA]{FIM} {reprovado.group(2)}")
        elif "error CS" in linha:
            print(f"  {VERMELHO}{linha}{FIM}")
    processo.wait()
    return testes


def mostrar_cobertura():
    """Gera o relatorio de cobertura de src/Services (regras de negocio). Devolve (total, [(classe, %)])."""
    arquivo_bruto = next((RESULTADOS / "bruto").rglob("coverage.cobertura.xml"), None)
    if arquivo_bruto is None:
        print("  Arquivo de cobertura nao encontrado.")
        return 0.0, []

    subprocess.run(["dotnet", "tool", "restore"], cwd=BACKEND, capture_output=True)
    subprocess.run(["dotnet", "reportgenerator",
                    f"-reports:{arquivo_bruto}",
                    f"-targetdir:{RESULTADOS / 'cobertura'}",
                    "-reporttypes:Html;TextSummary",
                    "-classfilters:+Itajobs_API.src.Services.*"],
                   cwd=BACKEND, capture_output=True)
    shutil.rmtree(RESULTADOS / "bruto", ignore_errors=True)

    resumo = (RESULTADOS / "cobertura" / "Summary.txt").read_text(encoding="utf-8")
    classes = []
    for linha in resumo.splitlines():
        servico = re.match(r"^\s+Itajobs_API\.src\.Services\.(\w+Service)\s+([\d.,]+)%", linha)
        if servico:
            classes.append((servico.group(1), float(servico.group(2).replace(",", "."))))
            print(f"  {servico.group(1):<32} {servico.group(2)}%")
    total = float(re.search(r"Line coverage:\s*([\d.,]+)%", resumo).group(1).replace(",", "."))
    cor = VERDE if total >= COBERTURA_MINIMA else VERMELHO
    print(f"\n  {cor}Cobertura total: {total:.1f}%  (minimo exigido: {COBERTURA_MINIMA:.0f}%){FIM}")
    return total, classes


def gerar_relatorio(suites, cobertura, classes):
    """Escreve o relatorio HTML com o resultado de cada teste e a cobertura."""
    def linha_teste(nome, passou):
        status = '<td class="ok">Passou</td>' if passou else '<td class="falha">FALHOU</td>'
        return f"<tr><td>{html.escape(nome)}</td>{status}</tr>"

    def linha_classe(nome, pct):
        classe = "ok" if pct >= COBERTURA_MINIMA else "aviso"
        return f'<tr><td>{nome}</td><td class="{classe}">{pct:.1f}%</td></tr>'

    resumo = "".join(f"<tr><td>{nome}</td><td>{len(t)}</td><td class='ok'>{sum(p for _, p in t)}</td>"
                     f"<td class='{'falha' if any(not p for _, p in t) else ''}'>{sum(not p for _, p in t)}</td></tr>"
                     for nome, t in suites)
    detalhes = "".join(f"<h2>{nome} ({len(t)} testes)</h2><table><tr><th>Teste (nome, parametros e resultado esperado)</th>"
                       f"<th>Resultado</th></tr>{''.join(linha_teste(n, p) for n, p in sorted(t))}</table>"
                       for nome, t in suites)
    pagina = f"""<!doctype html><html lang="pt-br"><head><meta charset="utf-8"><title>ItaJobs - testes unitarios</title>
<style>{CSS}</style></head><body>
<h1>ItaJobs - testes unitarios do back-end</h1>
<p>Executado em {time.strftime('%d/%m/%Y %H:%M:%S')}</p>
<table><tr><th>Suite</th><th>Testes</th><th>Passaram</th><th>Falharam</th></tr>{resumo}</table>
<h2>Cobertura das regras de negocio (src/Services): {cobertura:.1f}% <small>(minimo exigido: {COBERTURA_MINIMA:.0f}%)</small></h2>
<p><a href="cobertura/index.html">Abrir a cobertura linha a linha</a></p>
<table><tr><th>Classe</th><th>Cobertura</th></tr>{''.join(linha_classe(c, p) for c, p in classes)}</table>
{detalhes}</body></html>"""
    arquivo = RESULTADOS / "relatorio-unitarios.html"
    arquivo.write_text(pagina, encoding="utf-8")
    return arquivo


CSS = """body{font-family:Segoe UI,Arial,sans-serif;margin:24px auto;max-width:1000px;color:#1d2939;padding:0 16px}
h1{color:#1f3a5f}h2{color:#1f3a5f;margin-top:28px}table{border-collapse:collapse;width:100%;font-size:14px}
th{background:#1f3a5f;color:#fff;text-align:left}th,td{padding:5px 8px;border:1px solid #d0d5dd}
tr:nth-child(even){background:#f2f4f7}.ok{color:#1e7b34;font-weight:600}.falha{color:#b42318;font-weight:700}
.aviso{color:#b54708;font-weight:600}small{color:#667085;font-weight:400}"""


# ---------------------------------------------------------------------------------------------
titulo("1. Testes unitarios (regras de negocio, sem banco)")
suites = [("Unitarios", rodar_testes("FullyQualifiedName~Unitarios", com_cobertura=True))]

titulo("2. Cobertura das regras de negocio (src/Services)")
cobertura, classes = mostrar_cobertura()

if "--integracao" in sys.argv:
    titulo("3. Testes de integracao (API + PostgreSQL)")
    suites.append(("Integracao", rodar_testes("Categoria=Banco")))

titulo("RESULTADO")
for nome, testes in suites:
    falharam = sum(1 for _, passou in testes if not passou)
    print(f"  {nome:<11} {len(testes) - falharam} passaram, {falharam} falharam")
print(f"  Cobertura:  {cobertura:.1f}% (minimo {COBERTURA_MINIMA:.0f}%)")

relatorio = gerar_relatorio(suites, cobertura, classes)
print(f"  Relatorio:  {relatorio}")
webbrowser.open(relatorio.as_uri())

tudo_certo = all(passou for _, testes in suites for _, passou in testes) and cobertura >= COBERTURA_MINIMA
print(f"\n  {VERDE + 'TUDO CERTO' if tudo_certo else VERMELHO + 'ALGO FALHOU'}{FIM}")
sys.exit(0 if tudo_certo else 1)
