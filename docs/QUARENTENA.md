# Quarentena e restauração

Nada é apagado direto. A única classe que apaga ou move algo do usuário é
`KillPilot.Core.Quarentena.OperacoesDestrutivas`; o resto do código só lê.

## Onde fica cada coisa

| O quê | Onde |
| --- | --- |
| Pastas e arquivos | Pasta oculta e de sistema `.KillPilotQuarentena` na **raiz do mesmo volume** do item, com ACL só para Administradores e SYSTEM. Cada item fica em `.KillPilotQuarentena\<id>\<nome original>` |
| Manifesto | `%ProgramData%\KillPilot\quarentena.json` (um só, central; gravação atômica com `.bak` e mutex nomeado) |
| Backups de chaves | `%ProgramData%\KillPilot\registro\<id>.reg` |
| Log | `%ProgramData%\KillPilot\logs\killpilot-AAAAMMDD.log` |

`%ProgramData%\KillPilot` é criada com ACL só para Administradores e SYSTEM (o app recusa a pasta se for um link ou tiver dono
estranho). O `.reg` só é aceito se estiver em `registro\` e só tiver o cabeçalho e a chave esperados.

**Por que uma quarentena por volume:** mover uma pasta dentro do mesmo disco é só renomear
(instantâneo e sem risco de perder dados no meio). Entre volumes seria copiar e depois apagar. Se a
pasta da quarentena não estiver no mesmo volume do item, a operação é recusada.

O volume é identificado pelo **ID do volume** (`\\?\Volume{GUID}\`), não pela letra. Se a letra de um
pendrive mudar, a restauração recalcula o caminho a partir da raiz atual do volume. Se o disco não
está conectado, o item aparece como **"Disco indisponível"** e não é erro.

## O que acontece em cada tipo

| Tipo | Remover | Restaurar |
| --- | --- | --- |
| Pasta | Move para a quarentena do volume | Move de volta. Se já existe algo no destino: **Conflito** (nada é sobrescrito) |
| Chave de registro | `reg export` para `.reg`, confere o arquivo e só então apaga a chave | `reg import` (visão 32/64 bits certa). Se a chave já existe: **Conflito** |
| Valor (Run, StartupApproved) | O manifesto guarda **nome, tipo e dado**; apaga só o valor | Recria **só aquele valor** pela API, sem tocar nos outros da chave. Texto com `%VARIÁVEL%` volta sem expandir |

Antes de qualquer coisa, tudo passa pela **lista de proteção**. Na restauração ela é consultada de novo
(um manifesto adulterado não pode apontar para uma pasta protegida nem para fora da quarentena).

## Ordem segura

1. O item é gravado no manifesto como `EmAndamento` **antes** de mexer. Se o app cair, o manifesto sabe.
2. A operação acontece.
3. O item vira `EmQuarentena`. Se a operação falha, ela é desfeita e o item sai do manifesto.

## Modo simulação

Ligado por padrão. Faz todas as verificações (proteção, existência, conflito) e registra no log
`SIMULAÇÃO: ...`, mas não altera disco, registro nem manifesto. Fora do Windows Sandbox a **trava do Core** mantém a
simulação ligada mesmo que a configuração a desligue (ver [ARQUITETURA.md](ARQUITETURA.md)). O mesmo vale para o
desinstalador oficial e para o ponto de restauração.

## Prazo de 30 dias e Histórico

A tela Histórico lê o manifesto real: mostra o total ocupado pela quarentena, "Dia N de 30" (âmbar a partir do dia 7) e,
a partir do dia 30, **"Prazo vencido"** com "Apagar definitivamente" em destaque. Nada é apagado sozinho: apagar
definitivamente é sempre manual e exige confirmação. Ao abrir o app, `ReconciliarPendentes()` resolve itens `EmAndamento`
deixados por uma queda (só o manifesto; não faz nada em simulação).

## Executor (interface) e testes

`OperacoesDestrutivas` decide (proteção, simulação, manifesto, ordem segura), mas toda alteração de disco ou
registro passa por `IExecutorDestrutivo`. O executor real é uma **classe privada aninhada dentro de
`OperacoesDestrutivas`** (`ExecutorReal`): continua sendo uma única classe, e nenhum código fora dela apaga
nada. Nos testes, um executor falso registra as chamadas e falha se for chamado, o que prova que a lista de
proteção bloqueia **antes** de qualquer ação, sem depender do modo simulação.

## Fora da classe única

O manifesto, o log e o `configuracoes.json` são arquivos do próprio app (não dados do usuário), por isso são gravados
fora da classe `OperacoesDestrutivas`. O lançamento do desinstalador oficial e a criação do ponto de restauração também
ficam fora dela (não apagam nada), mas passam pela mesma trava. A lista completa, com o teste de cada item, está em
[AUDITORIA-DE-EFEITOS.md](AUDITORIA-DE-EFEITOS.md); o teste `AuditoriaDeEfeitosTests` falha se uma API com efeito aparecer
em arquivo não auditado.
