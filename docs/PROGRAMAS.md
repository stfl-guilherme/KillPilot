# Listagem de programas

## Onde o app lê

Chaves `Uninstall` do registro, cada uma com a visão explícita:

| Origem | Chave |
| --- | --- |
| HKLM, 64 bits | `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall` |
| HKLM, 32 bits | `HKLM\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall` |
| HKCU | `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall` |

## Entradas escondidas

Uma entrada **não aparece** na lista se tiver qualquer um destes sinais:

- `SystemComponent` = 1
- `ParentKeyName` presente (é parte de outro programa)
- `ReleaseType` igual a atualização ou correção (`Update`, `Hotfix`, `Security Update`, `Update Rollup`, `Service Pack`)
- sem `DisplayName`
- sem `UninstallString`

## Tamanho

1. `EstimatedSize` do registro (em KB), quando existir e for maior que zero.
2. Se faltar e houver `InstallLocation`, o app calcula o tamanho da pasta em
   segundo plano e mostra "Calculando…" até terminar.
3. Se nada disso for possível, mostra "—".

## Filtros

- **Todos**: todos os programas visíveis.
- **Grandes**: tamanho de 500 MB ou mais. Programas com tamanho "—" não entram.
- **Recentes**: instalados nos últimos 30 dias (`InstallDate`, formato `AAAAMMDD`).
  Sem data válida, o programa não entra.

## Limitação conhecida

Programas instalados só para o usuário (por exemplo, o Discord) ficam no `HKCU`.
Como o app roda como administrador, ele lê o `HKCU` da conta que elevou. Se essa
for outra conta (usuário padrão que digitou a senha de um administrador), ele
verá o `HKCU` do administrador, não o do usuário de verdade.
