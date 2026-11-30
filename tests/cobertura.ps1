# Roda os testes unitarios com cobertura (Coverlet) e gera o relatorio (ReportGenerator).
#
# Uso, na pasta itajobs-backend:
#   pwsh tests/cobertura.ps1              # so os testes unitarios (sem Postgres)
#   pwsh tests/cobertura.ps1 -Completo    # unitarios + integracao com o Postgres (pasta Banco/)
#
# Relatorio em docs/testes/cobertura-unitarios/index.html (ou cobertura-completa/ com -Completo).
# Escopo da porcentagem: Services, Models e Utils, as camadas das regras de negocio.
param([switch]$Completo)

$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
Set-Location $raiz

dotnet tool restore | Out-Null

$execucao = Join-Path "TestResults" (Get-Date -Format "yyyyMMdd-HHmmss")
$filtro = if ($Completo) { @() } else { @("--filter", "Categoria!=Banco") }
$destino = if ($Completo) { "docs/testes/cobertura-completa" } else { "docs/testes/cobertura-unitarios" }
$titulo = if ($Completo) { "ItaJobs API - testes unitarios e de integracao" } else { "ItaJobs API - testes unitarios" }

dotnet test tests/Itajobs-API.Tests -c Release @filtro `
    --collect:"XPlat Code Coverage" `
    --results-directory $execucao `
    --logger "trx;LogFileName=resultado.trx" `
    --logger "console;verbosity=normal"
if ($LASTEXITCODE -ne 0) { throw "Algum teste falhou." }

dotnet reportgenerator `
    "-reports:$execucao/*/coverage.cobertura.xml" `
    "-targetdir:$destino" `
    "-reporttypes:Html;TextSummary;MarkdownSummaryGithub" `
    "-classfilters:+Itajobs_API.src.Services.*;+Itajobs_API.src.Models.*;+Itajobs_API.src.Utils.*" `
    "-title:$titulo"

Get-Content (Join-Path $destino "Summary.txt") -TotalCount 20
Write-Host "`nRelatorio: $destino/index.html"
Write-Host "Resultado dos testes (TRX): $execucao/resultado.trx"
