<#
  Roda DENTRO do Windows Sandbox: executa a suíte do KillPilot como ADMINISTRADOR (inclui o teste de ACL e os
  testes de ponta a ponta, que só rodam com a detecção de Sandbox positiva) e guarda a saída em
  C:\KillPilotResultados.
  -Automatico: sem perguntas (usado pelo preparar-no-sandbox.ps1).
#>
param([switch]$Automatico)

$exe = 'C:\KillPilot\testes\KillPilot.Tests.exe'
$resultados = 'C:\KillPilotResultados'

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host 'Reabrindo como administrador (aprove o UAC)...'
    $args2 = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`"" + $(if ($Automatico) { ' -Automatico' } else { '' })
    Start-Process powershell.exe -Verb RunAs -ArgumentList $args2 -Wait
    exit
}
if (-not (Test-Path $exe)) { Write-Host "Não encontrei $exe. A preparação extraiu o pacote?" -ForegroundColor Red; if (-not $Automatico) { Read-Host 'Enter para fechar' }; exit 1 }

Write-Host '=== Todos os testes (administrador) ===' -ForegroundColor Cyan
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $resultados 'testes-completo.txt')
$completo = Get-Content (Join-Path $resultados 'testes-completo.txt') -Raw
if ($completo -match 'elevado fora do Sandbox') {
    Write-Host 'ATENÇÃO: testes foram pulados por "elevado fora do Sandbox". A detecção do Sandbox falhou: veja os sinais no preparacao.log e me envie.' -ForegroundColor Red
}

Write-Host "`n=== Só o teste de ACL da quarentena ===" -ForegroundColor Cyan
& $exe -method 'KillPilot.Tests.QuarentenaTests.Pasta_da_quarentena_e_oculta_de_sistema_e_so_para_administradores' 2>&1 |
    Tee-Object -FilePath (Join-Path $resultados 'testes-acl.txt')

$acl = Get-Content (Join-Path $resultados 'testes-acl.txt') -Raw
$aclOk = ($acl -match 'Skipped: 0') -and ($acl -match 'Failed: 0')
Write-Host ''
if ($aclOk) { Write-Host 'ACL: PASSOU de verdade (0 ignorados, 0 falhas).' -ForegroundColor Green }
else { Write-Host 'ACL: NÃO passou (foi ignorado ou falhou). Veja testes-acl.txt.' -ForegroundColor Red }

@{ suiteSemFalhas = [bool]($completo -match 'Failed: 0'); aclPassou = $aclOk; pulouPorForaDoSandbox = [bool]($completo -match 'elevado fora do Sandbox') } |
    ConvertTo-Json | Set-Content (Join-Path $resultados 'testes-resumo.json') -Encoding UTF8

if (-not $Automatico) { Read-Host 'Enter para fechar' }
