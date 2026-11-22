# Mapa UI com cantos arredondados

## Aplicacao recomendada

1. Aguarde o Unity importar os arquivos e termine o Play Mode.
2. Na Hierarchy, selecione exatamente `Player/Canvas Menu/Image Menu/Button Map/Panel Map/Image`.
3. Confira que **Source Image** desse Image continua sendo o sprite `mapa`.
4. Execute **My Reincarnation > Mapa > Aplicar cantos arredondados ao Image selecionado**.
5. No Inspector, o Image deve ter Material = `RoundedMapUI`, Image Type = Simple, Preserve Aspect ligado e Use Sprite Mesh desligado. O componente `Rounded Map Image` deve estar habilitado.
6. Selecione `Assets/MapUIRounded/RoundedMapUI.mat` no Project e ajuste **Corner Radius (fraction of shortest side)**. `0.08` equivale a 8% do menor lado; `0` deixa os cantos retos; `0.5` e o limite. Ajuste visualmente para corresponder ao painel branco existente.
7. Confira o resultado e salve a cena manualmente. A ferramenta nao salva nem aplica overrides ao prefab automaticamente. Ctrl+Z desfaz a aplicacao.

## Aplicacao manual pelo Inspector

No MESMO Image que ja contem o mapa:

- Mantenha Source Image = mapa.
- Arraste `Assets/MapUIRounded/RoundedMapUI.mat` para **Image > Material**.
- Defina **Image Type = Simple**, marque **Preserve Aspect** e desmarque **Use Sprite Mesh**, caso apareca.
- Use **Add Component > My Reincarnation > UI > Rounded Map Image**.
- Ajuste o raio no Inspector do material. O componente e necessario para fornecer as dimensoes reais da geometria ao shader, inclusive depois de redimensionar o Image.

Nao coloque o mapa no campo de textura do material: o CanvasRenderer fornece o Source Image automaticamente. Nao use Set Native Size nem altere escalas, anchors ou dimensoes para aplicar esta correcao.

Preserve Aspect exibe o mapa inteiro sem esticar sua textura; se as proporcoes do sprite e do painel forem diferentes, pode haver margens. O efeito acompanha os limites da imagem exibida. Escalas nao uniformes ja existentes nos ancestrais continuam afetando qualquer UI.

## Escopo e preservacao

Somente o Image selecionado recebe material, configuracao de desenho e um componente visual novo. Nenhum sprite e substituido, nenhum objeto e criado, nenhum componente e removido. Transform, Player, XR Origin, Viewport, Rect Mask 2D, eventos de zoom, raycasts e outros menus nao sao editados.

O efeito recorta o proprio Image. Um Rect Mask 2D em um Viewport FILHO nao mascara o Image pai; ele continua mascarando seus descendentes. O shader nao adiciona mascaramento arredondado aos filhos. Pixels transparentes revelam o que estiver atras, inclusive o painel branco existente. A area de interacao original e preservada.

## Validacao

- Os dois scripts C# compilaram com o compilador e assemblies locais do Unity 6000.3.10f1, incluindo UnityEngine.UI. Passaram 54 verificacoes numericas do centro, quatro cantos e limite circular em formatos horizontal, vertical e quadrado. A referencia GUID do material ao shader foi conferida.
- Implementacao: stencil padrao do uGUI, UNITY_UI_CLIP_RECT com softness, UNITY_UI_ALPHACLIP, ZTest unity_GUIZTestMode, sem escrita de profundidade, blending de alpha e macros de instancia/estereo. Sem iluminacao ou dependencia de camera/RenderTexture adicional.
- Textura: uma amostragem; UV xy original mantida inclusive para atlas. UV zw carrega somente a posicao do recorte. Nao requer alterar canais do Canvas.
- O material de renderizacao e uma instancia temporaria por Image, preservando os parametros de stencil recebidos. Nenhum material compartilhado de Mask e modificado.
- A inspecao dos arquivos salvos encontrou Panel Map nos dois prefabs Player, mas nao a hierarquia completa com Viewport e botoes de zoom descrita na solicitacao. A ferramenta valida o caminho na Hierarchy atual e recusa selecoes diferentes.
- Compilacao/renderizacao do shader no Editor, teste visual em World Space e teste Android/Quest 2 devem ser realizados no projeto aberto. A presenca dos recursos no codigo nao substitui essa validacao no dispositivo.

Antes de salvar, abra o mapa e confira os quatro cantos sobre um fundo contrastante, o centro e os detalhes visiveis, raio 0/0.08/0.5, ambos os olhos e botoes + e -. Confira se Viewport e Rect Mask 2D continuam com seus valores originais. Se existir UI Mask ancestral, confira tambem o recorte e a reabertura do painel. Observe que transparencia visual nao muda o hit-test retangular existente.

Referencia de funcionamento das mascaras: https://github.com/Unity-Technologies/uGUI/blob/main/com.unity.ugui/Runtime/UGUI/UI/Core/RectMask2D.cs
