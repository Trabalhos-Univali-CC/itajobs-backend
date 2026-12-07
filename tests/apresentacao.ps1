# Roteiro da apresentacao: roda os testes ao vivo e abre os relatorios.
#
# Uso, na pasta itajobs-backend:
#   pwsh tests/apresentacao.ps1             # unitarios + integracao (API + PostgreSQL) + relatorios
#   pwsh tests/apresentacao.ps1 -SemBanco   # so os unitarios, se o Postgres nao estiver disponivel
#
# Abre no navegador:
#   - docs/testes/cobertura-unitarios/index.html: cobertura das regras de negocio (src/Services)
param([switch]$SemBanco)

$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
Set-Location $raiz
dotnet tool restore | Out-Null

$execucao = Join-Path "TestResults" ("apresentacao-" + (Get-Date -Format "yyyyMMdd-HHmmss"))
$relatorios = "docs/testes"

function Titulo($texto) {
    Write-Host ""
    Write-Host ("=" * 78) -ForegroundColor DarkCyan
    Write-Host "  $texto  ($(Get-Date -Format 'dd/MM/yyyy HH:mm:ss'))" -ForegroundColor Cyan
    Write-Host ("=" * 78) -ForegroundColor DarkCyan
}

Titulo "1/4  Compilando a API e os testes"
dotnet build tests/Itajobs-API.Tests -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "Falha na compilacao." }

Titulo "2/4  Testes UNITARIOS (regras de negocio, sem banco)"
dotnet test tests/Itajobs-API.Tests -c Release --no-build --nologo `
    --filter "Categoria!=Banco" `
    --collect:"XPlat Code Coverage" `
    --results-directory "$execucao/unitarios" `
    --logger "console;verbosity=normal" `
    --logger "trx;LogFileName=unitarios.trx"
$falhouUnit = $LASTEXITCODE -ne 0
$trx = @("$execucao/unitarios/unitarios.trx")

if (-not $SemBanco) {
    Titulo "3/4  Testes de INTEGRACAO (API HTTP + PostgreSQL real)"
    dotnet test tests/Itajobs-API.Tests -c Release --no-build --nologo `
        --filter "Categoria=Banco" `
        --results-directory "$execucao/integracao" `
        --logger "console;verbosity=normal" `
        --logger "trx;LogFileName=integracao.trx"
    $falhouInteg = $LASTEXITCODE -ne 0
    $trx += "$execucao/integracao/integracao.trx"
}

Titulo "4/4  Relatorios"
dotnet reportgenerator `
    "-reports:$execucao/unitarios/*/coverage.cobertura.xml" `
    "-targetdir:$relatorios/cobertura-unitarios" `
    "-historydir:$relatorios/cobertura-historico" `
    "-reporttypes:Html;TextSummary" `
    "-classfilters:+Itajobs_API.src.Services.*" `
    "-title:ItaJobs API - cobertura das regras de negocio" | Out-Null
Get-Content "$relatorios/cobertura-unitarios/Summary.txt" | Select-Object -First 12

if (-not $env:SEM_NAVEGADOR) {
    Start-Process (Resolve-Path "$relatorios/cobertura-unitarios/index.html").Path
}

if ($falhouUnit -or $falhouInteg) { Write-Host "`nATENCAO: algum teste falhou (veja o relatorio)." -ForegroundColor Red; exit 1 }
Write-Host "`nPronto. Relatorios abertos no navegador." -ForegroundColor Green
