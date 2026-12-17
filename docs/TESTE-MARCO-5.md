# Checklist de teste do marco 5 (primeira remoção real)

> **Só no Windows Sandbox.** O marco 5 apaga programas de verdade. Nunca rode a remoção real no seu PC.
>
> **Fechar o Windows Sandbox apaga TUDO que está dentro dele**, inclusive logs, quarentena e manifesto.
> Antes de fechar, rode **COPIAR-RESULTADOS** (atalho na área de trabalho do Sandbox) e confira que os
> arquivos apareceram em `sandbox\resultados` no seu PC.

## 0. Portões antes de começar o marco 5

O marco 5 só começa depois dos três, nesta ordem:

- [ ] **1. Prova de conceito elevada** confirmada no seu PC (commit `08a13e6`, F5 no Visual Studio como
  administrador): as chaves `KillPilotTeste` aparecem e somem no `regedit` real, sem cair em `WOW6432Node`
  nem no `VirtualStore`.
- [ ] **2. `docs/RESIDUOS.md` revisado**: tabelas F1–F10 e R1–R8 e lista de nomes genéricos aprovadas.
- [ ] **3. Windows Sandbox pronto** (seções 1 a 3) e teste do ponto de restauração no host feito (seção 4).

Depois dos três, o **primeiro commit do marco 5 remove a classe `TesteEscritaRegistro`**, antes de qualquer
código de remoção real. A regra da classe única (`OperacoesDestrutivas`) vale sem exceção a partir daí.

## 1. Habilitar o Windows Sandbox (uma vez, no host)

O Windows é Pro, então o recurso existe. Em um PowerShell **como administrador**:

```powershell
Enable-WindowsOptionalFeature -Online -FeatureName Containers-DisposableClientVM -All
```

- [ ] Reinicie o PC quando ele pedir.
- [ ] Confirme: `Test-Path "$env:windir\System32\WindowsSandbox.exe"` deve dar `True`.

Limites do Sandbox para ter em mente: só **uma** instância por vez; **nada persiste** depois de fechar; a
rede padrão é NAT. Ele usa o mesmo Windows do host, então pesa menos que uma VM completa.

## 2. Preparar os arquivos (no host, sem administrador)

```powershell
.\scripts\publicar.ps1                          # gera artifacts\KillPilot-<versão>.zip (+ .sha256)
.\scripts\sandbox\baixar-instaladores.ps1       # 7-Zip, VLC, Notepad++ e Discord oficiais, em sandbox\instaladores
```

- [ ] O `publicar.ps1` terminou sem erro e mostrou o SHA-256.
- [ ] O `baixar-instaladores.ps1` terminou sem erro. O próprio `winget download` confere o hash publicado no
  manifesto de cada pacote e recusa o arquivo se não bater. Ele também grava `SHA256SUMS.txt`.
- [ ] Rode o `publicar.ps1` de novo **sempre que o código mudar**: o Sandbox usa o zip mais recente de
  `artifacts\`. Zip antigo = teste de código antigo.
- As pastas `sandbox\` e `artifacts\` ficam fora do git.

## 3. Abrir o Sandbox

```powershell
.\scripts\sandbox\abrir-sandbox.ps1
```

O script gera `sandbox\killpilot-teste.wsb` com os caminhos absolutos do seu PC (o `.wsb` não aceita caminho
relativo) e abre o Sandbox. O modelo é `scripts\sandbox\killpilot-teste.wsb`.

| Pasta no Sandbox | Origem no host | Acesso |
| --- | --- | --- |
| `C:\KillPilotEntrada\instaladores` | `sandbox\instaladores` | somente leitura |
| `C:\KillPilotEntrada\pacote` | `artifacts` | somente leitura |
| `C:\KillPilotEntrada\scripts` | `scripts\sandbox` | somente leitura |
| `C:\KillPilotResultados` | `sandbox\resultados` | **gravável** (só resultados) |

Configuração: 4 GB de RAM, vGPU ligada (o app é WinUI), **rede desligada** por padrão. Se o log da preparação
disser que o Discord não instalou por falta de rede, feche o Sandbox e use `abrir-sandbox.ps1 -ComRede`.

Ao abrir, o Sandbox roda sozinho `preparar-no-sandbox.ps1`, que:

1. registra o ambiente (usuário, se é administrador, nível de integridade, **se existe winget**, rede e o estado
   da restauração do sistema) em `C:\KillPilotResultados\preparacao.log`;
2. confere o SHA-256 do zip e dos instaladores (se não bater, não extrai e não instala);
3. instala 7-Zip, VLC e Notepad++ (`msiexec /quiet /norestart`) e o Discord (`-s`), cada um com log em
   `C:\KillPilotResultados\instalacao-*.log`;
4. lista o que o Windows enxerga como instalado, extrai o KillPilot em `C:\KillPilot` (`app\` e `testes\`) e
   abre a pasta.

Conferir no `preparacao.log` (o Sandbox **não** é assumido, é verificado):

- [ ] Hash do zip: `confere`. Hash dos 4 instaladores: `confere`.
- [ ] 7-Zip, VLC e Notepad++: `msiexec terminou com código 0` (ou 3010).
- [ ] **Discord:** o manifesto do winget não declara argumento silencioso, então `-s` é uma tentativa. O log diz
  se instalou ou não. Se não instalou, abra `discord.exe` à mão. Anote o que aconteceu.
- [ ] As 4 linhas de "Programas encontrados nas chaves Uninstall" aparecem como encontradas.
- [ ] **Administrador / integridade:** anote se o processo é administrador. (O KillPilot pede elevação sozinho
  pelo manifesto; se aparecer UAC no Sandbox, aceite.)
- [ ] **winget no Sandbox:** anote se existe. Não é necessário: os instaladores já vêm da pasta mapeada.
- [ ] **Restauração do sistema:** anote o que o log mostra (chave `SystemRestore`, serviços `VSS`/`swprv`,
  pontos existentes). Isso diz se o Sandbox consegue criar pontos de restauração. Não se sabe de antemão.
- [ ] Abra cada programa uma vez (cria configurações e dados, que são os resíduos). No Discord não precisa
  entrar em conta.
- [ ] Crie `Documentos\NAO-MEXER.txt`: o arquivo de usuário que **não pode ser tocado**.

## 4. Testes automáticos

### 4.1 No Sandbox, como administrador (inclui o teste de ACL)

Na área de trabalho do Sandbox, clique em **RODAR-TESTES** (ou rode `C:\KillPilotEntrada\scripts\rodar-testes.ps1`).
Ele pede elevação, roda tudo e depois só o teste de ACL, e grava `testes-completo.txt` e `testes-acl.txt`.

- [ ] Todos os testes passam e **0 ignorados** (como administrador, o teste de ACL roda).
- [ ] O script termina com `ACL: PASSOU de verdade (0 ignorados, 0 falhas).` Se aparecer
  `[SKIP] requer administrador`, o teste **não passou**: não estava elevado. Repita.

**Como a suíte se protege:** os testes com caminhos reais do sistema (Windows, System32, `HKLM\SOFTWARE`...)
usam um **executor falso** que falha se for chamado, então não alteram nada nem elevados. Os testes que usam o
**executor real** (movem e apagam de verdade, só em pastas temporárias e chaves `KillPilotTeste-*`) são
**pulados com a mensagem "elevado fora do Sandbox"** se a suíte rodar como administrador fora do Windows
Sandbox. O Sandbox é detectado por dois sinais juntos: usuário atual `WDAGUtilityAccount` **e** firmware
`Microsoft Corporation / Virtual Machine`.

- [ ] No `preparacao.log`, a linha "Sinais que os testes usam para detectar o Sandbox" mostra
  `usuário=WDAGUtilityAccount; firmware=Microsoft Corporation/Virtual Machine`.
- [ ] No `testes-completo.txt` **não** aparece "elevado fora do Sandbox". Se aparecer, a detecção falhou
  (o erro é para o lado seguro: nada é apagado, mas os testes reais não rodaram). Me envie os sinais.

### 4.2 No seu PC (host), elevado: ponto de restauração, caminho de sucesso

Modo isolado do app: só cria o ponto e mostra o resultado, **sem varrer nem remover nada**.

1. Abra um PowerShell **como administrador** na raiz do repositório e rode o app:
   `.\artifacts\publish\app\KillPilot.App.exe --testar-ponto-restauracao`
   (ou, no Visual Studio elevado, passe `--testar-ponto-restauracao` em Propriedades de Depuração > Argumentos).
2. Esperado na primeira vez: **"Ponto criado com sucesso"**, com número e data do ponto.
3. Confirme no Windows: `rstrui.exe` (Restauração do Sistema) lista o ponto "KillPilot: teste do ponto de
   restauração".
4. Rode **de novo logo em seguida**. Esperado: **"Limite de frequência do Windows"**, com a data do ponto que
   acabou de ser criado. Isso testa o segundo caminho de falha **sem mexer em nenhuma configuração do sistema**
   (o app nunca altera `SystemRestorePointCreationFrequency`).
5. O resultado também fica no log: `C:\ProgramData\KillPilot\logs\killpilot-AAAAMMDD.log`.

- [ ] Sucesso confirmado (passos 2 e 3).
- [ ] Limite de frequência confirmado (passo 4).
- Aviso: isso cria **um ponto de restauração de verdade** no seu PC (inofensivo) e começa o limite de 24 h
  para pontos novos. Não há remoção nenhuma nesse modo.

### 4.3 No Sandbox: ponto de restauração, caminho de falha

- [ ] No Sandbox, abra um PowerShell e rode `C:\KillPilot\app\KillPilot.App.exe --testar-ponto-restauracao`.
  Anote o resultado: **Proteção do Sistema desligada** (o esperado, se o Sandbox não tiver restauração), outra
  falha, ou sucesso. Copie o texto exato e o código do Windows que aparece.
- [ ] Quando o marco 5 existir: ao desinstalar com "Criar ponto de restauração" marcado, o diálogo de falha
  aparece, explica como ligar a proteção (o app **não** liga) e tem **Cancelar como padrão**. Para continuar o
  teste de remoção, desmarque a opção.

## 5. Antes de remover qualquer coisa (modo simulação)

- [ ] No Sandbox, abra `C:\KillPilot\app\KillPilot.App.exe` (o UAC pode pedir confirmação).
- [ ] A lista de **Programas** mostra 7-Zip, VLC, Notepad++ e Discord.
- [ ] Em **Configurações > Proteção**, o **modo simulação está ligado**.
- [ ] Rode a desinstalação de um programa **em simulação**: nada pode mudar (o programa continua instalado,
  pastas e chaves intactas). Conferir o log em `C:\ProgramData\KillPilot\logs\` (linhas `SIMULAÇÃO: ...`).

## 6. Remover cada programa (modo simulação desligado)

Desligue o modo simulação em **Configurações > Proteção**. Para **cada** programa abaixo, repita:

1. Selecione o programa e clique em **Desinstalar**.
2. **Confirmar**: deixe "Criar ponto de restauração" marcado (ou desmarque, conforme o resultado de 4.3).
3. **Remover**: o desinstalador oficial roda e o KillPilot espera terminar.
4. **Resíduos**: confira a árvore (selos Seguro/Provável/Verificar; só os Seguros vêm marcados) e **compare com a
   prévia**. Conclua com os marcados.
5. **Concluído**: anote o espaço liberado.

| Programa | Esperado | Conferir depois |
| --- | --- | --- |
| 7-Zip | Pasta de instalação (F1) e `HKLM\...\Uninstall\7-Zip` (R1) como Seguros | `C:\Program Files\7-Zip` não existe; `reg query` da chave falha |
| VLC | Idem; a pasta `%AppData%\vlc` aparece como **Provável** (nunca marcada) | `C:\Program Files\VideoLAN` sem o VLC |
| Notepad++ | `Program Files\Notepad++` (F1/F2); `%AppData%\Notepad++` Provável | Os arquivos abertos no Notepad++ **não** foram tocados |
| Discord (por usuário) | `%LocalAppData%\Discord` é o **InstallLocation** (F1, Seguro, exceção aprovada); `%AppData%\discord` Provável; valor `Discord` em `HKCU\...\Run` (R8) Provável | O Discord não inicia mais com o Windows |

Itens que **nunca** podem aparecer na lista nem ser tocados (conferir no fim):

- [ ] `Documentos\NAO-MEXER.txt` continua lá.
- [ ] `C:\Windows`, `C:\Program Files` (raiz), `C:\ProgramData` (raiz), perfil do usuário: intactos.
- [ ] Nada de `Microsoft`, `Common Files`, `dotnet`, `PowerShell` removido.

## 7. Verificar a quarentena

- [ ] Existe a pasta oculta `C:\.KillPilotQuarentena` (ative "Mostrar arquivos ocultos e de sistema").
- [ ] Propriedades > Segurança: só **Administradores** e **SYSTEM**.
- [ ] Existe `C:\ProgramData\KillPilot\quarentena.json` com um item por pasta/chave/valor removido, com
  `CaminhoOriginal`, `VolumeId` e `Estado = EmQuarentena`.
- [ ] Existem arquivos `.reg` em `C:\ProgramData\KillPilot\registro\` (um por chave apagada).
- [ ] **Histórico e quarentena** lista tudo, com a contagem dos 30 dias.

## 8. Restaurar um item da quarentena (critério de pronto da V1)

Escolha **um** programa (sugestão: Notepad++).

- [ ] No Histórico, **Restaurar** o item de arquivos/pastas: a pasta volta ao caminho original, com o conteúdo.
- [ ] **Restaurar** a chave de registro: aparece de novo no `regedit`.
- [ ] Se o programa tinha valor `Run` (Discord), restaurar: **só aquele valor** volta; os outros valores de `Run`
  continuam como estavam.
- [ ] Restaurar de novo o mesmo item: deve avisar **Conflito** (nada sobrescrito), sem erro.
- [ ] O programa restaurado abre (pode precisar do instalador de novo se o desinstalador oficial já removeu
  itens que não passaram pela quarentena; anote o que aconteceu).

## 9. Outros casos de falha

- [ ] **Programa em uso:** abra o VLC e tente remover: o desinstalador/o app deve falhar de forma clara, sem
  apagar pela metade.
- [ ] **Apagar definitivamente** (Histórico): exige marcar "Entendi que não dá para desfazer"; Cancelar é o padrão.

## 10. Copiar os resultados e encerrar

**Antes de fechar o Sandbox** (fechar apaga tudo):

- [ ] Clique em **COPIAR-RESULTADOS** na área de trabalho do Sandbox. Ele copia para
  `C:\KillPilotResultados` os logs e o `quarentena.json` do KillPilot, os `.reg`, a listagem da quarentena e a
  lista de programas que ainda aparecem como instalados.
- [ ] Salve as **capturas de tela** das telas de resíduos de cada programa em `C:\KillPilotResultados`
  (Win+Shift+S abre a ferramenta de captura; salve o arquivo nessa pasta).
- [ ] No seu PC, abra `sandbox\resultados` e confira que tudo chegou: `preparacao.log`, `instalacao-*.log`,
  `testes-completo.txt`, `testes-acl.txt`, `killpilot-dados\`, `quarentena-listagem.txt`,
  `programas-instalados.txt`, as capturas.
- [ ] Só então feche o Sandbox. Não precisa desfazer nada: ele descarta tudo sozinho.

O que me enviar:

- [ ] `preparacao.log`, `testes-acl.txt`, os logs do KillPilot e o `quarentena.json`.
- [ ] O texto do resultado do `--testar-ponto-restauracao` no host (sucesso e frequência) e no Sandbox.
- [ ] Qualquer item que apareceu com selo **errado** (Seguro que não deveria ser, ou item óbvio que ficou de fora).

Resultado final: ☐ passou ☐ falhou (descrever o que falhou).
