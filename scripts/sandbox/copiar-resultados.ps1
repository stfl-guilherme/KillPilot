<#
  Roda DENTRO do Windows Sandbox. Copia para C:\KillPilotResultados (pasta gravável, que volta para o
  seu PC em sandbox\resultados) tudo o que o KillPilot e a quarentena deixaram.
  FECHAR O SANDBOX APAGA TUDO: rode isto antes.
#>
$resultados = 'C:\KillPilotResultados'
$dados = 'C:\ProgramData\KillPilot'

if (Test-Path $dados) {
    Copy-Item $dados (Join-Path $resultados 'killpilot-dados') -Recurse -Force
    Write-Host "Copiado: $dados (logs, quarentena.json e backups .reg)"
} else {
    Write-Host "Ainda não existe $dados (o KillPilot não gravou nada)."
}

# Lista (sem copiar o conteúdo, que pode ser grande) o que está na quarentena de cada disco.
$listagem = foreach ($raiz in (Get-PSDrive -PSProvider FileSystem).Root) {
    $q = Join-Path $raiz '.KillPilotQuarentena'
    if (Test-Path $q -ErrorAction SilentlyContinue) { "== $q"; Get-ChildItem $q -Recurse -Force -ErrorAction SilentlyContinue | ForEach-Object FullName }
}
$listagem | Set-Content (Join-Path $resultados 'quarentena-listagem.txt') -Encoding UTF8

# Foto do que ainda aparece como instalado.
$raizes = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall', 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall'
$raizes | ForEach-Object { Get-ChildItem $_ -ErrorAction SilentlyContinue } | ForEach-Object { Get-ItemProperty $_.PSPath } |
    Where-Object DisplayName | Sort-Object DisplayName | Select-Object DisplayName, DisplayVersion, InstallLocation |
    Format-Table -AutoSize | Out-String -Width 250 | Set-Content (Join-Path $resultados 'programas-instalados.txt') -Encoding UTF8

Write-Host ''
Write-Host "Pronto. Confira em $resultados (no seu PC: sandbox\resultados). Capturas de tela: salve nessa mesma pasta." -ForegroundColor Green
