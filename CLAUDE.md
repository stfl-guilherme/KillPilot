# KillPilot

Desinstalador para Windows 11 em WinUI 3 (C#, .NET 10), não empacotado,
self-contained e rodando como administrador. Projeto pessoal, MIT, sem custo.
Escopo, marcos e testes: `docs/ARQUITETURA.md`. Design: `docs/design/`.

## Autoria e commits

Nunca adicione Claude, Claude Code ou Anthropic como autor, coautor ou
colaborador. Não inclua 'Co-Authored-By', 'Generated with Claude Code',
'Claude-Session' nem nenhuma menção ao Claude em commits, PRs, README,
CHANGELOG, cabeçalhos de arquivo ou metadados. Nunca altere colaboradores,
permissões ou configurações do repositório no GitHub.

## Ordem de prioridade das fontes

1. O prompt/instruções do usuário.
2. `docs/ARQUITETURA.md` e demais documentos do projeto.
3. `docs/design/DESIGN.md` e `docs/design/telas/`: referência visual.
4. `docs/design/fonte-canvas/`: só para conferir valores exatos. Não portar.

## Como trabalhar

- O usuário é júnior: explicar em português do Brasil a lógica das decisões
  importantes, curto e direto. Ser crítico e verificar APIs antes de depender delas.
- Ao mudar algo existente, dizer exatamente o que muda; não reescrever arquivos inteiros.
- Fazer sozinho tudo o que for possível. O usuário só faz o estritamente necessário:
  aprovar UAC, reiniciar, abrir/fechar o Windows Sandbox, aprovar as regras de resíduos
  e publicar a release. O meu terminal não é elevado: nada que precise de administrador
  roda por mim; vira script (em `scripts/`) que o usuário roda, gravando o resultado em
  `resultados\` (fora do git), que eu leio direto da pasta.
- Seguir pelos marcos sem parar para revisão. Commits direto na `main`, sem
  branches nem PRs, e sem coautoria. Um ou mais commits por marco, com mensagens claras.
- Uma tag git por marco concluído (`v1-marco-5`, `v1-marco-6`...), para voltar a qualquer ponto.
- Ao fim de cada marco, resumir no chat o que foi feito e o que ficou pendente.
- Remoção real só no Windows Sandbox, nunca no PC do usuário. Dizer isso em todo roteiro de teste.
- Antes de começar a primeira remoção real, revisão independente (subagente de contexto novo) de
  `OperacoesDestrutivas` e das regras de resíduos; corrigir os achados e listá-los no relato.
- Testes de ponta a ponta (remoção real) são testes no projeto de testes, usando o Core, e só
  rodam com a detecção de Sandbox positiva. Não existe modo sem interface de remoção no app distribuído.

### Paradas obrigatórias (parar e chamar o usuário)

1. Quando o usuário precisar rodar um script como administrador, reiniciar ou abrir o Sandbox:
   dar o comando exato e o que ele deve ver.
2. Prova de conceito falhar (registro não alterado de verdade ou virtualizado), ou a detecção de
   Sandbox não ser confirmada no primeiro uso.
3. Aprovação das regras de resíduos: antes da primeira remoção real, gerar `docs/RESUMO-REGRAS.md`
   (no máximo uma página) e esperar a aprovação do usuário.
4. Qualquer operação destrutiva fora do Sandbox, mudança de arquitetura, dependência nova, instalação
   de software no host, mudança de configuração do Windows ou do repositório no GitHub.
5. Release: criar a v1.0 só como RASCUNHO (zip, `.sha256` e notas). O usuário publica.

## Decisões fixas

- .NET 10; app não empacotado (`WindowsPackageType=None`), self-contained, **x64 apenas**.
- Projetos em `src/` (`KillPilot.App` WinUI 3 + MVVM com CommunityToolkit.Mvvm;
  `KillPilot.Core` sem dependência de WinUI) e testes em `tests/` (xUnit v3).
- Versões de pacotes em `Directory.Packages.props`. `Nullable` ligado em tudo;
  `TreatWarningsAsErrors` só no Core e nos Testes.
- Tema: `ResourceDictionary` com `ThemeDictionaries` (Light/Dark); nenhuma cor fixa nas telas.
- Raio: 8 px em cartões, painéis e diálogos; 4 px em botões, campos e selos.
- O app nunca altera `SystemRestorePointCreationFrequency` nem outra configuração do sistema.

## Segurança (não negociável)

1. Todas as operações destrutivas (apagar/mover arquivos e pastas, apagar chaves
   do registro) ficam em **uma única classe** no Core. Nenhum outro código apaga nada.
2. Modo simulação ligado por padrão; desligar exige ação explícita em Configurações.
3. Lista de proteção fixa no código, que a interface não desliga: Windows,
   System32, raiz de Program Files e (x86), raiz de ProgramData, perfil inteiro e
   pastas conhecidas, drivers, componentes da Microsoft, chaves raiz do registro.
   Testes da lista antes da lógica de remoção.
4. Nada é apagado direto: arquivos vão para a quarentena; chaves são exportadas
   para `.reg` antes. Manifesto com o caminho original; restauração por item.
5. Nenhuma remoção real antes de a restauração funcionar.
6. Ponto de restauração via WMI; tratar falha (proteção desligada × limite de frequência).
7. Log de cada operação em arquivo de texto.
8. Qualquer contorno de mecanismo de segurança ou de exigência do app
   (RunAsInvoker, pular testes, desligar simulação, rodar fora da VM/Sandbox,
   ignorar a lista de proteção etc.) deve ser declarado explicitamente no relato
   da tarefa, com o motivo. Contornos nunca podem ser usados em testes que
   validam remoção, quarentena ou restauração.

## Escopo da V1

- Navegação: Programas, Histórico e quarentena; Configurações no rodapé.
- Programas: sem seleção em lote; filtros Todos/Grandes (≥ 500 MB)/Recentes
  (últimos 30 dias); sem "Pouco usados", "Último uso" nem "O que é isso?".
- Resíduos: só Arquivos e pastas e Registro. Serviços e Tarefas ficam para a V1.1.
- Configurações: Aparência, Proteção (simulação, ponto de restauração, ver lista
  de proteção) e Sobre.
- Fora: Início, Store, Extensões, Mapa de discos, Assistente/IA, boas-vindas,
  diálogo de administrador.
