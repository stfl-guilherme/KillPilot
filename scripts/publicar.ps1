<#
.SYNOPSIS
  Gera o pacote portátil do KillPilot (x64, self-contained, não empacotado) para copiar para a VM.

.DESCRIPTION
  Saída em artifacts\:
    publish\app\      o app (KillPilot.App.exe) com o Windows App SDK e o .NET dentro
    publish\testes\   os testes como executável (para rodar na VM, inclusive o de ACL como administrador)
    KillPilot-<versao>.zip    as duas pastas juntas
    KillPilot-<versao>.zip.sha256

  Não precisa de SDK nem de .NET na VM.

.EXAMPLE
  .\scripts\publicar.ps1
  .\scripts\publicar.ps1 -Versao 0.1.0-vm
#>
[CmdletBinding()]
param(
    [string]$Versao = ('0.1.0-' + (Get-Date -Format 'yyyyMMdd-HHmm')),
    [string]$Configuracao = 'Release',
    [switch]$SemTestes
)

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent $PSScriptRoot
$saida = Join-Path $raiz 'artifacts'
$pastaApp = Join-Path $saida 'publish\app'
$pastaTestes = Join-Path $saida 'publish\testes'
$zip = Join-Path $saida "KillPilot-$Versao.zip"

Write-Host "Versão do pacote: $Versao" -ForegroundColor Cyan

# Limpa só a saída anterior (artifacts\ está no .gitignore).
if (Test-Path $saida) { Remove-Item $saida -Recurse -Force }
New-Item -ItemType Directory -Force $pastaApp | Out-Null

Write-Host '1/3 Publicando o app...' -ForegroundColor Cyan
dotnet publish (Join-Path $raiz 'src\KillPilot.App\KillPilot.App.csproj') `
    -c $Configuracao -r win-x64 --self-contained true `
    -p:PublishReadyToRun=false -p:DebugType=none -p:Version=$Versao `
    -o $pastaApp
if ($LASTEXITCODE -ne 0) { throw 'O publish do app falhou.' }

# Guarda: a Release distribuída NÃO pode ter os modos de verificação (--poc, --captura) nem o escopo de teste.
$dllRelease = [IO.File]::ReadAllBytes((Join-Path $pastaApp 'KillPilot.App.dll'))
foreach ($desloc in 0, 1) {
    $texto = [Text.Encoding]::Unicode.GetString($dllRelease, $desloc, $dllRelease.Length - 2)
    foreach ($proibido in '--poc', '--captura', '--testar-ponto-restauracao') {
        if ($texto.Contains($proibido)) { throw "A build Release contém '$proibido': esses modos só podem existir na build Debug." }
    }
}

# Build Debug do app, SÓ para o scripts\host\verificar-host.ps1 (tem --poc). Fica fora do zip da release.
$pastaDebug = Join-Path $raiz 'artifacts\ferramentas-debug\app'
if (Test-Path (Split-Path $pastaDebug)) { Remove-Item (Split-Path $pastaDebug) -Recurse -Force }
New-Item -ItemType Directory -Force $pastaDebug | Out-Null
Write-Host '1b/3 Publicando o app em Debug (só para o verificar-host, fora do zip)...' -ForegroundColor Cyan
dotnet publish (Join-Path $raiz 'src\KillPilot.App\KillPilot.App.csproj') `
    -c Debug -r win-x64 --self-contained true -p:PublishReadyToRun=false -p:DebugType=none -p:Version=$Versao `
    -o $pastaDebug
if ($LASTEXITCODE -ne 0) { throw 'O publish Debug do app falhou.' }

if (-not $SemTestes) {
    Write-Host '2/3 Publicando os testes...' -ForegroundColor Cyan
    dotnet publish (Join-Path $raiz 'tests\KillPilot.Tests\KillPilot.Tests.csproj') `
        -c $Configuracao -r win-x64 --self-contained true -p:DebugType=none `
        -o $pastaTestes
    if ($LASTEXITCODE -ne 0) { throw 'O publish dos testes falhou.' }
}

Write-Host '3/3 Compactando...' -ForegroundColor Cyan
$commit = (git -C $raiz rev-parse --short HEAD 2>$null)
$sujo = if (git -C $raiz status --porcelain 2>$null) { ' (com alterações não commitadas)' } else { '' }
Set-Content (Join-Path $saida 'publish\VERSAO.txt') "$commit$sujo versão=$Versao" -Encoding ascii
Compress-Archive -Path (Join-Path $saida 'publish\*') -DestinationPath $zip -CompressionLevel Optimal
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash
"$hash  $(Split-Path $zip -Leaf)" | Set-Content "$zip.sha256" -Encoding ascii

$tamanho = '{0:N1} MB' -f ((Get-Item $zip).Length / 1MB)
Write-Host ''
Write-Host "Pronto: $zip ($tamanho)" -ForegroundColor Green
Write-Host "SHA-256: $hash"
Write-Host 'Copie o .zip para a VM, extraia e rode publish\app\KillPilot.App.exe.'
