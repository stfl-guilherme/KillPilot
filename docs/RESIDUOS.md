# Resíduos: regras de classificação

> **Status:** decisões 1 a 5 aprovadas pelo dono do projeto (17/12/2026) e implementadas no
> marco 3, **somente em simulação**. A aprovação final das tabelas **F1 a F10 e R1 a R8** e da
> **lista de nomes genéricos** é **condição para começar o marco 5** (primeira remoção real).

Resíduo é o que sobra depois que o desinstalador oficial roda: arquivos, pastas, chaves e valores
de registro que pertenciam ao programa. Na V1 existem só dois grupos: **Arquivos e pastas** e
**Registro**. Cada item recebe um selo:

| Selo | Significado | Já vem marcado? |
| --- | --- | --- |
| **Seguro** | Pertence ao programa com evidência forte e não guarda dados do usuário | Sim |
| **Provável** | Quase certamente do programa, mas pode conter configurações ou dados | Não |
| **Verificar** | Há alguma relação, mas a evidência é fraca ou o item pode ser compartilhado | Não |

Princípio: **na dúvida, o selo é o mais cauteloso**. Errar para "Verificar" custa um clique;
errar para "Seguro" pode apagar algo do usuário.

## 1. O que se sabe de um programa (a "identidade")

Lido do registro (`docs/PROGRAMAS.md`) e normalizado:

- **Nome normalizado**: `DisplayName` em minúsculas, sem acentos, sem o que está entre
  parênteses/colchetes, sem sufixos de arquitetura (`x64`, `x86`, `64-bit`...) e sem números de
  versão (números soltos depois da primeira palavra). Ex.: `7-Zip 24.08 (x64)` vira `7 zip`.
  A comparação usa a forma **compacta** (só letras, dígitos e `+`): `7zip`, `notepad++`.
- **Editor normalizado**: igual, sem sufixos corporativos (`inc`, `llc`, `ltd`, `corp`,
  `corporation`, `foundation`, `gmbh`, `team`...).
- **InstallLocation**: valor `InstallLocation` do registro. Só ele pode receber o selo F1.
- **Pasta do programa** (referência): o `InstallLocation`; se vazio, a primeira pasta abaixo de
  Arquivos de Programas, ProgramData ou AppData onde está o executável do `DisplayIcon` ou do
  `UninstallString`. Serve só de referência ("o executável está dentro da pasta do programa");
  **nunca** vira candidato por si só.
- **Nome da chave** do `Uninstall` (ignorado se for um GUID) e **nome do executável principal**.

## 2. Regras gerais (valem para todo candidato)

1. **A lista de proteção sempre vence.** Item protegido nunca é candidato, em nenhum selo.
2. **Só existentes.**
3. **Nada que abrigue outro programa instalado.** Se a pasta é, contém ou está dentro do
   `InstallLocation` de outro programa da lista, ela não é candidata.
4. **Pastas-raiz nunca são candidatas** (raiz de Program Files, ProgramData, AppData...).
5. **Nome genérico não casa** (ver seção 5). Eles só aparecem como pasta-contêiner
   (`Editor\Programa`) ou como o próprio `InstallLocation` (F1).
6. **Sem seguir links.** Junções e links simbólicos não são percorridos.
7. **Profundidade:** um nível abaixo de cada local de busca, mais um nível para `Editor\Programa`.
8. **Sem duplicatas e sem itens dentro de outro item já listado** (por exemplo, subpasta do
   `InstallLocation`).

## 3. Arquivos e pastas

### 3.1 Onde procurar

| Local | Tipo |
| --- | --- |
| `InstallLocation` do programa | F1 |
| `%ProgramFiles%`, `%ProgramFiles(x86)%`, `%ProgramData%`, `%LocalAppData%\Programs` | "programas" |
| `%AppData%`, `%LocalAppData%` | "dados do usuário" |
| Menu Iniciar (`%ProgramData%\Microsoft\Windows\Start Menu\Programs` e a do usuário) | "menu" |

Não procuramos em Documentos, Área de Trabalho, Downloads nem em outras pastas conhecidas do
perfil (estão na lista de proteção).

### 3.2 Casamento do nome da pasta com o programa

| Casamento | Definição |
| --- | --- |
| **Exato** | Forma compacta igual ao nome do programa, ao nome da chave ou ao nome do executável |
| **Editor + programa** | `Editor\Programa`, a primeira exata ao editor e a segunda **Exata** ao programa |
| **Só o editor** | Compacto igual ao editor (e o editor não é genérico) |
| **Contém** | As palavras do nome do programa aparecem seguidas e inteiras na pasta (programa com 4+ caracteres) |
| **Parcial** | Compartilha 2 ou mais palavras (3+ letras, não genéricas) sem conter o nome inteiro |

### 3.3 Tabela de selos (arquivos e pastas)

| # | Condição | Selo |
| --- | --- | --- |
| F1 | É o `InstallLocation` (ainda existe), **mesmo em AppData/LocalAppData** (instalação por usuário) | **Seguro** |
| F2 | Em "programas": **Exato** ou **Editor + programa** | **Seguro** |
| F3 | Pasta do Menu Iniciar com casamento **Exato** | **Seguro** |
| F4 | Em "dados do usuário": **Exato** ou **Editor + programa** | **Provável** |
| F5 | **Só o editor**, e **nenhum outro programa desse editor** está instalado | **Provável** |
| F6 | **Contém** | **Provável** |
| F7 | **Só o editor** e **há outros programas do mesmo editor** instalados | **Verificar** |
| F8 | **Parcial** | **Verificar** |
| F9 | Qualquer item acima, exceto F1, com **mais de 500 MB** | rebaixa um nível (Seguro→Provável, Provável→Verificar) |
| F10 | Qualquer item acima, exceto F1, cuja pasta **contém arquivos de usuário** (seção 3.4) | vira **Verificar** |

A antiga regra de "arquivos modificados nos últimos 30 dias" **foi removida**: o uso normal e o
próprio desinstalador mexem nessas pastas, e ela rebaixaria quase tudo.

### 3.4 Arquivos de usuário (F10)

A pasta (até 3 níveis de profundidade e no máximo 5.000 entradas examinadas) tem arquivos com
estas extensões, ou subpastas com estes nomes:

| Categoria | Extensões |
| --- | --- |
| Documentos | `.doc .docx .xls .xlsx .ppt .pptx .pdf .odt .ods .odp .rtf .csv` |
| Imagens (de câmera/edição) | `.jpg .jpeg .heic .cr2 .nef .arw .dng .psd` |
| Vídeos | `.mp4 .mkv .avi .mov .wmv` |
| Áudio | `.mp3 .flac .m4a` |
| Saves de jogos | `.sav .save .sl2 .savegame .rpgsave .wld` |

Nomes de subpasta: `saves`, `save`, `savegames`, `save games`, `worlds`, `documents`,
`projects`, `my games`.

Ficam **fora** da lista de propósito: `.png`, `.gif`, `.ico`, `.svg`, `.bmp`, `.txt`, `.wav`,
`.dat`, `.json`, `.xml`, `.db` e outros comuns em recursos internos de programas (senão quase
toda pasta de programa seria marcada). Se o item for F1, a regra não se aplica.

## 4. Registro

### 4.1 Onde procurar

| Chave | Visões |
| --- | --- |
| `HKLM\SOFTWARE\<...>` | 64 e 32 bits (`WOW6432Node`) |
| `HKCU\Software\<...>` | — |
| A chave do próprio programa em `...\CurrentVersion\Uninstall` | as 3 origens |
| `...\CurrentVersion\App Paths\<exe>` | HKLM (64/32) e HKCU |
| Valores de inicialização `...\CurrentVersion\Run` e `...\Explorer\StartupApproved\Run` (`Run32`) | HKLM (64/32) e HKCU |

Só um nível abaixo de `Software` (para `Editor` ou `Programa`) e dois para `Editor\Programa`. Não
varremos o registro inteiro.

### 4.2 Tabela de selos (registro)

| # | Condição | Selo |
| --- | --- | --- |
| R1 | A chave `Uninstall` do próprio programa, se ainda existir | **Seguro** |
| R2 | `App Paths\<exe>` cujo executável está dentro da pasta do programa e **não existe mais** | **Seguro** (se ainda existe: **Verificar**) |
| R3 | `Software\Editor\Programa` com casamento **Exato** | **Provável** |
| R4 | `Software\Programa` com casamento **Exato** (sem editor) | **Provável** |
| R5 | `Software\Editor` (não genérico), **só se não restaria nada além da chave do programa** | **Verificar** |
| R6 | Chave com casamento **Contém** | **Verificar** |
| R7 | Chave (um nível de `Software`) com valor que aponta para dentro da pasta do programa | **Verificar** |
| R8 | **Valor** em `Run` cujo executável está dentro da pasta do programa e **não existe mais**; mais o valor de mesmo nome em `StartupApproved\Run` | **Provável** (se o executável ainda existe: **Verificar**) |

R8 apaga **valores**, não a chave inteira. O manifesto de quarentena (marco 4) guardará **nome,
tipo e dado** de cada valor, e a restauração recriará **só aquele valor** pela API, sem tocar nos
outros valores da chave (um `reg export` exportaria a chave toda, o que não serve aqui).

Chaves e valores protegidos (lista de proteção) nunca entram.

## 5. Nomes genéricos (nunca casam sozinhos)

Comparados na forma compacta, sem acentos. **Revisão do dono do projeto pendente** (condição para o marco 5).

| Grupo | Nomes |
| --- | --- |
| Editores com vários produtos | `microsoft`, `google`, `adobe`, `mozilla`, `intel`, `nvidia`, `nvidiacorporation`, `amd` |
| Pastas comuns | `commonfiles`, `update`, `updates`, `updater`, `data`, `cache`, `logs`, `log`, `temp`, `tmp`, `config`, `settings`, `shared`, `plugins`, `packages` |
| Acréscimos da implementação | `windows`, `programs`, `program`, `apps`, `app`, `common`, `bin`, `lib`, `local`, `roaming` |

Qualquer nome com menos de 4 caracteres também é tratado como genérico.

## 6. Prévia na interface (marco 3)

O botão **"Ver resíduos"** do painel de detalhes abre uma tela **sem nenhum botão de ação**, com o
aviso: *"Prévia: o programa ainda está instalado, a lista inclui arquivos em uso"*. Como o programa
ainda está instalado, a lista traz o que existe agora (inclusive o `InstallLocation` e a própria
chave `Uninstall`). Nada é removido.

## 7. Limites conhecidos

- Programas que guardam dados em pastas sem relação com o nome (por exemplo, GUIDs) não serão
  encontrados; é aceitável: o app prefere **não achar** a achar errado.
- Atalhos soltos (`.lnk`) no Menu Iniciar não são considerados; só pastas.
- A varredura é heurística. O selo **Seguro** não é garantia; por isso tudo vai para a
  quarentena e pode ser restaurado.

## 8. Mudanças da 2ª revisão externa (V1 final)

- **Desinstalação concluída:** depois do desinstalador oficial, se a chave Uninstall e o executável do programa
  (`DisplayIcon` ou um `.exe` na pasta de instalação) ainda existem, a etapa de resíduos não roda
  ("A desinstalação não parece ter sido concluída"). Nada é tocado.
- **Árvore de processos:** o desinstalador roda num Job Object e o app espera todos os processos do job
  (NSIS, Squirrel). Há tempo-limite (30 min por padrão) com aviso; estourar o tempo encerra o job e não libera resíduos.
- **Raízes protegidas (só a própria pasta, o conteúdo segue as outras regras):** `Common Files` (Program Files e x86),
  `ProgramData\Package Cache`, `%LocalAppData%\Programs`, `Start Menu\Programs` (usuário e todos).
- **F1:** se a última pasta tem nome genérico, vira Verificar. **F9** (mais de 500 MB) também rebaixa o F1.
- **Pasta do programa:** vem só do `InstallLocation` ou do `DisplayIcon`, e só dentro de Program Files, ProgramData ou AppData.
  Nunca do `UninstallString` nem do `MsiExec`.
- **Nomes genéricos novos:** apple, logitech, razer, realtek, corsair, asus, dell, lenovo, valve, ubisoft, epicgames,
  riotgames, jetbrains, autodesk, games, documents, users, default.
- **A V1 não toca:** HKCR, CLSID/COM, serviços, drivers nem tarefas agendadas.
