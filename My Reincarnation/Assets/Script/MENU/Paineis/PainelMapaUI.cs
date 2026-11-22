using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Mapa do menu VR. O marcador do jogador fica SEMPRE no centro e o mapa se desloca por baixo dele,
/// entao o ponto nunca sai da tela. O mapa e uma camera ortografica vista de cima, renderizada
/// sob demanda numa RenderTexture pequena (so com o painel aberto), pensado para o Quest 2.
/// </summary>
[ExecuteAlways]
public class PainelMapaUI : PainelMenuBase
{
    [Header("Mapa")]
    [SerializeField, Tooltip("Metros visiveis na largura do mapa ao abrir.")] private float alcanceInicialMetros = 80f;
    [SerializeField] private float alcanceMinimo = 25f;
    [SerializeField] private float alcanceMaximo = 300f;
    [SerializeField, Tooltip("Resolucao (px) da textura do mapa. 512 e suficiente no Quest 2.")] private int resolucaoTextura = 512;
    [SerializeField, Tooltip("Altura da camera acima do jogador.")] private float alturaCamera = 150f;
    [SerializeField, Tooltip("Camadas desenhadas no mapa (a camada UI e sempre ignorada).")] private LayerMask camadasVisiveis = ~0;
    [SerializeField, Tooltip("Tempo minimo entre dois desenhos do mapa.")] private float intervaloMinimoRender = 0.25f;

    // A textura cobre Margem x o tamanho visivel: assim da para deslizar suavemente sem redesenhar a cada frame.
    private const float Margem = 1.5f;

    private Camera cameraMapa;
    private RenderTexture textura;
    private RawImage imagemMapa;
    private RectTransform viewport;
    private RectTransform marcador;
    private TextMeshProUGUI textoPosicao;
    private TextMeshProUGUI textoAlcance;

    private float alcance;
    private float alcanceRender;
    private float aspectoRender = 1f;
    private Vector2 centroRender;
    private float ultimoRender = -999f;
    private bool renderizando;
    private bool renderizadoUmaVez;
    private bool abrir;

    // O layout do mapa e montado a mao na cena: Panel Map > "Image" (area do mapa), "Button +" e "Button -".
    // Nada de interface e gerado por codigo, exceto a RawImage do mapa, a seta e os pontos dentro da "Image".
    protected override bool ConstruirAutomaticamente => false;

    protected override void ConstruirConteudo(RectTransform area) { }

    private RectTransform areaMapa;
    private RectTransform molduraMapa;
    [Header("Limite visivel da imagem mapa")]
    [Tooltip("Margens normalizadas: esquerda, base, direita, topo. Medidas na sprite mapa.png; nao alteram o RectTransform da Image.")]
    [SerializeField] private Vector4 margensImagemMapa = new Vector4(66f / 1448f, 135f / 1086f, 67f / 1448f, 139f / 1086f);
    private bool configurado;
    private Button botaoMais, botaoMenos;
    private float ultimoLado = -1f;
    private float escalaMarcadores = 1f;

    private Transform AcharFilho(string nome, bool filhoDireto)
    {
        Transform[] todos = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < todos.Length; i++)
        {
            Transform t = todos[i];
            if (t == transform || t.name != nome) continue;
            if (filhoDireto && t.parent != transform) continue;
            return t;
        }
        return null;
    }

    private bool Configurar()
    {
        if (configurado) return viewport != null;

        Transform img = AcharFilho("Image", true) ?? AcharFilho("Image", false);
        areaMapa = img as RectTransform;
        if (areaMapa == null)
        {
            Debug.LogWarning("[PainelMapa] Nao encontrei o objeto 'Image' (area do mapa) dentro de '" + name + "'.", this);
            return false;
        }

        alcance = Mathf.Clamp(alcanceInicialMetros, alcanceMinimo, alcanceMaximo);

        // O retangulo da sprite inclui margens transparentes. O conteudo ocupa apenas o desenho visivel.
        // Substitui somente o Viewport gerado por este painel, evitando copias apos recarregar scripts.
        for (int i = areaMapa.childCount - 1; i >= 0; i--)
        {
            Transform antigo = areaMapa.GetChild(i);
            if (antigo.name != "Viewport" || antigo.Find("Conteudo/Mapa") == null) continue;
            antigo.gameObject.SetActive(false);
            Destroy(antigo.gameObject);
        }
        RectTransform moldura = ConstrutorUIMenu.CriarRetangulo("Viewport", areaMapa);
        molduraMapa = moldura;
        moldura.gameObject.layer = 5;
        ConstrutorUIMenu.Esticar(moldura);
        moldura.gameObject.AddComponent<RectMask2D>();

        viewport = ConstrutorUIMenu.CriarRetangulo("Conteudo", moldura);
        viewport.gameObject.layer = 5;
        viewport.anchorMin = viewport.anchorMax = viewport.pivot = new Vector2(0.5f, 0.5f);

        GameObject goMapa = new GameObject("Mapa", typeof(RectTransform), typeof(RawImage));
        goMapa.transform.SetParent(viewport, false);
        goMapa.layer = 5;
        ConstrutorUIMenu.Esticar((RectTransform)goMapa.transform);
        imagemMapa = goMapa.GetComponent<RawImage>();
        imagemMapa.color = new Color(1f, 1f, 1f, 0f);   // so aparece depois do primeiro desenho
        imagemMapa.raycastTarget = false;

        // Cantos arredondados (shader). Raio ajustavel em Assets/Resources/MapUIRounded/RoundedMapUI.mat > Corner Radius.
        Material arredondado = Resources.Load<Material>("MapUIRounded/RoundedMapUI");
        if (arredondado != null)
        {
            imagemMapa.material = arredondado;
            goMapa.AddComponent<MyReincarnation.UI.RoundedMapGraphic>();
        }
        else Debug.LogWarning("[PainelMapa] Material 'MapUIRounded/RoundedMapUI' nao encontrado em Resources; mapa com cantos retos.", this);

        // Marcador do jogador: sempre no centro.
        Image seta = ConstrutorUIMenu.CriarImagem("MarcadorJogador", viewport, new Color(1f, 0.85f, 0.2f, 1f));
        seta.sprite = ConstrutorUIMenu.ObterSpriteSeta();
        seta.raycastTarget = false;
        seta.gameObject.layer = 5;
        marcador = seta.rectTransform;
        marcador.anchorMin = marcador.anchorMax = new Vector2(0.5f, 0.5f);
        marcador.anchoredPosition = Vector2.zero;

        // Botoes de zoom ja existentes na cena.
        Transform bMais = AcharFilho("Button +", false);
        Transform bMenos = AcharFilho("Button -", false);
        Button mais = bMais != null ? bMais.GetComponent<Button>() : null;
        Button menos = bMenos != null ? bMenos.GetComponent<Button>() : null;
        botaoMais = mais; botaoMenos = menos;
        if (mais != null) mais.onClick.AddListener(Aproximar);
        else Debug.LogWarning("[PainelMapa] 'Button +' (com componente Button) nao encontrado.", this);
        if (menos != null) menos.onClick.AddListener(Afastar);
        else Debug.LogWarning("[PainelMapa] 'Button -' (com componente Button) nao encontrado.", this);

        // Textos opcionais (se existirem com estes nomes).
        Transform tAlcance = AcharFilho("Alcance", false);
        Transform tPosicao = AcharFilho("Posicao", false);
        textoAlcance = tAlcance != null ? tAlcance.GetComponent<TextMeshProUGUI>() : null;
        textoPosicao = tPosicao != null ? tPosicao.GetComponent<TextMeshProUGUI>() : null;

        ultimoLado = -1f;
        AjustarViewport();
        AtualizarTextoAlcance();
        configurado = true;
        return true;
    }

    public void Aproximar() { AlterarAlcance(0.7f); }
    public void Afastar() { AlterarAlcance(1f / 0.7f); }

    // Mantem o layout editado pelo usuario e enquadra o conteudo dentro da parte opaca da sprite.
    private void AjustarViewport()
    {
        if (areaMapa == null || viewport == null || molduraMapa == null) return;
        Image imagemOriginal = areaMapa.GetComponent<Image>();
        Sprite sprite = imagemOriginal != null ? (imagemOriginal.overrideSprite != null ? imagemOriginal.overrideSprite : imagemOriginal.sprite) : null;
        // Outras sprites nao herdam os recuos especificos de mapa.png.
        Vector4 m = sprite != null && sprite.name == "mapa" ? margensImagemMapa : Vector4.zero;
        m.x = Mathf.Clamp(m.x, 0f, 0.45f); m.y = Mathf.Clamp(m.y, 0f, 0.45f);
        m.z = Mathf.Clamp(m.z, 0f, 0.45f); m.w = Mathf.Clamp(m.w, 0f, 0.45f);
        molduraMapa.anchorMin = new Vector2(m.x, m.y);
        molduraMapa.anchorMax = new Vector2(1f - m.z, 1f - m.w);
        molduraMapa.offsetMin = molduraMapa.offsetMax = Vector2.zero;
        Vector2 tamanho = areaMapa.rect.size;
        Vector2 s = new Vector2(tamanho.x * (1f - m.x - m.z), tamanho.y * (1f - m.y - m.w));
        Vector3 e = areaMapa.lossyScale;
        float sx = Mathf.Max(1e-5f, Mathf.Abs(e.x));
        float sy = Mathf.Max(1e-5f, Mathf.Abs(e.y));
        float razao = sx / sy;
        float chave = s.x + s.y * 1000f + razao * 1000000f;
        if (s.x <= 0f || s.y <= 0f || Mathf.Abs(chave - ultimoLado) < 1e-6f) return;
        ultimoLado = chave;
        viewport.sizeDelta = new Vector2(s.x, s.y / razao);
        viewport.anchoredPosition = Vector2.zero;
        viewport.localScale = new Vector3(1f, razao, 1f);
        escalaMarcadores = Mathf.Min(s.x, s.y / razao) / 600f;
        if (marcador != null) marcador.sizeDelta = new Vector2(48f, 48f) * escalaMarcadores;
    }

    private float AspectoAtual()
    {
        return viewport != null && viewport.rect.width > 1e-5f ? viewport.rect.height / viewport.rect.width : 1f;
    }

    protected override void AoAbrir()
    {
        abrir = true;
        proximaVarredura = 0f;
        if (!Application.isPlaying) return;   // no Editor nada e gerado: o layout e o da cena
        if (!Configurar()) { abrir = false; return; }
        GarantirCamera();
        renderizadoUmaVez = false;   // forca um desenho novo ao abrir
    }

    protected override void AoFechar()
    {
        abrir = false;
        StopAllCoroutines();
        renderizando = false;
        if (cameraMapa != null) cameraMapa.enabled = false;
    }

    private void OnDestroy()
    {
        AoFechar();
        if (botaoMais != null) botaoMais.onClick.RemoveListener(Aproximar);
        if (botaoMenos != null) botaoMenos.onClick.RemoveListener(Afastar);
        if (cameraMapa != null) Destroy(cameraMapa.gameObject);
        if (textura != null)
        {
            textura.Release();
            Destroy(textura);
        }
    }

    private void Update()
    {
        if (!Application.isPlaying || !abrir || imagemMapa == null) return;
        AjustarViewport();

        Transform alvo = ObterAlvo();
        if (alvo == null) return;

        Vector3 p = alvo.position;
        Vector2 delta = new Vector2(p.x - centroRender.x, p.z - centroRender.y);
        float lado = alcanceRender * Margem * Mathf.Max(1f, aspectoRender);   // metros cobertos pela textura
        float folgaX = Mathf.Max(0.01f, (lado - alcanceRender) * 0.5f);
        float folgaY = Mathf.Max(0.01f, (lado - alcanceRender * aspectoRender) * 0.5f);

        bool precisa = !renderizadoUmaVez
            || Mathf.Abs(delta.x) > folgaX * 0.7f
            || Mathf.Abs(delta.y) > folgaY * 0.7f
            || Mathf.Abs(alcance - alcanceRender) > 0.01f
            || Mathf.Abs(AspectoAtual() - aspectoRender) > 0.01f
            || Time.unscaledTime - ultimoRender > 3f;

        if (precisa && !renderizando && Time.unscaledTime - ultimoRender >= intervaloMinimoRender)
            StartCoroutine(RenderizarMapa(alvo));

        // A renderizacao publica seu centro somente quando a textura esta pronta.
        AtualizarUV(new Vector2(p.x - centroRender.x, p.z - centroRender.y));

        // Marcador gira com a direcao do olhar; o mapa fica fixo com o norte para cima.
        float yaw = alvo.eulerAngles.y;
        marcador.localRotation = Quaternion.Euler(0f, 0f, -yaw);
        marcador.anchoredPosition = Vector2.zero;

        if (Time.unscaledTime >= proximaVarredura)
        {
            proximaVarredura = Time.unscaledTime + IntervaloVarredura;
            VarrerInimigos();
        }
        AtualizarMarcadoresInimigos(p);

        if (textoPosicao != null)
            textoPosicao.text = "X: " + Mathf.RoundToInt(p.x) + "\nZ: " + Mathf.RoundToInt(p.z);
    }

    // ---------------- Monstros no mapa ----------------
    private struct AlvoMapa
    {
        public Transform transform;
        public bool chefe;
    }

    private const float IntervaloVarredura = 0.5f;
    private const int MaxMarcadores = 80;
    private static readonly Color CorMonstro = new Color(0.95f, 0.15f, 0.15f, 1f);
    private static readonly Color CorChefe = new Color(1f, 0.55f, 0.1f, 1f);

    private readonly List<AlvoMapa> alvosMapa = new List<AlvoMapa>(64);
    private readonly List<Image> marcadoresInimigos = new List<Image>(32);
    private float proximaVarredura;

    // Lista os monstros vivos e ativos. So roda com o mapa aberto, a cada 0,5 s.
    private void VarrerInimigos()
    {
        alvosMapa.Clear();
        foreach (SlimeIA m in FindObjectsByType<SlimeIA>(FindObjectsSortMode.None)) if (!m.Morto) Adicionar(m.transform, false);
        foreach (GoblinIA m in FindObjectsByType<GoblinIA>(FindObjectsSortMode.None)) if (!m.Morto) Adicionar(m.transform, false);
        foreach (RaposaIA m in FindObjectsByType<RaposaIA>(FindObjectsSortMode.None)) if (!m.Morto) Adicionar(m.transform, false);
        foreach (TopeiraIA m in FindObjectsByType<TopeiraIA>(FindObjectsSortMode.None)) if (!m.Morto) Adicionar(m.transform, false);
        foreach (CogumeloIA m in FindObjectsByType<CogumeloIA>(FindObjectsSortMode.None)) if (!m.Morto) Adicionar(m.transform, false);
        foreach (EsperitoDeFogoIA m in FindObjectsByType<EsperitoDeFogoIA>(FindObjectsSortMode.None)) if (!m.Morto) Adicionar(m.transform, false);
        foreach (OrcIA m in FindObjectsByType<OrcIA>(FindObjectsSortMode.None)) if (!m.Morto) Adicionar(m.transform, true);
        Transform jogador = ObterAlvo();
        if (jogador != null)
        {
            Vector3 centro = jogador.position;
            alvosMapa.Sort((a, b) => DistanciaPlanaQuadrada(a.transform.position, centro).CompareTo(DistanciaPlanaQuadrada(b.transform.position, centro)));
        }
    }

    private static float DistanciaPlanaQuadrada(Vector3 a, Vector3 b)
    {
        float x = a.x - b.x, z = a.z - b.z;
        return x * x + z * z;
    }

    private void Adicionar(Transform t, bool chefe)
    {
        alvosMapa.Add(new AlvoMapa { transform = t, chefe = chefe });
    }

    private void AtualizarMarcadoresInimigos(Vector3 centro)
    {
        if (viewport == null) return;

        float largura = viewport.rect.width;
        float altura = viewport.rect.height;
        float pixelsPorMetro = largura / Mathf.Max(1f, alcance);
        int usados = 0;

        for (int i = 0; i < alvosMapa.Count && usados < MaxMarcadores; i++)
        {
            Transform t = alvosMapa[i].transform;
            if (t == null || !t.gameObject.activeInHierarchy) continue;

            bool chefe = alvosMapa[i].chefe;
            float tamanho = (chefe ? 26f : 16f) * escalaMarcadores;
            Vector3 pos = t.position;
            float x = (pos.x - centro.x) * pixelsPorMetro;   // leste = direita
            float y = (pos.z - centro.z) * pixelsPorMetro;   // norte = cima

            float meio = tamanho * 0.5f;
            if (Mathf.Abs(x) > largura * 0.5f - meio || Mathf.Abs(y) > altura * 0.5f - meio) continue;

            Image img = ObterMarcadorInimigo(usados);
            img.gameObject.SetActive(true);
            img.color = chefe ? CorChefe : CorMonstro;
            img.rectTransform.sizeDelta = new Vector2(tamanho, tamanho);
            img.rectTransform.anchoredPosition = new Vector2(x, y);
            usados++;
        }

        for (int i = usados; i < marcadoresInimigos.Count; i++)
            if (marcadoresInimigos[i] != null && marcadoresInimigos[i].gameObject.activeSelf)
                marcadoresInimigos[i].gameObject.SetActive(false);
    }

    private Image ObterMarcadorInimigo(int indice)
    {
        while (marcadoresInimigos.Count <= indice)
        {
            Image img = ConstrutorUIMenu.CriarImagem("Monstro" + marcadoresInimigos.Count, viewport, CorMonstro);
            img.sprite = ConstrutorUIMenu.ObterSpriteCirculo();
            img.gameObject.layer = 5;
            img.raycastTarget = false;
            RectTransform rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            marcadoresInimigos.Add(img);
            if (marcador != null) marcador.SetAsLastSibling();   // a seta do jogador fica por cima
        }
        return marcadoresInimigos[indice];
    }

    private void AtualizarUV(Vector2 delta)
    {
        if (!renderizadoUmaVez || alcanceRender <= 0f) return;

        float tamanhoTextura = alcanceRender * Margem * Mathf.Max(1f, aspectoRender);   // metros cobertos pela textura
        float asp = aspectoRender;
        float w = Mathf.Clamp01(alcance / tamanhoTextura);          // fracao visivel (largura)
        float h = Mathf.Clamp01(alcance * asp / tamanhoTextura);    // fracao visivel (altura)
        bool coberto = alcance <= tamanhoTextura && alcance * asp <= tamanhoTextura
            && Mathf.Abs(delta.x) <= (tamanhoTextura - alcance) * 0.5f
            && Mathf.Abs(delta.y) <= (tamanhoTextura - alcance * asp) * 0.5f;
        // Durante teleportes, aguarda a imagem correta em vez de exibir terreno deslocado.
        imagemMapa.color = coberto ? Color.white : new Color(1f, 1f, 1f, 0f);
        float x = 0.5f - w * 0.5f + delta.x / tamanhoTextura;
        float y = 0.5f - h * 0.5f + delta.y / tamanhoTextura;
        x = Mathf.Clamp(x, 0f, 1f - w);
        y = Mathf.Clamp(y, 0f, 1f - h);
        imagemMapa.uvRect = new Rect(x, y, w, h);
    }

    private IEnumerator RenderizarMapa(Transform alvo)
    {
        renderizando = true;
        GarantirCamera();
        if (cameraMapa == null || textura == null)
        {
            renderizando = false;
            yield break;
        }

        float novoAlcance = alcance;
        float novoAspecto = AspectoAtual();
        Vector3 p = alvo.position;
        Vector2 novoCentro = new Vector2(p.x, p.z);

        cameraMapa.orthographicSize = novoAlcance * Margem * Mathf.Max(1f, novoAspecto) * 0.5f;
        cameraMapa.transform.position = new Vector3(p.x, p.y + alturaCamera, p.z);
        cameraMapa.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        cameraMapa.farClipPlane = alturaCamera * 2f + 300f;

        cameraMapa.enabled = true;     // renderiza no fim deste frame
        yield return null;
        cameraMapa.enabled = false;
        if (!abrir || imagemMapa == null) { renderizando = false; yield break; }
        alcanceRender = novoAlcance;
        aspectoRender = novoAspecto;
        centroRender = novoCentro;

        imagemMapa.texture = textura;
        imagemMapa.color = Color.white;
        renderizadoUmaVez = true;
        ultimoRender = Time.unscaledTime;
        renderizando = false;
    }

    private void GarantirCamera()
    {
        if (textura == null)
        {
            int res = Mathf.Clamp(resolucaoTextura, 128, 1024);
            textura = new RenderTexture(res, res, 16, RenderTextureFormat.Default);
            textura.name = "MapaRT";
            textura.antiAliasing = 1;
            textura.wrapMode = TextureWrapMode.Clamp;
            textura.filterMode = FilterMode.Bilinear;
        }

        if (cameraMapa != null) return;

        GameObject go = new GameObject("CameraMapa");
        cameraMapa = go.AddComponent<Camera>();
        cameraMapa.orthographic = true;
        cameraMapa.clearFlags = CameraClearFlags.SolidColor;
        cameraMapa.backgroundColor = new Color(0.04f, 0.06f, 0.05f, 1f);
        cameraMapa.cullingMask = camadasVisiveis.value & ~(1 << 5);
        cameraMapa.nearClipPlane = 1f;
        cameraMapa.targetTexture = textura;
        cameraMapa.useOcclusionCulling = false;
        cameraMapa.allowHDR = false;
        cameraMapa.allowMSAA = false;
        cameraMapa.depth = -100f;
        cameraMapa.enabled = false;

        UniversalAdditionalCameraData dados = go.AddComponent<UniversalAdditionalCameraData>();
        dados.allowXRRendering = false;
        dados.renderShadows = false;
        dados.renderPostProcessing = false;
        dados.antialiasing = AntialiasingMode.None;
    }

    private void AlterarAlcance(float fator)
    {
        alcance = Mathf.Clamp(alcance * fator, alcanceMinimo, alcanceMaximo);
        AtualizarTextoAlcance();
    }

    private void AtualizarTextoAlcance()
    {
        if (textoAlcance != null) textoAlcance.text = "Alcance: " + Mathf.RoundToInt(alcance) + " m";
    }

    private static Transform ObterAlvo()
    {
        Camera principal = Camera.main;
        if (principal != null) return principal.transform;
        GameObject jogador = GameObject.FindWithTag("Player");
        return jogador != null ? jogador.transform : null;
    }
}
