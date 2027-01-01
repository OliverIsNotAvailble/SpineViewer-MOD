## SpineViewer - Local Custom Build Changelog

### Branch VLote — PNG para animações de 0 segundos (2027-01-01)

- Animações Spine sem duração (como `calm`) deixam de abortar a exportação em lote. Cada uma gera **um PNG estático** na pasta `_EXT`, nomeado `<modelo>_<animacao>.png`, enquanto animações com duração maior que zero continuam sendo exportadas no formato de vídeo selecionado.
- O PNG usa o renderizador interno de frames e respeita resolução, posição/rotação da câmera, autoenquadramento estático, imagem/cor de fundo e transparência. A saída é verificada antes da classificação do modelo.
- A exportação segue o mesmo fluxo de staging, cancelamento e proteção contra sobrescrita do VLote.


### Branch VLote — HOLD (2026-12-18)

- Adicionado botão **HOLD → _Hold** junto a EXPORT e NULL no painel VLote. Marca o modelo para análise posterior sem executar exportação.
- Quando todos os modelos de uma subpasta são HOLD, a pasta inteira é movida para `_Hold` **sem modificar nenhum arquivo**: skeletons, atlases, texturas e recursos continuam intactos.
- Em subpastas com decisões mistas, `_Hold` recebe uma cópia **integral e inalterada** da pasta de origem. Os destinos `_Done` e `_Null` continuam classificados separadamente; exportações permanecem em `_EXT`.
- O scanner ignora `_Hold` para não reprocessar itens reservados. Para revisar depois, basta abrir arquivos na pasta `_Hold` ou movê-los novamente para uma subpasta de entrada.
- A decisão HOLD é registrada no progresso, respeita nomes únicos, não sobrescreve arquivos existentes e descarrega os recursos de preview antes da movimentação. Mudanças restritas ao branch `VLote`.


### Branch VLote — 0.4 (2026-11-16)

- **Cor de fundo da VLote passa a ser respeitada no EXPORT.** Corrigido bug em `FFmpegVideoExporterViewModel.ExportVLote` que forçava `SFML.Graphics.Color(0,0,0,255)` para qualquer exportação sem transparência. Agora o painel captura o `SFMLRendererViewModel.BackgroundColor` no clique de EXPORT (snapshot no `VLoteExportOptions.BackgroundColor`) e o FFmpeg usa os mesmos canais RGB no canvas exportado, com alpha 255. Ex.: `#FFC0C0C0` no preview gera RGB `192,192,192` na exportação MP4/WebP/APNG sem transparência. Não altera transparência verdadeira: se `Transparent` estiver ativo, continua usando fundo RGBA `0,0,0,0`, sem imagem de fundo. Se houver BG imagem e transparência desligada, a cor escolhida fica por trás dessa imagem.
- **Corrigidos os três menus ComboBox da VLote** (animação, formato e ajuste do background): o estilo anterior definia fundo escuro/branco mas era sobrescrito pelo template visual global do HandyControl, resultando em caixas **brancas com letras brancas**. Agora os controles da VLote têm template e itens próprios: campo, popup, seleção e hover com fundo grafite/azul escuro e texto branco legível, clique em toda a caixa e seta visível. Estilo isolado na aba VLote; caixas da Base e outros controles não foram modificados.
- O valor de fundo continua editável no campo `Cor de fundo` (formato `#AARRGGBB`) e é salvo normalmente pelo `userstate.json`. Não força o cinza em outros projetos nem muda o padrão da aplicação.
- Alterações somente na `VLote`: `VLotePanel.xaml`, `VLotePanel.xaml.cs`, `Services/VLoteExportOptions.cs`, `ViewModels/Exporters/FFmpegVideoExporterViewModel.cs`, versão e changelog. `main`, README e motor geral do Spine permanecem intactos. Versão `0.16.24-vlote.0.4`.

### Branch VLote — 0.3 (2026-11-16)

- **Preview sincronizado com a configuração da própria VLote.** Ao entrar na aba VLote, a resolução geral do canvas é guardada temporariamente e a viewport SFML recebe a Largura × Altura da aba (por padrão 720×720). Alterações válidas entre 64 e 4096 px atualizam imediatamente a proporção e o enquadramento do preview central; o exportador usa o mesmo `SFMLRenderer` (view/câmera) e a mesma resolução em `ExportVLote`. Ao sair da VLote, as dimensões originais da aba Base são restauradas. A preferência geral salva em `userstate.json` não é contaminada pelas dimensões temporárias do lote.
- **Animação diretamente na VLote**, sem alternar para a aba Base: uma ComboBox reutiliza a coleção `SpineObjectTabViewModel.AnimationTracks` e a propriedade `AnimationTrackViewModel.AnimationName` da track 0. A seleção altera o mesmo modelo/preview e permanece sincronizada com o seletor original da Base; troca automaticamente ao carregar o próximo projeto. Com "Exportar TODAS as animações" desativado, exporta **a animação selecionada** em vez da primeira animação arbitrária do JSON/SKEL. Com a opção ligada, mantém a exportação individual de todas as animações.
- **Painel VLote redesenhado** em preto/carvão/azul, inspirado no FBX Reader: controles com fundo escuro e texto branco, blocos organizados em Fila, Modelo/Animação, Preview/Canvas e Exportação; skins, PMA, animações, escala/posição do modelo, zoom/câmera/rotação/flip, imagem/cor/ajuste de BG, formato, resolução, FPS e opções FFmpeg acessíveis na mesma aba. Coluna lateral VLote ganha largura de 455 px e o preview muda para fundo grafite; ambos voltam ao layout anterior ao sair da aba. **EXPORT/NULL e Cancel ficam sempre visíveis** no rodapé, mesmo rolando as configurações.
- Classificação de projetos exportados passa a usar **`_Done` em vez de `_OK`**, alinhada aos outros readers. O modo `NULL` continua em `_Null` e animações em `_EXT`; a fila continua ignorando `_OK` antigo, `_Done`, `_Null` e `_EXT` durante a leitura. A política já existente de projetos com várias animações/modelos, saídas temporárias completas, nomes únicos e separação de decisões mistas foi preservada, apenas substituindo o destino `_OK` por `_Done`.
- Alterações **somente no branch `VLote`**: `VLotePanel.xaml(.cs)`, `MainWindow.xaml(.cs)`, `VLoteQueue.cs`, `FFmpegVideoExporterViewModel.cs`, versão do `SpineViewer.csproj`, artefato Windows CI e este changelog. A branch `main`, README e arquivos comuns do engine/base não foram modificados. Versão: `0.16.24-vlote.0.3`.
- CI Windows .NET 8 valida a compilação/publish e disponibiliza o artefato `SpineViewer-VLote-0.3-Windows`; o resultado real em modelos Spine precisa de verificação visual e exportação no Windows.

### Branch VLote — 0.2 (2026-10-31)

- Exportação reorganizada em **`<pasta raiz>\_EXT\<subpasta original>\<modelo>\`**, separada das pastas `_OK` e `_Null`. As pastas classificadas continuam contendo seus arquivos Spine, atlas e texturas; os vídeos são mantidos na área de exportação. A varredura recursiva também ignora `_EXT`.
- Cada exportação cria primeiro um diretório temporário exclusivo dentro de `_EXT`; somente após terminar de codificar e verificar os vídeos eles são publicados na pasta definitiva. Destinos existentes recebem sufixos `(1)`, `(2)`, etc., sem sobrescrever. Em falhas ou cancelamentos, os temporários são limpos, o original não é movido e os exports anteriores permanecem.
- O agrupamento de vários `.skel` numa subpasta continua igual; se todos forem OK ou NULL, move a pasta integral, e resultados mistos repartem arquivos de modelo conservando as texturas compartilhadas. Removida a lógica anterior que assumia que o export estaria dentro da pasta fonte e poderia calcular caminho relativo fora dela.
- Adicionado **Premultiply Alpha (PMA)** na aba VLote: vinculado diretamente à propriedade `SpineObjectTabViewModel.UsePma` do programa original (Base > Render), atualizando o mesmo modelo, preview e cópia usada pelo exportador.
- Adicionado painel **Skins** na aba VLote com checkboxes individuais e atalhos **Todas/Nenhuma**. Reutiliza `SpineObjectTabViewModel.Skins`/`SkinViewModel.Status`, atualizando o preview e a exportação, sem necessidade de alternar para a aba Base.
- PMA/Skins ficam indisponíveis durante a exportação para evitar alterar a estrutura do modelo enquanto o FFmpeg usa seus recursos; a lista de skins é atualizada quando o próximo modelo é carregado. O controle PMA é estritamente liga/desliga (sem terceiro estado indeterminado), pois nesta aba há sempre apenas um modelo selecionado.
- Projeto marcado como `0.16.24-vlote.0.2`, interface `VLote 0.2`. Alterados: `VLoteQueue.cs`, `VLotePanel.xaml`, `VLotePanel.xaml.cs`, `SpineViewer.csproj` e este changelog. README e branch `main` preservados.
- Verificação: **build e publicação Windows .NET 8 aprovados** no GitHub Actions (run 41242821754); confirmado que o código de VLote 0.2 compila sem erro. O workflow passou a nomear o artefato **SpineViewer-VLote-0.2-Windows**. Preview, PMA, skins e exportação para `_EXT` ainda precisam de teste funcional com os modelos reais.

### Branch VLote — 0.1 (2026-10-31)

- Criada branch **VLote**, independente do \`main\`. Mantido o SpineViewer existente e o preview central, sem substituir o renderizador SFML nem as opções de exportação tradicionais.
- Nova aba **VLote** na lateral esquerda: selecionar pasta raiz pelo Explorer ou digitar caminho; scanner recursivo localiza \`.skel\`, \`.skel.bytes\` e \`.json\` com \`.atlas\` correspondente. Ignora permanentemente \`_OK\`, \`_Null\` e \`_VLote_Exports\` em qualquer profundidade, além de junctions/symlinks. Somente modelos em subpastas da raiz são processados.
- Fila **um modelo por vez** com preview real na área central, configurações de exportação na lateral (largura, altura, FPS, formato MP4/WebP/APNG/GIF/WebM/MKV/MOV, CRF, qualidade, velocidade, transparência quando suportada, looping, auto enquadramento e exportação de todas as animações).
- **EXPORTAR → OK** usa o motor FFmpeg e a câmera atual do SpineViewer, exporta cada animação individualmente para \`_VLote_Exports/<modelo>/\`, verifica que cada arquivo existe e tem bytes e só então classifica o modelo. Não sobrescreve exports anteriores (sufixo incremental).
- **NULL → _Null** marca o modelo como descartado sem exportar. Quando houver vários \`.skel\` na mesma subpasta, a pasta original **só é movimentada quando todos estiverem classificados**. Homogênea: move a pasta inteira para \`_OK\` ou \`_Null\`; mista: prepara duas cópias, remove de cada uma o \`.skel\`/atlas/exports de outra categoria e mantém texturas e recursos compartilhados em ambas; só então remove os arquivos originais.
- Pastas com o mesmo nome nunca são sobrescritas; usa \`(1)\`, \`(2)\` etc. Caminhos simbólicos são rejeitados por segurança nas cópias; em caso de falha no FFmpeg/movimentação, a origem é preservada.
- Progresso \`concluídos/total/restantes\` aparece **no lugar do console inferior** quando a aba VLote está ativa. O console volta ao selecionar as demais abas. Progresso de decisões pendentes de mover é salvo em \`.vlote-progress.json\` na raiz, permitindo retomar após interrupções.
- Proteções: desativa classificações enquanto exporta; Cancelar interrompe quando o motor permite; carrega apenas um modelo por vez, descarrega recursos antes de mover, impede arquivos de saída vazios, impede MP4 com transparência. Se não conseguir carregar, mantém botão NULL disponível.
- Alterados: \`MainWindow.xaml\`, \`MainWindow.xaml.cs\`, \`FFmpegVideoExporterViewModel.cs\`, \`SpineViewer.csproj\`, \`ChangLog.MD\`. Novos: \`VLotePanel.xaml(.cs)\`, \`Services/VLoteQueue.cs\`, \`Services/VLoteExportOptions.cs\`, workflow de teste \`vlote-build.yml\`. \`README\` intacto.
- Limitações da v0.1: movimentação por **pasta de primeiro nível** (não arquivos soltos diretamente na raiz); configurador de lote exclusivo na aba VLote, sem atalho adicional na aba Canvas nesta versão. O visual real e a compatibilidade dos arquivos variam conforme a versão Spine e requerem teste com arquivos reais.
- Verificação: CI inicial falhou somente porque o restore não incluía o RID `win-x64` (NETSDK1047). Workflow corrigido com `dotnet restore -r win-x64`. Os imports explícitos do projeto WPF foram corrigidos. **Windows .NET 8 CI PASSOU**, incluindo publicação do executável: https://github.com/OliverIsNotAvailble/SpineViewer-MOD/actions/runs/41214313121 — artifact `SpineViewer-VLote-0.1-Windows` (ID `13046574254`, aproximadamente 9,9 MB). O preview em arquivos reais e os movimentos de pasta devem ser testados pelo usuário antes de aplicar a um acervo sem backup.



### V3

* Adicionado suporte para exportar vídeos com imagem de fundo embutida.
* A imagem de BG selecionada no preview agora também é renderizada no export FFmpeg.
* O export respeita a viewport atual, posição, zoom e resolução custom configurada no programa.
* Permite exportar MP4/GIF/WebP/APNG/MOV já com fundo pronto, sem precisar juntar BG manualmente em editor de vídeo.
* Mantém compatibilidade com export transparente quando nenhuma imagem de fundo está selecionada.

Arquivos alterados:

* `Spine/Exporters/BaseExporter.cs`
* `SpineViewer/ViewModels/Exporters/FFmpegVideoExporterViewModel.cs`

### V2

* Adicionada opção para exportar todas as animações de uma vez.
* Adicionado checkbox `Export all animations` na janela de export FFmpeg.
* Export All usa a viewport atual do preview, mantendo alinhamento manual com BG/posição/zoom.
* Corrigido problema de attachments/nodes herdados entre animações usando reset de setup pose antes de aplicar cada animação.
* Alterada nomenclatura dos arquivos exportados para usar apenas o nome da animação.

  * Exemplo: `idle.mp4`, `walk.mp4`, `attack.mp4`
* Removidos timestamp, hash, FPS e nome do modelo do nome final do arquivo.

Arquivos alterados:

* `SpineViewer/ViewModels/Exporters/VideoExporterViewModel.cs`
* `SpineViewer/Views/ExporterDialogs/FFmpegVideoExporterDialog.xaml`

### Observações de uso

* Para manter o enquadramento correto, usar `AutoResolution` desligado.
* Recomendo definir a resolução custom baseada no tamanho do BG.
* Se houver animações com nomes repetidos, arquivos podem ser sobrescritos.
* O BG embutido usa a imagem atualmente selecionada no preview.
