<#
  Roda DENTRO do Windows Sandbox (LogonCommand do .wsb). Não use no seu PC.
  1) registra o ambiente (usuário, elevação, winget, restauração do sistema)
  2) confere o SHA-256 do zip e dos instaladores
  3) instala 7-Zip, VLC, Notepad++ e Discord em modo silencioso
  4) extrai o KillPilot em C:\KillPilot e abre a pasta
  Tudo é registrado em C:\KillPilotResultados\preparacao.log.
#>
$ErrorActionPreference = 'Continue'
$entrada = 'C:\KillPilotEntrada'
$resultados = 'C:\KillPilotResultados'
$destino = 'C:\KillPilot'
$logPrincipal = Join-Path $resultados 'preparacao.log'

function Registrar([string]$mensagem, [string]$nivel = 'INFO') {
    $linha = '{0:yyyy-MM-dd HH:mm:ss} [{1}] {2}' -f (Get-Date), $nivel, $mensagem
    Add-Content -Path $logPrincipal -Value $linha -Encoding UTF8
    Write-Host $linha
}

New-Item -ItemType Directory -Force $resultados | Out-Null
Registrar 'Preparação do Sandbox iniciada.'

# ---------------------------------------------------------------- 1) ambiente
Registrar "Usuário: $(whoami)"
$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
Registrar "Administrador: $($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator))"
$integridade = (whoami /groups | Select-String 'Mandatory Label') -replace '\s{2,}', ' | '
Registrar "Nível de integridade deste processo: $integridade"
$so = Get-CimInstance Win32_OperatingSystem
Registrar "Windows: $($so.Caption) build $($so.BuildNumber)"
$winget = Get-Command winget -ErrorAction SilentlyContinue
Registrar "winget no Sandbox: $(if ($winget) { (winget --version) } else { 'NÃO DISPONÍVEL (por isso os instaladores vêm da pasta mapeada)' })"
$bios = Get-ItemProperty 'HKLM:\HARDWARE\DESCRIPTION\System\BIOS' -ErrorAction SilentlyContinue
Registrar "Sinais que os testes usam para detectar o Sandbox: usuário=$env:USERNAME; firmware=$($bios.SystemManufacturer)/$($bios.SystemProductName)"
Registrar '  Esperado no Sandbox: usuário=WDAGUtilityAccount; firmware=Microsoft Corporation/Virtual Machine'
$rede = Test-Connection -ComputerName 1.1.1.1 -Count 1 -Quiet -ErrorAction SilentlyContinue
Registrar "Rede: $(if ($rede) { 'ligada' } else { 'sem acesso' })"

Registrar 'Restauração do sistema (para o teste do ponto de restauração):'
try {
    $sr = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore' -ErrorAction Stop
    Registrar ("  Chave SystemRestore: " + (($sr.PSObject.Properties | Where-Object { $_.Name -notlike 'PS*' } | ForEach-Object { "$($_.Name)=$($_.Value)" }) -join '; '))
} catch { Registrar '  Chave SystemRestore: não existe.' }
foreach ($servico in 'VSS', 'swprv', 'srservice') {
    $s = Get-Service $servico -ErrorAction SilentlyContinue
    Registrar "  Serviço ${servico}: $(if ($s) { "$($s.Status) ($($s.StartType))" } else { 'não existe' })"
}
try {
    $pontos = @(Get-CimInstance -Namespace root\default -ClassName SystemRestore -ErrorAction Stop)
    Registrar "  Pontos de restauração existentes (WMI): $($pontos.Count)"
} catch { Registrar "  Não foi possível listar pontos via WMI: $($_.Exception.Message)" 'AVISO' }

# ---------------------------------------------------------------- 2) hashes
function Conferir([string]$arquivo, [string]$esperado) {
    $real = (Get-FileHash $arquivo -Algorithm SHA256).Hash.ToLower()
    $ok = $real -eq $esperado.ToLower()
    Registrar "SHA-256 de $(Split-Path $arquivo -Leaf): $(if ($ok) { 'confere' } else { "NÃO CONFERE (esperado $esperado, obtido $real)" })" $(if ($ok) { 'INFO' } else { 'ERRO' })
    return $ok
}

$zip = Get-ChildItem (Join-Path $entrada 'pacote') -Filter 'KillPilot-*.zip' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
$zipOk = $false
if (-not $zip) {
    Registrar 'Nenhum KillPilot-*.zip na pasta do pacote.' 'ERRO'
} else {
    $arqHash = "$($zip.FullName).sha256"
    if (Test-Path $arqHash) {
        $esperado = ((Get-Content $arqHash -Raw).Trim() -split '\s+')[0]
        $zipOk = Conferir $zip.FullName $esperado
    } else {
        Registrar "Arquivo $($zip.Name).sha256 não encontrado: não dá para conferir o pacote." 'ERRO'
    }
}

$instaladoresOk = @{}
$somas = Join-Path $entrada 'instaladores\SHA256SUMS.txt'
if (Test-Path $somas) {
    foreach ($linha in Get-Content $somas) {
        if ($linha -match '^([0-9a-fA-F]{64})\s+(.+)$') {
            $arq = Join-Path $entrada "instaladores\$($Matches[2].Trim())"
            $instaladoresOk[$Matches[2].Trim()] = (Test-Path $arq) -and (Conferir $arq $Matches[1])
        }
    }
} else {
    Registrar 'SHA256SUMS.txt dos instaladores não encontrado: nada será instalado.' 'ERRO'
}

# ---------------------------------------------------------------- 3) instalações
function Instalar-Msi([string]$nome, [string]$arquivo) {
    if (-not $instaladoresOk[$arquivo]) { Registrar "${nome}: pulado (arquivo ausente ou hash não confere)." 'ERRO'; return }
    $logMsi = Join-Path $resultados "instalacao-$nome.log"
    $p = Start-Process msiexec.exe -ArgumentList @('/i', "`"$entrada\instaladores\$arquivo`"", '/quiet', '/norestart', '/log', "`"$logMsi`"") -Wait -PassThru
    $ok = $p.ExitCode -in 0, 3010
    Registrar "${nome}: msiexec terminou com código $($p.ExitCode) $(if ($ok) { '(ok)' } else { '(FALHOU, veja ' + $logMsi + ')' })" $(if ($ok) { 'INFO' } else { 'ERRO' })
}

Instalar-Msi '7-Zip' '7zip.msi'
Instalar-Msi 'VLC' 'vlc.msi'
Instalar-Msi 'Notepad++' 'notepadpp.msi'

# Discord: o manifesto do winget NÃO declara argumentos silenciosos. Tentamos "-s" e verificamos o resultado.
if (-not $instaladoresOk['discord.exe']) {
    Registrar 'Discord: pulado (arquivo ausente ou hash não confere).' 'ERRO'
} else {
    Registrar 'Discord: iniciando o instalador com -s (silencioso). Pode levar até 3 minutos.'
    Start-Process "$entrada\instaladores\discord.exe" -ArgumentList '-s' | Out-Null
    $update = Join-Path $env:LOCALAPPDATA 'Discord\Update.exe'
    $limite = (Get-Date).AddMinutes(3)
    while (-not (Test-Path $update) -and (Get-Date) -lt $limite) { Start-Sleep -Seconds 3 }
    if (Test-Path $update) {
        Start-Sleep -Seconds 10   # deixa o instalador terminar de gravar as chaves
        Registrar "Discord: instalado em $env:LOCALAPPDATA\Discord."
    } else {
        Registrar "Discord: NÃO instalou em 3 minutos. Sem rede? Rode abrir-sandbox.ps1 -ComRede, ou abra C:\KillPilotEntrada\instaladores\discord.exe à mão." 'ERRO'
    }
}

# Conferência: o que o Windows enxerga como instalado (é o que o KillPilot vai listar).
Registrar 'Programas encontrados nas chaves Uninstall:'
$raizes = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall', 'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall'
foreach ($nome in '7-Zip', 'VLC', 'Notepad++', 'Discord') {
    $achou = $raizes | ForEach-Object { Get-ChildItem $_ -ErrorAction SilentlyContinue } |
        ForEach-Object { Get-ItemProperty $_.PSPath } | Where-Object { $_.DisplayName -like "*$nome*" } | Select-Object -First 1
    Registrar "  ${nome}: $(if ($achou) { "$($achou.DisplayName) $($achou.DisplayVersion) | InstallLocation=$($achou.InstallLocation)" } else { 'NÃO encontrado' })" $(if ($achou) { 'INFO' } else { 'AVISO' })
}

# ---------------------------------------------------------------- 4) KillPilot
if ($zipOk) {
    if (Test-Path $destino) { Remove-Item $destino -Recurse -Force }
    Expand-Archive -Path $zip.FullName -DestinationPath $destino -Force
    Registrar "KillPilot extraído em $destino (app\ e testes\)."
} else {
    Registrar 'KillPilot NÃO foi extraído porque o hash do pacote não foi confirmado.' 'ERRO'
}

# Atalhos na área de trabalho para os passos manuais.
$area = [Environment]::GetFolderPath('Desktop')
Set-Content (Join-Path $area 'COPIAR-RESULTADOS.cmd') -Encoding ASCII -Value "@echo off`r`npowershell.exe -NoProfile -ExecutionPolicy Bypass -File $entrada\scripts\copiar-resultados.ps1`r`npause"
Set-Content (Join-Path $area 'RODAR-TESTES.cmd') -Encoding ASCII -Value "@echo off`r`npowershell.exe -NoProfile -ExecutionPolicy Bypass -File $entrada\scripts\rodar-testes.ps1"

Registrar 'Preparação concluída. Rodando a suíte de testes como administrador (aprove o UAC se aparecer)...'

# ---------------------------------------------------------------- 5) testes automáticos e resultados
if ($zipOk) {
    try { & "$entrada\scripts\rodar-testes.ps1" -Automatico } catch { Registrar "Falha ao rodar os testes: $($_.Exception.Message)" 'ERRO' }
} else {
    Registrar 'Testes não rodaram: pacote não confirmado.' 'ERRO'
}
try { & "$entrada\scripts\copiar-resultados.ps1" } catch { Registrar "Falha ao copiar resultados: $($_.Exception.Message)" 'ERRO' }

Registrar 'CONCLUÍDO. Tudo foi gravado em C:\KillPilotResultados (resultados\sandbox no seu PC).'
Set-Content (Join-Path $resultados 'CONCLUIDO.txt') -Value ("Concluído em {0:yyyy-MM-dd HH:mm:ss}" -f (Get-Date)) -Encoding UTF8
Write-Host ''
Write-Host '==============================================' -ForegroundColor Green
Write-Host '   CONCLUÍDO, pode fechar o Sandbox.'           -ForegroundColor Green
Write-Host '==============================================' -ForegroundColor Green
Start-Sleep -Seconds 3600
