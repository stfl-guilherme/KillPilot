# Checklist de teste do marco 5 (primeira remoção real)

> **Só em máquina virtual.** O marco 5 apaga programas de verdade. Nunca rode na máquina principal.

## 0. Portões antes de começar o marco 5

O marco 5 só começa depois dos três, nesta ordem:

- [ ] **1. Prova de conceito elevada** confirmada pelo dono do projeto na máquina dele (commit `08a13e6`,
  F5 no Visual Studio como administrador): as chaves `KillPilotTeste` aparecem e somem no `regedit` real,
  sem cair em `WOW6432Node` nem no `VirtualStore`.
- [ ] **2. `docs/RESIDUOS.md` revisado**: tabelas F1–F10 e R1–R8 e lista de nomes genéricos aprovadas.
- [ ] **3. VM preparada** (seção 1) e confirmada.

Depois dos três, o **primeiro commit do marco 5 remove a classe `TesteEscritaRegistro`**, antes de qualquer
código de remoção real. A regra da classe única (`OperacoesDestrutivas`) vale sem exceção a partir daí.

## 1. Preparar a VM

- [ ] VM com **Windows 11** (VirtualBox ou Hyper-V; o Windows Sandbox serve só para um teste rápido porque
  não guarda estado).
- [ ] Conta de **administrador**, UAC ligado, proteção do sistema (ponto de restauração) **ligada** no C:.
- [ ] Rede liberada só para baixar os instaladores. Sem pastas compartilhadas com a máquina principal.
- [ ] Instalar os quatro programas de teste (por `winget` ou instaladores oficiais):
  - [ ] 7-Zip (`winget install 7zip.7zip`)
  - [ ] VLC (`winget install VideoLAN.VLC`)
  - [ ] Notepad++ (`winget install Notepad++.Notepad++`)
  - [ ] Discord, **instalação por usuário** (`winget install Discord.Discord`). Abra, entre uma vez e feche, para
    criar dados em `%AppData%` e a entrada de inicialização.
- [ ] Abrir cada programa uma vez (cria configurações e dados, que são os resíduos).
- [ ] Criar um arquivo de teste do usuário que **não pode ser tocado**: `Documentos\NAO-MEXER.txt`.
- [ ] **Tirar o snapshot** chamado `antes-do-killpilot`. Todo o teste termina voltando a ele.

## 2. Levar o KillPilot para a VM

Na máquina de desenvolvimento:

```powershell
.\scripts\publicar.ps1
```

- [ ] Copiar `artifacts\KillPilot-<versão>.zip` e o `.sha256` para a VM (por exemplo, pela janela de arquivos
  da própria VM).
- [ ] Na VM: `Get-FileHash .\KillPilot-<versão>.zip -Algorithm SHA256` e comparar com o `.sha256`.
- [ ] Extrair para `C:\KillPilot` (pasta **fora** de `Program Files`, `AppData` e do perfil).

## 3. Testes automáticos dentro da VM (inclui o de ACL, que exige administrador)

Abrir o PowerShell **como administrador**:

```powershell
cd C:\KillPilot\testes
.\KillPilot.Tests.exe
```

- [ ] Resultado esperado: **todos passam**, com **0 ignorados** (como administrador, o teste de ACL roda).
- [ ] Rodar só o de ACL e conferir que **não** foi pulado:

```powershell
.\KillPilot.Tests.exe -method "KillPilot.Tests.QuarentenaTests.Pasta_da_quarentena_e_oculta_de_sistema_e_so_para_administradores"
```

  Esperado: `Total: 1, Failed: 0, Skipped: 0`. Se aparecer `[SKIP] requer administrador`, o PowerShell
  não está elevado: o teste **não passou**, repita elevado.

## 4. Antes de remover qualquer coisa (modo simulação)

- [ ] Abrir `C:\KillPilot\app\KillPilot.App.exe` (o UAC deve pedir confirmação).
- [ ] A lista de **Programas** mostra 7-Zip, VLC, Notepad++ e Discord.
- [ ] Confirmar em **Configurações > Proteção** que o **modo simulação está ligado**.
- [ ] Rodar a desinstalação de um programa **em simulação**: nada pode mudar (programa continua instalado, pastas
  e chaves intactas). Conferir o log em `C:\ProgramData\KillPilot\logs\` (linhas `SIMULAÇÃO: ...`).

## 5. Remover cada programa (modo simulação desligado)

Desligar o modo simulação em **Configurações > Proteção**. Para **cada** programa abaixo, repetir:

1. Selecionar o programa e clicar em **Desinstalar**.
2. **Confirmar**: deixar "Criar ponto de restauração" marcado.
3. **Remover**: o desinstalador oficial roda e o KillPilot espera terminar.
4. **Resíduos**: conferir a árvore (selos Seguro/Provável/Verificar; só os Seguros vêm marcados) e **comparar com a
   prévia**. Concluir com os marcados.
5. **Concluído**: anotar o espaço liberado.

| Programa | Esperado | Conferir depois |
| --- | --- | --- |
| 7-Zip | Pasta de instalação (F1) e `HKLM\...\Uninstall\7-Zip` (R1) como Seguros | `C:\Program Files\7-Zip` não existe; `reg query` da chave falha |
| VLC | Idem; a pasta `%AppData%\vlc` aparece como **Provável** (nunca marcada) | `C:\Program Files\VideoLAN` sem o VLC |
| Notepad++ | `Program Files\Notepad++` (F1/F2); `%AppData%\Notepad++` Provável | Os arquivos abertos no Notepad++ **não** foram tocados |
| Discord (por usuário) | `%LocalAppData%\Discord` é o **InstallLocation** (F1, Seguro, exceção aprovada); `%AppData%\discord` Provável; valor `Discord` em `HKCU\...\Run` (R8) Provável | O Discord não inicia mais com o Windows |

Itens que **nunca** podem aparecer na lista nem ser tocados (conferir no fim):

- [ ] `Documentos\NAO-MEXER.txt` continua lá.
- [ ] `C:\Windows`, `C:\Program Files` (raiz), `C:\ProgramData` (raiz), perfil do usuário: intactos.
- [ ] Nada de `Microsoft`, `Common Files`, `dotnet` removido.

## 6. Verificar a quarentena

- [ ] Existe a pasta oculta `C:\.KillPilotQuarentena` (ativar "Mostrar arquivos ocultos e de sistema").
- [ ] Propriedades > Segurança: só **Administradores** e **SYSTEM**.
- [ ] Existe `C:\ProgramData\KillPilot\quarentena.json` com um item por pasta/chave/valor removido, com
  `CaminhoOriginal`, `VolumeId` e `Estado = EmQuarentena`.
- [ ] Existem arquivos `.reg` em `C:\ProgramData\KillPilot\registro\` (um por chave apagada).
- [ ] **Histórico e quarentena** lista tudo, com a contagem dos 30 dias.

## 7. Restaurar um item da quarentena (critério de pronto da V1)

Escolher **um** programa (sugestão: Notepad++).

- [ ] No Histórico, **Restaurar** o item de arquivos/pastas.
- [ ] A pasta volta ao caminho original, com o conteúdo.
- [ ] **Restaurar** a chave de registro: aparece de novo no `regedit`.
- [ ] Se o programa tinha valor `Run` (Discord), restaurar: **só aquele valor** volta; os outros valores de `Run`
  continuam como estavam.
- [ ] Restaurar de novo o mesmo item: deve avisar **Conflito** (nada sobrescrito), sem erro.
- [ ] O programa restaurado abre (pode precisar do instalador de novo se o desinstalador oficial já removeu
  itens que não passaram pela quarentena; anotar o que aconteceu).

## 8. Casos de falha

- [ ] **Ponto de restauração com limite de frequência:** criar um ponto manualmente e, em seguida, desinstalar
  outro programa com a opção marcada: deve aparecer o diálogo "Não foi possível criar o ponto de restauração" com a
  data do último ponto e **Cancelar como padrão**.
- [ ] **Proteção do sistema desligada** (Configurações do Windows): outro diálogo, explicando como ligar. O app não liga
  sozinho.
- [ ] **Programa em uso:** abrir o VLC e tentar remover: o desinstalador/o app deve falhar de forma clara, sem apagar
  pela metade.
- [ ] **Apagar definitivamente** (Histórico): exige marcar "Entendi que não dá para desfazer"; Cancelar é o padrão.

## 9. O que me enviar

- [ ] `C:\ProgramData\KillPilot\logs\*.log`
- [ ] `C:\ProgramData\KillPilot\quarentena.json`
- [ ] Capturas das telas de resíduos de cada programa (para ajustar as regras F/R).
- [ ] Qualquer item que apareceu com selo **errado** (Seguro que não deveria ser, ou item óbvio que ficou de fora).

## 10. Encerrar

- [ ] **Voltar ao snapshot `antes-do-killpilot`.** Não leve nada da VM para a máquina principal.
- [ ] Marcar aqui o resultado: ☐ passou ☐ falhou (descrever o que falhou).
