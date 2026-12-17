# Arquitetura do KillPilot

## Contexto

- Projeto pessoal, de uso próprio, público no GitHub desde o início. Quem quiser
  pode baixar e usar por conta própria.
- Sem custos para desenvolver ou manter.

## Stack

| Item | Decisão |
| --- | --- |
| Linguagem | C# + .NET 10 (LTS) |
| Interface | WinUI 3 / Windows App SDK, modelo **não empacotado** (unpackaged) e self-contained, somente x64 |
| Testes | xUnit v3 |
| Pacotes | Versões centralizadas em `Directory.Packages.props` |
| MVVM | CommunityToolkit.Mvvm |
| Gráficos (versões futuras) | Win2D para treemap e gráficos, não elementos XAML |
| IDE | Visual Studio Community |
| Build e release | GitHub Actions (grátis em repositório público) |

## Privilégios

- **V1:** o app inteiro roda como administrador (uso pessoal).
- **Se o app passar a ter outros usuários:** dividir em interface sem privilégio
  + processo auxiliar elevado, comunicando por named pipes.

## Operações destrutivas

- Todas as operações destrutivas (apagar ou mover arquivos, alterar o registro)
  ficam centralizadas em **uma única classe**, para concentrar a revisão.
- **Modo simulação ligado por padrão:** o app mostra o que removeria, sem remover.
- **Trava de segurança no Core (`TravaDeSeguranca`):** enquanto `LiberadoForaDoSandbox` for `false`, a simulação é
  forçada fora do Windows Sandbox mesmo que a configuração a desligue. A mesma decisão vale para **todas** as ações
  com efeito fora do app: operações destrutivas (executor), execução do desinstalador oficial (`ILancadorDeProcessos`)
  e criação do ponto de restauração. Só o Sandbox (detecção: usuário `WDAGUtilityAccount` + BIOS Microsoft/Virtual
  Machine) ou o escopo de teste interno (pastas `%TEMP%\KillPilotTeste-*`, chaves `KillPilotTeste*`) escapam dela.
  A lista de tudo o que o app faz fora dele, com o teste que prova cada trava, está em
  [AUDITORIA-DE-EFEITOS.md](AUDITORIA-DE-EFEITOS.md).

## Lista de proteção

Fixa no código; não pode ser desligada pela interface (as configurações só
permitem visualizá-la). Protege:

- Pasta do Windows e System32
- Raiz de Program Files e de Program Files (x86)
- Raiz de ProgramData
- A pasta de perfil inteira e suas pastas conhecidas (Documentos, Área de Trabalho etc.)
- Drivers
- Componentes da Microsoft
- Chaves raiz do registro (ex.: `HKLM\SOFTWARE`, `HKLM\SYSTEM`, `HKCU\Software`)

## Quarentena e restauração

- Arquivos e pastas são **movidos** para uma pasta do app, não apagados.
- Chaves de registro são **exportadas para .reg** antes de apagar.
- Restauração por item.
- Exclusão definitiva após 30 dias é **manual** na V1.

### Quarentena por volume

Mover entre volumes é copiar e apagar, então a quarentena fica **em cada volume**,
para que o caso comum seja um simples renomear no mesmo disco.

- Pasta oculta e de sistema na raiz do volume, com ACL só para Administradores e SYSTEM.
- Manifesto central em `%ProgramData%\KillPilot`, que identifica o volume pelo
  **ID do volume** e não pela letra (a letra de um pendrive muda).
- Se o volume não estiver disponível na hora de restaurar, o item aparece como
  "Disco indisponível", sem erro.
- Detalhes (nome da pasta, formato do manifesto, ACL) em [QUARENTENA.md](QUARENTENA.md).

## Ponto de restauração

- Criado via WMI (`SystemRestore`) antes da desinstalação. Em simulação (ou com a trava ativa) o ponto **não** é criado e o Windows nem é consultado.
- Dois casos de falha, com textos distintos e **Cancelar como padrão** nos dois:
  - **Proteção do sistema desligada:** o app explica como ligar nas configurações
    do Windows. O app não liga sozinho.
  - **Limite de frequência** (padrão: um ponto por 24 h): o app mostra a data do
    último ponto existente, se conseguir ler.
- O app **nunca** altera `SystemRestorePointCreationFrequency` nem qualquer outra
  configuração do sistema.

## Resíduos

- Tipos na V1: arquivos, pastas e registro.
- Cada item recebe um selo **Seguro**, **Provável** ou **Verificar**, definido por
  regras documentadas.
- Serviços e tarefas agendadas entram na V1.1, depois que as regras de resíduos se
  provarem confiáveis.

As regras estão em [RESIDUOS.md](RESIDUOS.md) (resumo em [RESUMO-REGRAS.md](RESUMO-REGRAS.md)) e estão em revisão externa.

## Varredura de disco (versões futuras)

- Enumeração padrão do .NET.
- Leitura da MFT fica para depois.

## Log

Log detalhado de cada operação em arquivo de texto.

## Referência de estudo

[Bulk Crap Uninstaller](https://github.com/Klocman/Bulk-Crap-Uninstaller) (open
source, C#), para a lógica de detecção de resíduos. Estudar a abordagem; não
copiar código sem checar a licença.

## A validar

- [ ] **Pendente de execução no host:** a prova de conceito (`--poc`, build Debug) que confirma que, no modelo não
  empacotado, apagar chaves do registro (HKCU e HKLM) afeta o sistema real, sem virtualização. Roda pelo
  `scripts\host\verificar-host.ps1`; o resultado é lido de `resultados\host`.
- [ ] **Pendente:** confirmar a detecção do Sandbox no primeiro uso real (`scripts\sandbox\abrir-sandbox.ps1`).

## Escopo da V1

**Entra:**

- Listagem de programas (HKLM, HKCU, WOW6432Node) com busca, ordenação, filtros
  (Todos, Grandes ≥ 500 MB, Recentes = instalados nos últimos 30 dias; programas
  sem tamanho não entram em "Grandes") e painel de detalhes.
- Desinstalação de um programa por vez, executando o desinstalador oficial dentro de um **Job Object** sem limites: o app
  espera o processo e todos os que ele disparar. **Nunca encerra processos** (o job não usa `KILL_ON_JOB_CLOSE`; fechar o
  KillPilot não mata o desinstalador). Ao estourar o tempo-limite (30 min), lista os processos que ainda estão no job e
  pergunta "Esperar mais" ou "Parar de esperar" (este encerra o fluxo sem varrer resíduos). Navegadores abertos pelo
  desinstalador não contam como espera. Se a chave Uninstall e o executável do programa continuam lá, a etapa de resíduos
  não roda ("A desinstalação não parece ter sido concluída").
- Ponto de restauração com aviso de falha.
- Resíduos (arquivos, pastas e registro) com selos Seguro / Provável / Verificar
  definidos por regras documentadas.
- Quarentena e restauração.
- Histórico.
- Configurações: tema, modo simulação, ponto de restauração, visualizar lista de proteção e Sobre.
- Log em arquivo.

**Fora da V1:** painel inicial, desinstalação em lote, serviços, tarefas
agendadas, HKCR e CLSID/COM, drivers, mapa de discos, apps da Store, extensões de navegador, tela de
boas-vindas, instalador, outros idiomas.

**V1.1:** serviços e tarefas agendadas.

## Marcos

Os commits vão direto na `main`, sem branches nem PRs. Ao fim de cada marco, o
passo a passo de teste e as pendências são resumidos no chat.

0. Preparar o repositório (sem código do app).
1. Prova de conceito: listar programas e apagar uma chave de teste, como admin,
   no modelo não empacotado.
2. Tela de Programas (somente leitura).
3. Varredura de resíduos em modo simulação.
4. Quarentena e restauração.
5. Desinstalação real com remoção de resíduos.
6. Histórico e quarentena.
7. Configurações e estados vazio/carregando/erro, com revisão de acessibilidade.

**Regra:** nenhuma exclusão real é implementada antes de a restauração funcionar.

## Testes

- Remoção real **só no Windows Sandbox** (ou VM), nunca na máquina principal. No host, os testes que usam o executor
  real rodam apenas em `%TEMP%\KillPilotTeste-*` e chaves `KillPilotTeste*`.
- **Critério de pronto da V1:** no Sandbox, remover 7-Zip, VLC, Notepad++ e um app instalado só para o usuário
  (Discord) e restaurar um deles com sucesso. É o teste `FluxoV1SandboxTests` (automático; ver [TESTE-V1.md](TESTE-V1.md)).

## Distribuição

- Releases: `.zip` portátil no GitHub Releases, com hash SHA-256.
- Sem assinatura de código; o README explica o aviso do SmartScreen.
- Assinatura (SignPath Foundation), instalador (Inno Setup) e winget só se o app
  passar a ter outros usuários.
- Licença MIT. O README avisa que o software é fornecido "como está", sem
  garantia, e que o uso é por conta e risco de quem baixar.

## Limitações conhecidas

- **TOCTOU na checagem de link/junção:** o app confere se a pasta (e as de cima) é link/junção e,
  em seguida, a move. Entre uma coisa e outra, um processo com permissão de escrita ali poderia
  trocar a pasta por uma junção. A janela é de milissegundos, exige outro processo malicioso rodando
  no PC e o alvo continua passando pela lista de proteção; por isso é aceito na V1. Não há como
  fechar isso por completo com `Directory.Move`.
- Programas só do usuário (HKCU) de **outras** contas do Windows não são listados.
- Serviços e Tarefas agendadas só entram na V1.1.
- Sem teste com leitor de tela real; o foco vai para o título do passo ao trocar de passo da desinstalação.
