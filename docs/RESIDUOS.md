# Resíduos: regras de classificação

> **Status: PROPOSTA, aguardando aprovação.** Nada disto está implementado.
> Quando aprovado, este documento vira a especificação e os testes seguem as tabelas abaixo.

Resíduo é o que sobra depois que o desinstalador oficial roda: arquivos, pastas e chaves
de registro que pertenciam ao programa. Na V1 existem só dois grupos: **Arquivos e pastas**
e **Registro**. Cada item recebe um selo:

| Selo | Significado | Já vem marcado? |
| --- | --- | --- |
| **Seguro** | Pertence ao programa com evidência forte e não guarda dados do usuário | Sim |
| **Provável** | Quase certamente do programa, mas pode conter configurações ou dados | Não |
| **Verificar** | Há alguma relação, mas a evidência é fraca ou o item pode ser compartilhado | Não |

Princípio: **na dúvida, o selo é o mais cauteloso**. Errar para "Verificar" custa um clique;
errar para "Seguro" pode apagar algo do usuário.

## 1. O que se sabe de um programa (a "identidade")

Lido do registro (`docs/PROGRAMAS.md`) e normalizado:

- **Nome normalizado**: `DisplayName` em minúsculas, sem acentos, sem versão e sem sufixos de
  arquitetura. Ex.: `7-Zip 24.08 (x64)` vira `7-zip`.
- **Editor normalizado**: `Publisher` sem "Inc.", "Ltd", "Corporation" etc.
- **Local de instalação**: `InstallLocation`; se vazio, a pasta do `UninstallString` ou do `DisplayIcon`.
- **Nome da chave** do `Uninstall` (por exemplo `{GUID}` ou `Notepad++`).
- **Nome do executável principal** (do `DisplayIcon` ou do `UninstallString`), sem extensão.

## 2. Regras gerais (valem para todo candidato)

1. **Lista de proteção sempre vence.** Item protegido nunca é candidato, em nenhum selo
   (ver `docs/ARQUITETURA.md`).
2. **Só existentes.** O candidato precisa existir agora.
3. **Nada que abrigue outro programa instalado.** Se a pasta é, contém ou é pai do
   `InstallLocation` de outro programa da lista, ela não é candidata.
4. **Pastas-raiz nunca são candidatas.** A raiz de Program Files, ProgramData, AppData etc. não
   entra; só as subpastas.
5. **Nome genérico não casa sozinho.** Nomes normalizados com menos de 4 caracteres ou da
   lista de genéricos (`microsoft`, `windows`, `common files`, `google`, `adobe`, `apps`,
   `data`, `cache`, `temp`, `updates`...) só casam por regra **exata de caminho completo**.
6. **Sem seguir links.** Junções e links simbólicos não são percorridos nem apagados.
7. **Limite de profundidade da busca:** só um nível abaixo de cada local de busca (ver 3.1),
   exceto `Editor\Programa` (dois níveis).

## 3. Arquivos e pastas

### 3.1 Onde procurar

| Local | Variável |
| --- | --- |
| Pasta de instalação do programa | `InstallLocation` |
| Programas | `%ProgramFiles%`, `%ProgramFiles(x86)%` |
| Dados compartilhados | `%ProgramData%` |
| Dados do usuário (roaming) | `%AppData%` |
| Dados do usuário (local) | `%LocalAppData%`, `%LocalAppData%\Programs` |
| Menu Iniciar | `%ProgramData%\Microsoft\Windows\Start Menu\Programs` e a do usuário |

Não procuramos em Documentos, Área de Trabalho, Downloads nem em outras pastas conhecidas do
perfil (estão na lista de proteção).

### 3.2 Casamento do nome

Compara-se o nome da **pasta** (normalizado) com a identidade:

- **Exato**: igual ao nome normalizado, ao nome da chave ou ao nome do executável.
- **Editor + programa**: `Editor\Programa`, ambos exatos.
- **Só o editor**: igual ao editor normalizado.
- **Contém**: o nome normalizado do programa aparece na pasta como palavra inteira
  (`7-zip portable` contém `7-zip`).
- **Parcial**: sobreposição de palavras sem conter o nome inteiro.

### 3.3 Tabela de selos (arquivos e pastas)

| # | Condição | Selo |
| --- | --- | --- |
| F1 | É o `InstallLocation` (ainda existe) | **Seguro** |
| F2 | Em `%ProgramFiles%`, `%ProgramFiles(x86)%`, `%ProgramData%` ou `%LocalAppData%\Programs`: casamento **exato** ou **Editor + programa** | **Seguro** |
| F3 | Pasta do programa no Menu Iniciar com casamento **exato** | **Seguro** |
| F4 | Em `%AppData%` ou `%LocalAppData%`: casamento **exato** ou **Editor + programa** | **Provável** (pode guardar configurações e dados) |
| F5 | Em qualquer local: casamento **só do editor**, e **nenhum outro programa desse editor** está instalado | **Provável** |
| F6 | Em qualquer local: casamento **contém** | **Provável** |
| F7 | Casamento **só do editor** e **há outros programas do mesmo editor** instalados | **Verificar** |
| F8 | Casamento **parcial** | **Verificar** |
| F9 | Qualquer item acima com mais de **500 MB** e que não seja F1 | rebaixa um nível (Seguro→Provável, Provável→Verificar) |
| F10 | Pasta com arquivos modificados pelo usuário nos últimos 30 dias, fora de F1 | rebaixa um nível |

Regras F9 e F10 são salvaguardas: pasta grande ou mexida há pouco tempo pode ter dados do usuário
(saves de jogo, projetos).

Em `%AppData%`/`%LocalAppData%` **nada é Seguro automaticamente** (F4): é onde mora configuração,
login e, em alguns programas, dados do usuário.

## 4. Registro

### 4.1 Onde procurar

| Chave | Visões |
| --- | --- |
| `HKLM\SOFTWARE\<...>` | 64 e 32 bits (`WOW6432Node`) |
| `HKCU\Software\<...>` | — |
| A própria chave do programa em `...\CurrentVersion\Uninstall` | as 3 origens |
| `...\CurrentVersion\App Paths\<exe>` | HKLM e HKCU |

Só um nível abaixo de `Software` (para `Editor`) e dois (para `Editor\Programa`). Não varremos o
registro inteiro (lento e perigoso).

### 4.2 Tabela de selos (registro)

| # | Condição | Selo |
| --- | --- | --- |
| R1 | A chave `Uninstall` do próprio programa, se ainda existir | **Seguro** |
| R2 | `App Paths\<exe>` cujo executável é o do programa e **o arquivo não existe mais** | **Seguro** |
| R3 | `Software\Editor\Programa` com casamento **exato** | **Provável** |
| R4 | `Software\<Programa>` com casamento **exato** (sem editor) | **Provável** |
| R5 | `Software\Editor`, **só se não tiver outras subchaves além da do programa** | **Verificar** |
| R6 | Chave com casamento **contém** | **Verificar** |
| R7 | Chave com valor que aponta para dentro do `InstallLocation` | **Verificar** |

A chave do **editor** sozinha (`Software\Editor`) só aparece quando restaria vazia depois de
remover a do programa (R5); se tiver outros produtos, não é oferecida.

## 5. Decisões que preciso de você

1. **Valores soltos (Run, startup).** Entradas de inicialização ficam em *valores*, não em
   chaves (`HKCU\...\Run`). Incluo na V1 a remoção de **valores** apontando para dentro do
   `InstallLocation`? Exigiria que a classe destrutiva também apague valores (exportando a chave
   pai para `.reg` antes). Minha sugestão: **sim**, como **Provável**.
2. **%AppData% como Provável, nunca Seguro (F4).** Isso significa que, por exemplo, a pasta do
   Discord em `%AppData%` nunca vem marcada. Concorda, ou prefere Seguro com o rebaixe F9/F10?
3. **Salvaguardas F9 e F10** (500 MB / 30 dias). Concorda com esses números?
4. **Como entra na interface no marco 3.** O fluxo final é Confirmar → Remover → Resíduos →
   Concluído (marco 5). No marco 3, sugiro um botão **"Ver resíduos"** no painel de detalhes
   (sempre em simulação) que abre a árvore de resíduos de um programa **ainda instalado**:
   mostra o que seria removido depois do desinstalador. Concorda?
5. **Lista de nomes genéricos (regra 5).** Começo com uma lista curta e cresce com o uso.
   Quer revisar a lista inicial antes?

## 6. Limites conhecidos

- Programas que guardam dados em pastas sem relação com o nome (por exemplo, GUIDs) não serão
  encontrados; isso é aceitável: o app prefere **não achar** a achar errado.
- A varredura é heurística. O selo **Seguro** não é garantia; por isso tudo vai para a
  quarentena e pode ser restaurado.
