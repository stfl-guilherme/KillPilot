# KillPilot — especificação de design

App desktop para Windows 11 em WinUI 3 (C#). Desinstalador avançado, gratuito e open source (MIT), com mapa gráfico dos discos (**fora da V1**).

> O escopo é o de [../ARQUITETURA.md](../ARQUITETURA.md#escopo-da-v1). Quando este documento e aquele discordarem, vale o de arquitetura. O que está marcado como **fora da V1** serve só de referência.
As imagens em `telas/` são a referência visual. Os arquivos em `fonte-canvas/` são o código-fonte do protótipo (HTML + JS de um editor de design): **use só como consulta de valores exatos** (cores, textos, espaçamentos); não é código para portar.

> As capturas foram renderizadas fora do Windows, então a fonte aparece como fallback. No app real use **Segoe UI Variable**.

---

## 1. Fundamentos

### Janela e layout
- Janela de referência **1280×800**; mínima **1024×700**.
- Fundo **Mica** (`MicaBackdrop`). Barra de título personalizada de 48 px (ícone 16 px + "KillPilot" em Caption).
- `NavigationView` à esquerda, `PaneDisplayMode=Left`, **OpenPaneLength=240**.
  - Abaixo de 1200 px de largura: modo **compacto (48 px)**, rótulos viram tooltip.
  - Itens no topo: Início (**fora da V1**), Programas, Apps da Store (**fora da V1**), Extensões (**fora da V1**), Mapa de discos (**fora da V1**), Histórico e quarentena. No rodapé: Configurações.
- Área de conteúdo: camada com canto superior esquerdo de 8 px e borda de 1 px (padrão Fluent). Margens da página: 24 px nas laterais, 28 px no topo.
- Grade de 4 px. Densidade média: **linha de tabela 40 px**, controles 32 px, item de navegação 36 px + 4 px de margem.

### Raio
- **8 px**: cartões, painéis, diálogos, janela, menus.
- **4 px**: botões, campos, caixas de seleção, selos. *(Decisão de design: o briefing pedia 8 px; mantive 4 px nos controles porque é o `ControlCornerRadius` padrão do Fluent. Confirmar com o dono do projeto.)*

### Tipografia (Segoe UI Variable)
| Estilo | Tamanho/linha | Peso | Recurso WinUI |
|---|---|---|---|
| Caption | 12/16 | 400 | `CaptionTextBlockStyle` |
| Body | 14/20 | 400 | `BodyTextBlockStyle` |
| Body Strong | 14/20 | 600 | `BodyStrongTextBlockStyle` |
| Subtitle | 20/28 | 600 | `SubtitleTextBlockStyle` |
| Title | 28/36 | 600 | `TitleTextBlockStyle` |

Caminhos e chaves de registro: `Cascadia Mono` 12/16 (fallback Consolas).

### Textos
Português do Brasil, frases curtas, tamanhos com vírgula ("12,4 GB", "846 MB"), datas dd/mm/aaaa. O humor fica no personagem (boas-vindas, estados vazios, conclusão), **nunca** em avisos de risco nem em erros.

---

## 2. Cores (tokens)

| Token | Claro | Escuro | Uso |
|---|---|---|---|
| `Mica` | #F3F3F3 | #202020 | fundo da janela (fallback do Mica) |
| `Layer` | #F9F9F9 | #272727 | área de conteúdo |
| `Card` | #FFFFFF | #2B2B2B | cartões, diálogos |
| `TextPrimary` | #1B1B1B | #FFFFFF | texto |
| `TextSecondary` | #616161 | #CFCFCF | legendas (contraste ≥ 5,8:1) |
| `Accent` | #4B4FCF | #A9ABFF | destaque, botão primário, seleção |
| `OnAccent` | #FFFFFF | #16173D | texto sobre o destaque |
| `AccentSubtleBg` / `Fg` | #E9EAF9 / #3A3DB0 | #3F404D / #A9ABFF | selo "Recuperável", ícones de atalho |
| Divisória/bordas | preto 5,8–8% | branco 8–9% | padrão Fluent |

Estados (tokens Fluent, sempre **ícone + texto**, nunca só cor):

| Estado | Claro (texto / fundo) | Escuro (texto / fundo) | Ícone |
|---|---|---|---|
| Seguro | #0F7B0F / #DFF6DD | #6CCB5F / #393D1B | check |
| Atenção · Provável | #9D5D00 / #FFF4CE | #FCE100 / #433519 | triângulo |
| Perigo · Verificar | #C42B1C / #FDE7E9 | #FF99A4 / #442726 | círculo com ! |

Barra de disco: índigo até 75% de uso, âmbar de 75% a 90%, vermelho acima de 90%. Trilho de 8 px, raio 4, e o percentual sempre também em texto.

### Paleta de dados (treemap e rosca, igual nos dois temas)
Vídeo #C2569B · Imagem #3B8BD4 · Executável #2AA5C0 · Compactado #8A7552 · Documento #5E6E96 · Outros #6F737B.
Rosca do resumo: Jogos=Vídeo, Usuário=Imagem, Programas=Executável, Windows=Documento, Temporários=Compactado, **Lixeira=#B39B72 (cor criada no design, não estava no briefing)**, Outros=Outros.

Sobreposições do treemap:
- pasta de programa instalado = contorno índigo de 2 px com filete branco de 1 px por dentro;
- pasta órfã = hachura âmbar a 135° + contorno âmbar com filete.

**Problemas conhecidos da paleta (não resolvidos):**
- Documento e Outros têm a mesma luminosidade (1,06:1).
- Executável fica com 2,9:1 sobre fundo claro.
- Documento fica com 2,8:1 sobre fundo escuro.

---

## 3. Componentes → controles WinUI

| Design | WinUI 3 |
|---|---|
| Botão destaque / padrão / sutil | `Button` com `AccentButtonStyle` / padrão / `SubtleButtonStyle` |
| Busca | `AutoSuggestBox` |
| Filtros (Todos, Grandes, Recentes, Pouco usados) | `SelectorBar` ou `Segmented` (CommunityToolkit). **Fora da V1** |
| Selos | `Border` + `FontIcon` + `TextBlock`; altura 22, raio 4, Caption semibold |
| Tabela de programas | `ListView` / `ItemsRepeater` com cabeçalho; ou `DataGrid` do CommunityToolkit. Linha 40 px, ordenação por Tamanho; coluna de seleção **fora da V1** |
| Árvore de resíduos | `TreeView` com caixas de seleção em três estados |
| Cartão de disco (**fora da V1**) | `Border` (Card) + `ProgressBar` personalizada de 8 px |
| Aviso | `InfoBar` (Informational / Warning / Error) |
| Diálogos | `ContentDialog`. Botão padrão = a opção segura |
| Menu do treemap (**fora da V1**) | `MenuFlyout` |
| Abas de navegador (**fora da V1**) | `SelectorBar` / `TabView` sem fechar |
| Configurações | `SettingsCard` / `SettingsExpander` (CommunityToolkit) |
| Linha do tempo | `ItemsRepeater` com trilho vertical |

---

## 4. Telas (veja `telas/`)

1. **Painel inicial** (**fora da V1**): cartões por disco (C:, D:, USB) com barra, total/usado/livre e tipo; contagem de programas; espaço recuperável estimado (temporários, restos, Lixeira); atalhos. Sem personagem.
2. **Programas**: busca, filtros (**fora da V1**), tabela (ícone, nome, editor, versão, tamanho, data), seleção em lote e barra "Desinstalar (N)" (**fora da V1**), painel de detalhes (caminho, chave de registro, botão copiar).
   - Em < 1200 px o painel de detalhes vira sob demanda (botão "Detalhes").
3. **Desinstalação** em 4 etapas, com indicador de etapas no topo:
   - a) Confirmação, com "Criar ponto de restauração" marcado.
   - a′) Diálogo "Não foi possível criar o ponto de restauração" com "Continuar sem ponto" / "Cancelar" (Cancelar é o padrão).
   - b) Progresso por programa.
   - c) Resíduos em árvore (Arquivos e pastas, Registro, Serviços e Tarefas agendadas, **fora da V1**, entram na V1.1) com selos; os Seguros já vêm marcados; aviso de quarentena de 30 dias.
   - d) Conclusão com espaço liberado, link para o histórico e o personagem.
4. **Mapa de discos, resumo** (**fora da V1**): seletor de unidade, rosca por categoria, tabela de categorias com "Recuperável".
5. **Mapa de discos, treemap** (**fora da V1**): trilha clicável, alternância Treemap/Sunburst (o sunburst não foi desenhado), painel "20 maiores itens", menu de contexto.
   - O menu tem Abrir no Explorer, Desinstalar este programa e Mover para a Lixeira. Para pasta de programa instalado, "Mover para a Lixeira" fica desativado, com explicação.
   - Estado de varredura: barra de progresso, Pausar/Cancelar, mapa preenchendo aos poucos.
6. **Apps da Store** (**fora da V1**): tabela com Remover; apps do sistema bloqueados, cada um com o motivo.
7. **Extensões** (**fora da V1**): abas Chrome/Edge/Firefox/Brave com contagem; agrupadas por perfil; permissões como selos (as amplas em âmbar).
   - Remover exige o navegador fechado.
   - Extensão instalada por política aparece bloqueada.
8. **Histórico e quarentena**: linha do tempo; contagem regressiva dos 30 dias (âmbar a partir de 7 dias); Restaurar / Apagar definitivamente.
9. **Configurações**: Geral, Aparência e idioma, Proteção (ponto de restauração, tempo de quarentena, pastas protegidas), Sobre.
   - Na V1 só: tema, modo simulação (não foi desenhado) e **ver** a lista de proteção. Idioma, ajuste do tempo de quarentena e adicionar pasta protegida estão **fora da V1**.

Diálogos:
- **Boas-vindas em 2 passos** (**fora da V1**): o app, a segurança.
- **Pedido de administrador antes do UAC**: explica que só o módulo de remoção roda elevado. **Fora da V1**: na V1 o app inteiro roda como administrador.
- **Exclusão definitiva**: exige marcar "Entendi que não dá para desfazer"; Cancelar é o padrão.

Estados vazio, carregando e erro de cada tela: `telas/11-estados/`.

## 5. Ícone
- `assets/icone/killpilot-256-plus-original.png`: arte original, para 256 px e acima.
- `killpilot-32.svg`: simplificado, com rosto.
- `killpilot-16.svg`: sem rosto; só a lixeira, a tampa e os óculos.
- **Faltam 24 px e 48 px.** Proposta: usar o desenho de 32 em 24 e reduzir a arte original para 48. No `.ico` final, os 16 e 32 devem ser PNGs ajustados à mão.

## 6. Pendências do design (decidir antes de implementar)
1. Paleta de dados: trocar Outros por um cinza bem mais claro ou mais escuro; definir variante para o tema escuro.
2. "Pouco usados" e "último uso": o Windows não registra o último uso de programas Win32 de forma confiável. Rotular como estimativa ou remover.
3. Tamanho do programa: o `EstimatedSize` do registro costuma faltar ou estar errado. Prever os estados "calculando" e "—".
4. Raio de 4 px nos controles × 8 px pedido no briefing.
