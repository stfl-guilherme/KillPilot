<#
.SYNOPSIS
  Baixa os instaladores oficiais usados no teste do marco 5 (sem administrador, no host).

.DESCRIPTION
  Usa "winget download" (só baixa, NÃO instala nada). O winget confere o SHA-256 publicado no
  manifesto do pacote e recusa o arquivo se não bater. Para cada pacote também guarda o manifesto
  (.yaml), que mostra os argumentos de instalação silenciosa.

  Saída: sandbox\instaladores\ (fora do git), com um SHA256SUMS.txt que o Sandbox confere de novo
  antes de instalar.

.EXAMPLE
  .\scripts\sandbox\baixar-instaladores.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$destino = Join-Path $raiz 'sandbox\instaladores'

# Id do winget -> nome do arquivo final (o instalar-no-sandbox.ps1 procura por estes nomes).
$pacotes = [ordered]@{
    '7zip.7zip'           = '7zip'
    'VideoLAN.VLC'        = 'vlc'
    'Notepad++.Notepad++' = 'notepadpp'
    'Discord.Discord'     = 'discord'
}

if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
    throw 'winget não encontrado. Instale o "Instalador de Aplicativo" pela Microsoft Store.'
}

New-Item -ItemType Directory -Force $destino | Out-Null
Get-ChildItem $destino -File | Remove-Item -Force

foreach ($id in $pacotes.Keys) {
    $apelido = $pacotes[$id]
    $tmp = Join-Path $destino "_$apelido"
    Write-Host "Baixando $id ..." -ForegroundColor Cyan
    winget download --id $id --exact --source winget --download-directory $tmp `
        --accept-source-agreements --accept-package-agreements
    if ($LASTEXITCODE -ne 0) { throw "winget download falhou para $id (código $LASTEXITCODE)." }

    $instalador = Get-ChildItem $tmp -File | Where-Object { $_.Extension -in '.msi', '.exe' } | Select-Object -First 1
    $manifesto = Get-ChildItem $tmp -File -Filter *.yaml | Select-Object -First 1
    if (-not $instalador) { throw "Nenhum instalador encontrado para $id em $tmp." }

    Move-Item $instalador.FullName (Join-Path $destino ($apelido + $instalador.Extension.ToLower()))
    if ($manifesto) { Move-Item $manifesto.FullName (Join-Path $destino "$apelido.manifesto.yaml") }
    Remove-Item $tmp -Recurse -Force
}

# Hashes para o Sandbox conferir de novo (garante que nada se corrompeu na pasta mapeada).
$linhas = Get-ChildItem $destino -File | Where-Object { $_.Extension -in '.msi', '.exe' } | ForEach-Object {
    "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name
}
$linhas | Set-Content (Join-Path $destino 'SHA256SUMS.txt') -Encoding ascii

Write-Host ''
Write-Host 'Pronto. Arquivos em' $destino -ForegroundColor Green
Get-ChildItem $destino -File | Format-Table Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } } -AutoSize
$linhas
