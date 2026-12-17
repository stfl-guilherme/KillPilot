<#
.SYNOPSIS
  Verificação única no seu PC (host), como ADMINISTRADOR. Grava tudo em resultados\host\ para eu ler.

.DESCRIPTION
  1) habilita o Windows Sandbox, se ainda não estiver (e diz se precisa reiniciar);
  2) roda a PoC do registro sem interface (--poc): cria, confere (64 bits, 32 bits, reg.exe, VirtualStore),
     apaga pela classe única, restaura e apaga de novo, só nas chaves "KillPilotTeste";
  3) roda o teste do ponto de restauração DUAS vezes seguidas (esperado: criado, depois limite de frequência);
  4) roda a suíte de testes elevada e confere que os testes de executor real foram PULADOS
     ("elevado fora do Sandbox"), isto é, que a proteção extra funciona.

  Pré-requisito: o pacote publicado em artifacts\publish\ (eu gero com scripts\publicar.ps1).
  Não remove nenhum programa. Não altera configurações do Windows, exceto habilitar o recurso Sandbox (passo 1).

.EXAMPLE
  # PowerShell como administrador, na raiz do repositório:
  .\scripts\host\verificar-host.ps1
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$raiz = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$resultados = Join-Path $raiz 'resultados\host'
$app = Join-Path $raiz 'artifacts\ferramentas-debug\app\KillPilot.App.exe'
$testes = Join-Path $raiz 'artifacts\publish\testes\KillPilot.Tests.exe'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Abra o PowerShell como ADMINISTRADOR e rode de novo.' -ForegroundColor Red
    exit 1
}
foreach ($arquivo in $app, $testes) {
    if (-not (Test-Path $arquivo)) { Write-Host "Não encontrei $arquivo. Peça para eu rodar scripts\publicar.ps1 antes." -ForegroundColor Red; exit 1 }
}

if (Test-Path $resultados) { Remove-Item $resultados -Recurse -Force }
New-Item -ItemType Directory -Force $resultados | Out-Null
$versaoArq = Join-Path $raiz 'artifacts\publish\VERSAO.txt'
$resumo = [ordered]@{
    quando = (Get-Date).ToString('s')
    versaoDoPacote = $(if (Test-Path $versaoArq) { (Get-Content $versaoArq -Raw).Trim() } else { 'desconhecida' })
    windows = (Get-CimInstance Win32_OperatingSystem).Caption
}
function Etapa([string]$t) { Write-Host ''; Write-Host "== $t" -ForegroundColor Cyan }
function LerJson([string]$arquivo) { if (Test-Path $arquivo) { Get-Content $arquivo -Raw | ConvertFrom-Json } else { $null } }

# ------------------------------------------------------------ 1) Windows Sandbox
Etapa '1/4 Windows Sandbox'
$feature = Get-WindowsOptionalFeature -Online -FeatureName 'Containers-DisposableClientVM'
$resumo.sandboxEstadoAntes = [string]$feature.State
$reiniciar = $false
if ($feature.State -ne 'Enabled') {
    Write-Host 'Habilitando o recurso Windows Sandbox...'
    $r = Enable-WindowsOptionalFeature -Online -FeatureName 'Containers-DisposableClientVM' -All -NoRestart
    $reiniciar = [bool]$r.RestartNeeded
    $resumo.sandboxHabilitadoAgora = $true
} else {
    Write-Host 'Já estava habilitado.'
}
$resumo.sandboxEstadoDepois = [string](Get-WindowsOptionalFeature -Online -FeatureName 'Containers-DisposableClientVM').State
$resumo.precisaReiniciar = $reiniciar

# ------------------------------------------------------------ 2) PoC do registro
Etapa '2/4 PoC do registro (--poc)'
$pocJson = Join-Path $resultados 'poc.json'
$p = Start-Process $app -ArgumentList '--poc', '--saida', "`"$pocJson`"" -Wait -PassThru
$poc = LerJson $pocJson
$resumo.pocCodigoDeSaida = $p.ExitCode
$resumo.pocPassou = [bool]($poc -and $poc.passou)
if (-not $poc) { Write-Host 'A PoC não gerou resultado.' -ForegroundColor Red }
elseif ($poc.passou) { Write-Host "PoC passou ($(@($poc.passos).Count) verificações)." -ForegroundColor Green }
else { Write-Host 'PoC FALHOU:' -ForegroundColor Red; $poc.passos | Where-Object { -not $_.passou } | ForEach-Object { Write-Host "  - $($_.Descricao) $($_.Detalhe)" } }
$resumo.chavesSobrando = [ordered]@{
    hkcu = (Test-Path 'HKCU:\Software\KillPilotTeste')
    hklm = (Test-Path 'HKLM:\SOFTWARE\KillPilotTeste')
}

# ------------------------------------------------------------ 3) ponto de restauração x2
Etapa '3/4 Ponto de restauração (duas vezes seguidas)'
foreach ($n in 1, 2) {
    $arq = Join-Path $resultados "ponto-$n.json"
    Start-Process $app -ArgumentList '--testar-ponto-restauracao', '--saida', "`"$arq`"" -Wait | Out-Null
    $j = LerJson $arq
    $resumo["ponto$n"] = if ($j) { [ordered]@{ resultado = $j.resultado; mensagem = $j.mensagem; codigo = $j.codigoDoWindows } } else { 'sem resultado' }
    Write-Host "Execução ${n}: $(if ($j) { "$($j.resultado) - $($j.mensagem)" } else { 'sem resultado' })"
}

# ------------------------------------------------------------ 4) suíte elevada
Etapa '4/4 Suíte de testes elevada (os de executor real devem ser PULADOS)'
$txt = Join-Path $resultados 'testes-elevados.txt'
& $testes 2>&1 | Tee-Object -FilePath $txt | Select-Object -Last 4
$resumo.suiteSemFalhas = [bool](Select-String -Path $txt -Pattern 'Failed: 0' -Quiet)
$classesReais = 'KillPilot.Tests.QuarentenaTests', 'KillPilot.Tests.PocDeRegistroTests'
$pulosOk = $true
foreach ($c in $classesReais) {
    $saida = & $testes -class $c 2>&1 | Out-String
    $m = [regex]::Match($saida, 'Total: (\d+), Errors: \d+, Failed: (\d+), Skipped: (\d+)')
    $ok = $m.Success -and [int]$m.Groups[1].Value -gt 0 -and $m.Groups[2].Value -eq '0' -and $m.Groups[1].Value -eq $m.Groups[3].Value -and ($saida -match 'elevado fora do Sandbox')
    $resumo["pulou_$($c.Split('.')[-1])"] = $ok
    $pulosOk = $pulosOk -and $ok
    Write-Host "$($c.Split('.')[-1]): $(if ($ok) { 'todos pulados por "elevado fora do Sandbox" (correto)' } else { 'NÃO foram pulados como esperado' })" -ForegroundColor $(if ($ok) { 'Green' } else { 'Red' })
}
$resumo.protecaoExtraFuncionou = $pulosOk

# ------------------------------------------------------------ resumo
$resumo.tudoCerto = ($resumo.pocPassou -and -not $resumo.chavesSobrando.hkcu -and -not $resumo.chavesSobrando.hklm -and $resumo.suiteSemFalhas -and $pulosOk)
$resumo | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $resultados 'resumo.json') -Encoding UTF8

Write-Host ''
Write-Host '================ RESULTADO ================' -ForegroundColor Cyan
Write-Host "PoC: $(if ($resumo.pocPassou) { 'PASSOU' } else { 'FALHOU' })   Suíte: $(if ($resumo.suiteSemFalhas) { 'sem falhas' } else { 'COM FALHAS' })   Proteção extra: $(if ($pulosOk) { 'ok' } else { 'FALHOU' })"
if ($reiniciar) { Write-Host 'REINICIE O PC para concluir a habilitação do Windows Sandbox.' -ForegroundColor Yellow }
Write-Host "Tudo gravado em $resultados. Pode avisar: eu leio direto da pasta." -ForegroundColor Green
