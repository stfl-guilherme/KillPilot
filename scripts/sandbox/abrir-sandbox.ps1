<#
.SYNOPSIS
  Gera o .wsb com os caminhos absolutos desta máquina e abre o Windows Sandbox do KillPilot.

.DESCRIPTION
  Roda no host, sem administrador (o recurso Windows Sandbox já precisa estar habilitado).
  Confere antes: recurso habilitado, instaladores baixados e pacote (.zip) publicado.

.PARAMETER ComRede
  Liga a rede do Sandbox. Por padrão fica DESLIGADA: os instaladores vêm da pasta mapeada.
  Use só se algum instalador (ex.: o Discord) pedir internet; o log da preparação diz isso.

.EXAMPLE
  .\scripts\sandbox\abrir-sandbox.ps1
  .\scripts\sandbox\abrir-sandbox.ps1 -ComRede
#>
[CmdletBinding()]
param([switch]$ComRede)

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$modelo = Join-Path $PSScriptRoot 'killpilot-teste.wsb'
$saida = Join-Path $raiz 'sandbox\killpilot-teste.wsb'
$sandboxExe = Join-Path $env:windir 'System32\WindowsSandbox.exe'

if (-not (Test-Path $sandboxExe)) {
    Write-Host 'O Windows Sandbox não está habilitado. Em um PowerShell como ADMINISTRADOR:' -ForegroundColor Yellow
    Write-Host '  Enable-WindowsOptionalFeature -Online -FeatureName Containers-DisposableClientVM -All'
    Write-Host 'Reinicie o PC quando ele pedir e rode este script de novo.'
    exit 1
}

$falta = @()
if (-not (Test-Path (Join-Path $raiz 'sandbox\instaladores\SHA256SUMS.txt'))) {
    $falta += 'Instaladores não baixados: rode  .\scripts\sandbox\baixar-instaladores.ps1'
}
if (-not (Get-ChildItem (Join-Path $raiz 'artifacts') -Filter 'KillPilot-*.zip' -ErrorAction SilentlyContinue)) {
    $falta += 'Pacote não gerado: rode  .\scripts\publicar.ps1'
}
if ($falta) { $falta | ForEach-Object { Write-Host $_ -ForegroundColor Yellow }; exit 1 }

New-Item -ItemType Directory -Force (Join-Path $raiz 'sandbox\resultados') | Out-Null

$rede = if ($ComRede) { 'Default' } else { 'Disable' }
$xml = (Get-Content $modelo -Raw -Encoding UTF8).Replace('__RAIZ__', [Security.SecurityElement]::Escape($raiz)).Replace('__REDE__', $rede)
Set-Content $saida $xml -Encoding UTF8

Write-Host "Arquivo gerado: $saida (rede: $rede)" -ForegroundColor Green
Write-Host 'Abrindo o Windows Sandbox. LEMBRE: fechar o Sandbox apaga tudo; copie os resultados antes.'
Start-Process $saida
