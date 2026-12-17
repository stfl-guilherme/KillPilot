# Resumo das regras de resíduos (para revisão externa)

Detalhes completos em `docs/RESIDUOS.md`. Este resumo cobre o que decide **o que pode ser movido para a quarentena**.

## Selos e o que vem marcado
**Seguro** (já marcado) · **Provável** (desmarcado) · **Verificar** (desmarcado). O usuário revisa e confirma. Nada é apagado direto: tudo vai para a quarentena e pode ser restaurado por item.

## Arquivos e pastas (F)
| | Condição | Selo |
|---|---|---|
| F1 | É o `InstallLocation` (ainda existe), mesmo em AppData (instalação por usuário) | Seguro |
| F2 | Em Program Files/ProgramData/`LocalAppData\Programs`: nome **exato** ou **Editor\Programa** | Seguro |
| F3 | Pasta do Menu Iniciar com nome exato | Seguro |
| F4 | Em AppData/LocalAppData: nome exato ou Editor\Programa | Provável |
| F5 | Só o nome do editor, e **nenhum outro** programa do editor instalado | Provável |
| F6 | Nome **contém** o do programa (programa com 4+ letras) | Provável |
| F7 | Só o editor, mas **há outros** programas do editor | Verificar |
| F8 | Casamento **parcial** (2+ palavras em comum) | Verificar |
| F9 | Qualquer item (exceto F1) com **mais de 500 MB** | rebaixa um nível |
| F10 | Qualquer item (exceto F1) cuja pasta tem **arquivos de usuário** (documentos, fotos de câmera, vídeos, áudio, saves; lista em RESIDUOS.md §3.4) | Verificar |

## Registro (R)
| | Condição | Selo |
|---|---|---|
| R1 | A chave `Uninstall` do próprio programa | Seguro |
| R2 | `App Paths\<exe>` apontando para dentro da pasta do programa e inexistente (se existe: Verificar) | Seguro |
| R3 | `Software\Editor\Programa` exato | Provável |
| R4 | `Software\Programa` exato | Provável |
| R5 | `Software\Editor` (não genérico) só se não sobrar outra coisa dentro | Verificar |
| R6 | Chave com nome que **contém** o do programa | Verificar |
| R7 | Chave de `Software` com valor apontando para dentro da pasta do programa | Verificar |
| R8 | **Valor** em `Run` (e o de mesmo nome em `StartupApproved\Run`) apontando para exe da pasta do programa que não existe mais (se existe: Verificar) | Provável |

## Nomes genéricos (nunca casam sozinhos; só como pasta-contêiner ou F1)
`microsoft google adobe mozilla intel nvidia nvidiacorporation amd` · `commonfiles update updates updater data cache logs log temp tmp config settings shared plugins packages` · `windows programs program apps app common bin lib local roaming` · qualquer nome com menos de 4 caracteres.

## Regras gerais
Só itens existentes; pastas-raiz nunca; **nada que abrigue outro programa instalado**; links/junções não são seguidos; profundidade de 1 nível (+1 para Editor\Programa); sem duplicatas nem itens dentro de outro já listado. Preferência: **não achar a achar errado**.

## Salvaguardas
1. **Lista de proteção fixa no código** (a interface não desliga): Windows, System32, raízes de Program Files/(x86)/ProgramData, perfil e pastas conhecidas, drivers, componentes da Microsoft (Common Files\Microsoft Shared e \System, dotnet, PowerShell, MSBuild, Edge etc.), chaves raiz do registro. Vence qualquer regra acima.
2. **Uma única classe** executa remoções; **modo simulação ligado por padrão**; desligar exige ação explícita em Configurações.
3. **Quarentena** no mesmo volume (oculta, ACL só Administradores/SYSTEM); chaves exportadas para `.reg` antes; valores guardados no manifesto; **restauração por item sem sobrescrever** (conflito é avisado).
4. **Ponto de restauração** antes de desinstalar; falhas (proteção desligada, limite de frequência) tratadas com diálogo (Cancelar é o padrão); o app nunca altera configuração do sistema.
5. **Log de cada operação.** Manifesto adulterado não leva a destino protegido nem fora da quarentena (testado).
6. **Remoção real só no Windows Sandbox**; testes de ponta a ponta só rodam com detecção positiva de Sandbox.
7. Limitação aceita: programas só do usuário (HKCU) de **outras** contas não são listados.
