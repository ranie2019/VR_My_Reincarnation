using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Mini espelho do painel Status: renderiza o avatar real do jogador (e todo o
/// equipamento vestido, que fica parenteado nos ossos do avatar) em uma
/// RenderTexture exibida por um RawImage dentro da moldura azul.
///
/// Isolamento do cenário: a câmera do espelho só enxerga uma layer dedicada
/// ("EspelhoAvatar"). Os objetos do avatar são movidos para essa layer apenas
/// durante a renderização da câmera do espelho (beginCameraRendering ->
/// endCameraRendering) e restaurados em seguida. Fora desse instante nada
/// muda: física, raycasts XR e a câmera principal continuam vendo as layers
/// originais. Mesmo padrão usado pelo EquiparElmo para ocultar o elmo da
/// câmera local, portanto os dois sistemas convivem.
///
/// Custo (Quest 2): uma câmera extra, sem sombras, sem pós-processamento, sem
/// XR, em textura pequena, renderizando apenas enquanto o painel está aberto e
/// a uma taxa reduzida (padrão 30 quadros/s).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RawImage))]
public class EspelhoAvatar : MonoBehaviour
{
    [Header("Avatar (busca automática pelo AvatarBody do Player)")]
    [SerializeField] private AvatarBody avatarBody;
    [Tooltip("Raízes cujos Renderers aparecem no espelho. Vazio = cabeça, corpo e mãos do AvatarBody.")]
    [SerializeField] private Transform[] raizesAvatar;
    [Tooltip("Raízes adicionais opcionais (ex.: controles, para mostrar a arma segurada). Deixe vazio se não quiser.")]
    [SerializeField] private Transform[] raizesExtras;

    [Header("Enquadramento")]
    [Tooltip("Distância da câmera do espelho até o avatar, em metros.")]
    [SerializeField] private float distanciaCamera = 2.2f;
    [Tooltip("Altura da câmera em relação à cabeça do avatar (negativo = abaixo).")]
    [SerializeField] private float alturaCameraRelativaCabeca = -0.6f;
    [Tooltip("Altura do ponto para onde a câmera olha, em relação à cabeça.")]
    [SerializeField] private float alturaAlvoRelativaCabeca = -0.7f;
    [SerializeField, Range(10f, 90f)] private float campoDeVisao = 50f;
    [Tooltip("Suaviza o giro da câmera do espelho quando o jogador vira a cabeça (0 = instantâneo).")]
    [SerializeField] private float suavizacaoGiro = 8f;
    [Tooltip("Inverte horizontalmente, como um espelho de verdade.")]
    [SerializeField] private bool efeitoEspelho = true;

    [Header("Giro manual (botões abaixo do espelho)")]
    [Tooltip("Botão que gira a visão do avatar para a esquerda. Deixe vazio para desativar.")]
    [SerializeField] private Button botaoGirarEsquerda;
    [Tooltip("Botão que gira a visão do avatar para a direita. Deixe vazio para desativar.")]
    [SerializeField] private Button botaoGirarDireita;
    [Tooltip("Quantos graus cada clique gira o avatar.")]
    [SerializeField, Range(5f, 180f)] private float grausPorClique = 45f;
    [Tooltip("Segundos sem clicar nos botões até o avatar voltar de frente.")]
    [SerializeField] private float tempoParaVoltar = 7f;
    [Tooltip("Velocidade do giro (maior = mais rápido). Também vale para o retorno.")]
    [SerializeField] private float suavizacaoGiroManual = 6f;
    [Tooltip("Marque se os botões estiverem girando para o lado contrário ao esperado.")]
    [SerializeField] private bool inverterSentidoBotoes = false;

    [Header("Renderização")]
    [Tooltip("Nome da layer usada só pela câmera do espelho. Criada no TagManager (índice 8).")]
    [SerializeField] private string nomeCamadaEspelho = "EspelhoAvatar";
    [Tooltip("Usada se a layer pelo nome não existir.")]
    [SerializeField, Range(8, 31)] private int indiceCamadaReserva = 8;
    [Tooltip("Altura da textura em pixels; a largura segue a proporção da moldura.")]
    [SerializeField, Range(64, 1024)] private int alturaTextura = 512;
    [Tooltip("Quadros por segundo do espelho (0 = todo frame). 30 é suficiente e economiza GPU no Quest.")]
    [SerializeField, Range(0, 90)] private int quadrosPorSegundo = 30;
    [Tooltip("Cor de fundo. Alfa 0 deixa o painel aparecer atrás do avatar. Se o fundo sair preto no Quest, use uma cor opaca escura.")]
    [SerializeField] private Color corFundo = new Color(0f, 0f, 0f, 0f);
    [Tooltip("Intervalo (s) para reler a lista de Renderers do avatar (captura equipar/desequipar).")]
    [SerializeField] private float intervaloAtualizarLista = 0.5f;

    [Header("Debug")]
    [SerializeField] private bool logDiagnostico = false;

    // ----- estado interno -----
    private RawImage imagem;
    private RectTransform retangulo;
    private Camera cameraEspelho;
    private UniversalAdditionalCameraData dadosCamera;
    private RenderTexture textura;
    private int camada = -1;
    private float proximoRender;
    private float proximaAtualizacaoLista;
    private float aspectoAtual = -1f;
    private Vector3 frenteSuave = Vector3.forward;
    private bool trocaDeCamadaAtiva;
    private bool avisoCamadaMostrado;
    private float anguloAlvo;       // graus pedidos pelos botões (acumulado)
    private float anguloAtual;      // graus aplicados à câmera (suavizado)
    private float ultimoUsoBotao;

    private readonly List<Renderer> renderersTemp = new List<Renderer>(64);
    private readonly List<GameObject> objetos = new List<GameObject>(64);
    private readonly List<int> camadasOriginais = new List<int>(64);

    public RenderTexture Textura => textura;
    public Camera CameraDoEspelho => cameraEspelho;

    // =========================================================
    // UNITY
    // =========================================================

    private void Awake()
    {
        imagem = GetComponent<RawImage>();
        retangulo = GetComponent<RectTransform>();
        imagem.raycastTarget = false;
        ResolverReferencias();
        ResolverCamada();
    }

    private void OnEnable()
    {
        ResolverReferencias();
        ResolverCamada();
        RenderPipelineManager.beginCameraRendering += AntesDaCamera;
        RenderPipelineManager.endCameraRendering += DepoisDaCamera;
        if (botaoGirarEsquerda != null) botaoGirarEsquerda.onClick.AddListener(GirarParaEsquerda);
        if (botaoGirarDireita != null) botaoGirarDireita.onClick.AddListener(GirarParaDireita);
        anguloAlvo = 0f;
        anguloAtual = 0f;
        proximoRender = 0f;
        proximaAtualizacaoLista = 0f;
        InicializarFrente();
        AtualizarListaObjetos();
        if (cameraEspelho != null) cameraEspelho.gameObject.SetActive(true);
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= AntesDaCamera;
        RenderPipelineManager.endCameraRendering -= DepoisDaCamera;
        if (botaoGirarEsquerda != null) botaoGirarEsquerda.onClick.RemoveListener(GirarParaEsquerda);
        if (botaoGirarDireita != null) botaoGirarDireita.onClick.RemoveListener(GirarParaDireita);
        anguloAlvo = 0f;
        anguloAtual = 0f;
        RestaurarCamadas();
        if (cameraEspelho != null)
        {
            cameraEspelho.enabled = false;
            cameraEspelho.gameObject.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        RestaurarCamadas();
        if (cameraEspelho != null)
        {
            cameraEspelho.targetTexture = null;
            Destroy(cameraEspelho.gameObject);
            cameraEspelho = null;
        }
        if (textura != null)
        {
            if (imagem != null && imagem.texture == textura) imagem.texture = null;
            textura.Release();
            Destroy(textura);
            textura = null;
        }
    }

    private void Update()
    {
        // Proteção: se alguma câmera interrompeu a renderização no frame anterior.
        RestaurarCamadas();

        if (avatarBody == null) ResolverReferencias();

        GarantirTextura();
        GarantirCamera();
        if (cameraEspelho == null || textura == null) return;

        float agora = Time.unscaledTime;

        AtualizarGiroManual(agora);

        if (agora >= proximaAtualizacaoLista)
        {
            AtualizarListaObjetos();
            proximaAtualizacaoLista = agora + Mathf.Max(0.1f, intervaloAtualizarLista);
        }

        // A câmera fica habilitada somente nos frames em que deve renderizar.
        bool renderizar = quadrosPorSegundo <= 0 || agora >= proximoRender;
        if (renderizar && quadrosPorSegundo > 0)
        {
            float passo = 1f / quadrosPorSegundo;
            // Mantém a cadência média; se o jogo engasgar, não tenta "recuperar" frames perdidos.
            proximoRender = Mathf.Max(proximoRender + passo, agora);
        }
        cameraEspelho.enabled = renderizar && objetos.Count > 0;
    }

    // =========================================================
    // GIRO MANUAL
    // =========================================================

    /// <summary>Gira a visão do avatar para a esquerda (usado pelo botão esquerdo).</summary>
    public void GirarParaEsquerda() { RegistrarGiro(-grausPorClique); }

    /// <summary>Gira a visão do avatar para a direita (usado pelo botão direito).</summary>
    public void GirarParaDireita() { RegistrarGiro(grausPorClique); }

    private void RegistrarGiro(float graus)
    {
        anguloAlvo += graus;
        ultimoUsoBotao = Time.unscaledTime;
    }

    private void AtualizarGiroManual(float agora)
    {
        // Sem atividade nos botões: volta para a posição normal (de frente).
        if (anguloAlvo != 0f && agora - ultimoUsoBotao >= tempoParaVoltar)
            anguloAlvo = 0f;

        if (Mathf.Approximately(anguloAtual, anguloAlvo)) return;

        float t = 1f - Mathf.Exp(-Mathf.Max(0.1f, suavizacaoGiroManual) * Time.unscaledDeltaTime);
        anguloAtual = Mathf.Lerp(anguloAtual, anguloAlvo, t);
        if (Mathf.Abs(anguloAtual - anguloAlvo) < 0.05f) anguloAtual = anguloAlvo;
    }

    // =========================================================
    // CONFIGURAÇÃO
    // =========================================================

    private void ResolverReferencias()
    {
        if (avatarBody == null)
            avatarBody = GetComponentInParent<AvatarBody>(true);
        if (avatarBody == null)
            avatarBody = FindFirstObjectByType<AvatarBody>();
    }

    private void ResolverCamada()
    {
        camada = string.IsNullOrEmpty(nomeCamadaEspelho) ? -1 : LayerMask.NameToLayer(nomeCamadaEspelho);
        if (camada < 0)
        {
            camada = Mathf.Clamp(indiceCamadaReserva, 8, 31);
            if (!avisoCamadaMostrado)
            {
                Debug.LogWarning($"[EspelhoAvatar] Layer \"{nomeCamadaEspelho}\" não existe no TagManager; usando a layer {camada}.", this);
                avisoCamadaMostrado = true;
            }
        }
        if (cameraEspelho != null) cameraEspelho.cullingMask = 1 << camada;
    }

    private void InicializarFrente()
    {
        Transform referencia = ObterReferenciaRotacao();
        if (referencia == null) return;
        Vector3 f = referencia.forward; f.y = 0f;
        if (f.sqrMagnitude > 0.0001f) frenteSuave = f.normalized;
    }

    private Transform ObterReferenciaRotacao()
    {
        if (avatarBody != null)
        {
            if (avatarBody.cameraCabeca != null) return avatarBody.cameraCabeca;
            if (avatarBody.cabecaAvatar != null) return avatarBody.cabecaAvatar;
        }
        Camera principal = Camera.main;
        return principal != null ? principal.transform : null;
    }

    private Transform ObterCabeca()
    {
        if (avatarBody != null)
        {
            if (avatarBody.cabecaAvatar != null) return avatarBody.cabecaAvatar;
            if (avatarBody.cameraCabeca != null) return avatarBody.cameraCabeca;
        }
        Camera principal = Camera.main;
        return principal != null ? principal.transform : null;
    }

    private float CalcularAspectoMoldura()
    {
        if (retangulo == null) return 0.5625f;
        Rect r = retangulo.rect;
        Vector3 s = retangulo.lossyScale;
        float w = r.width * Mathf.Abs(s.x);
        float h = r.height * Mathf.Abs(s.y);
        if (h <= 1e-6f || w <= 1e-6f) return aspectoAtual > 0f ? aspectoAtual : 0.5625f;
        return Mathf.Clamp(w / h, 0.2f, 5f);
    }

    private void GarantirTextura()
    {
        float aspecto = CalcularAspectoMoldura();
        bool recriar = textura == null || Mathf.Abs(aspecto - aspectoAtual) > 0.02f;
        if (!recriar) return;

        int altura = Mathf.Clamp(alturaTextura, 64, 1024);
        int largura = Mathf.Clamp(Mathf.RoundToInt(altura * aspecto), 32, 1024);

        if (textura != null)
        {
            if (cameraEspelho != null) cameraEspelho.targetTexture = null;
            textura.Release();
            Destroy(textura);
        }

        textura = new RenderTexture(largura, altura, 16, RenderTextureFormat.ARGB32)
        {
            name = "RT Espelho Avatar",
            antiAliasing = 1,
            useMipMap = false,
            autoGenerateMips = false,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        textura.Create();
        aspectoAtual = aspecto;

        if (imagem != null)
        {
            imagem.texture = textura;
            imagem.color = Color.white;
            imagem.uvRect = efeitoEspelho ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f);
        }
        if (cameraEspelho != null) cameraEspelho.targetTexture = textura;

        if (logDiagnostico)
            Debug.Log($"[EspelhoAvatar] Textura {largura}x{altura} (aspecto {aspecto:F2}).", this);
    }

    private void GarantirCamera()
    {
        if (cameraEspelho != null) return;

        var go = new GameObject("Camera Espelho Avatar");
        Transform pai = avatarBody != null ? avatarBody.transform : transform.root;
        go.transform.SetParent(pai, false);

        cameraEspelho = go.AddComponent<Camera>();
        cameraEspelho.clearFlags = CameraClearFlags.SolidColor;
        cameraEspelho.backgroundColor = corFundo;
        cameraEspelho.cullingMask = 1 << camada;
        cameraEspelho.fieldOfView = campoDeVisao;
        cameraEspelho.nearClipPlane = 0.05f;
        cameraEspelho.farClipPlane = Mathf.Max(5f, distanciaCamera * 3f);
        cameraEspelho.depth = -10f; // renderiza antes da Main Camera (-1)
        cameraEspelho.allowHDR = false;
        cameraEspelho.allowMSAA = false;
        cameraEspelho.allowDynamicResolution = false;
        cameraEspelho.useOcclusionCulling = false;
        cameraEspelho.stereoTargetEye = StereoTargetEyeMask.None;
        cameraEspelho.targetTexture = textura;
        cameraEspelho.enabled = false;

        dadosCamera = cameraEspelho.GetUniversalAdditionalCameraData();
        if (dadosCamera != null)
        {
            dadosCamera.renderType = CameraRenderType.Base;
            dadosCamera.renderShadows = false;
            dadosCamera.renderPostProcessing = false;
            dadosCamera.antialiasing = AntialiasingMode.None;
            dadosCamera.requiresColorOption = CameraOverrideOption.Off;
            dadosCamera.requiresDepthOption = CameraOverrideOption.Off;
            dadosCamera.allowXRRendering = false;
            dadosCamera.volumeLayerMask = 0;
            dadosCamera.dithering = false;
            dadosCamera.stopNaN = false;
        }

        go.SetActive(isActiveAndEnabled);
    }

    // =========================================================
    // LISTA DE OBJETOS DO AVATAR
    // =========================================================

    /// <summary>Relê os Renderers do avatar. Pode ser chamado por outros sistemas logo após equipar/desequipar.</summary>
    public void AtualizarListaObjetos()
    {
        if (trocaDeCamadaAtiva) return; // nunca durante a renderização

        objetos.Clear();
        camadasOriginais.Clear();

        if (raizesAvatar != null && raizesAvatar.Length > 0)
        {
            for (int i = 0; i < raizesAvatar.Length; i++) ColetarRenderers(raizesAvatar[i]);
        }
        else if (avatarBody != null)
        {
            ColetarRenderers(avatarBody.cabecaAvatar);
            ColetarRenderers(avatarBody.corpoAvatar);
            ColetarRenderers(avatarBody.maoEsquerdaAvatar);
            ColetarRenderers(avatarBody.maoDireitaAvatar);
        }

        if (raizesExtras != null)
            for (int i = 0; i < raizesExtras.Length; i++) ColetarRenderers(raizesExtras[i]);
    }

    private void ColetarRenderers(Transform raiz)
    {
        if (raiz == null) return;
        renderersTemp.Clear();
        raiz.GetComponentsInChildren(false, renderersTemp);
        for (int i = 0; i < renderersTemp.Count; i++)
        {
            Renderer r = renderersTemp[i];
            if (r == null) continue;
            GameObject go = r.gameObject;
            if (go.layer == 5) continue; // UI (popups de item) não entra no espelho
            if (!objetos.Contains(go))
            {
                objetos.Add(go);
                camadasOriginais.Add(go.layer);
            }
        }
    }

    // =========================================================
    // CALLBACKS DE RENDERIZAÇÃO (SRP)
    // =========================================================

    private void AntesDaCamera(ScriptableRenderContext contexto, Camera cam)
    {
        if (cam != cameraEspelho || cameraEspelho == null) return;

        PosicionarCamera();

        // Move o avatar para a layer do espelho só para esta câmera.
        trocaDeCamadaAtiva = true;
        for (int i = 0; i < objetos.Count; i++)
        {
            GameObject go = objetos[i];
            if (go == null) continue;
            camadasOriginais[i] = go.layer;
            go.layer = camada;
        }
    }

    private void DepoisDaCamera(ScriptableRenderContext contexto, Camera cam)
    {
        if (cam != cameraEspelho) return;
        RestaurarCamadas();
    }

    private void RestaurarCamadas()
    {
        if (!trocaDeCamadaAtiva) return;
        for (int i = 0; i < objetos.Count; i++)
        {
            GameObject go = objetos[i];
            if (go != null && go.layer == camada) go.layer = camadasOriginais[i];
        }
        trocaDeCamadaAtiva = false;
    }

    private void PosicionarCamera()
    {
        Transform cabeca = ObterCabeca();
        if (cabeca == null) return;

        Transform referencia = ObterReferenciaRotacao();
        Vector3 frente = referencia != null ? referencia.forward : frenteSuave;
        frente.y = 0f;
        if (frente.sqrMagnitude < 0.0001f) frente = frenteSuave;
        frente.Normalize();

        if (suavizacaoGiro > 0f)
        {
            float t = 1f - Mathf.Exp(-suavizacaoGiro * Time.deltaTime);
            frenteSuave = Vector3.Slerp(frenteSuave, frente, t);
            if (frenteSuave.sqrMagnitude < 0.0001f) frenteSuave = frente;
            frenteSuave.Normalize();
        }
        else
        {
            frenteSuave = frente;
        }

        // Giro manual: a câmera orbita ao redor do avatar.
        Vector3 frenteOrbita = frenteSuave;
        if (anguloAtual != 0f)
        {
            float sinal = inverterSentidoBotoes ? 1f : -1f;
            frenteOrbita = Quaternion.AngleAxis(sinal * anguloAtual, Vector3.up) * frenteSuave;
        }

        Vector3 posCabeca = cabeca.position;
        Vector3 alvo = posCabeca + Vector3.up * alturaAlvoRelativaCabeca;
        Vector3 pos = posCabeca + frenteOrbita * distanciaCamera + Vector3.up * alturaCameraRelativaCabeca;

        Vector3 direcao = alvo - pos;
        if (direcao.sqrMagnitude < 0.0001f) direcao = -frenteOrbita;

        cameraEspelho.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(direcao, Vector3.up));
        cameraEspelho.fieldOfView = campoDeVisao;
        cameraEspelho.backgroundColor = corFundo;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (imagem == null) imagem = GetComponent<RawImage>();
        if (imagem != null && Application.isPlaying)
            imagem.uvRect = efeitoEspelho ? new Rect(1f, 0f, -1f, 1f) : new Rect(0f, 0f, 1f, 1f);
        if (cameraEspelho != null)
        {
            cameraEspelho.fieldOfView = campoDeVisao;
            cameraEspelho.backgroundColor = corFundo;
        }
    }
#endif
}
