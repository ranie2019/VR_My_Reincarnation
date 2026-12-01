using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

public enum LadoMaoEquipamento
{
    Direita = 0,
    Esquerda = 1
}

// Enums proprios: nao mudam os valores numericos da raridade usada por outros sistemas.
public enum ClasseManopla { Comum, Incomum, Raro, Epico, Unico, Lendario, Mitico, Divino }
public enum AfinidadeDivinaManopla { Nenhuma, Luz, Trevas }
public enum TipoAtributoManopla
{
    Forca, Constituicao, Agilidade, Velocidade, Inteligencia, Espirito,
    Destreza, Vigor, Percepcao, Resistencia, Carisma, Sorte,
    [InspectorName("MP (Mana)")] Mana = 12, Critico = 13, Defesa = 14,
    [InspectorName("HP (Vida)")] HP = 15
}

/*
 * EquiparManoplas — script unico da luva (antigo EquiparManoplas + AtributosManoplas).
 * Organizado em blocos:
 *   1. Campos do Inspector (por bloco): Equipamento, Mao do Avatar, Popup, Prefab/Eixo,
 *      Atributos e Classes, Durabilidade, Popup de Atributos, Escala.
 *   2. Metodos (#region): Ciclo de vida, Equipar/Desequipar, Esconder Mao do Avatar,
 *      Atributos (sorteio e bonus), Durabilidade, Popup, Save, Layout de popups.
 */
[DisallowMultipleComponent]
public class EquiparManoplas : MonoBehaviour
{
    // =====================================================================
    // TIPOS ANINHADOS (antes em AtributosManoplas; usados por armas e equipamentos)
    // =====================================================================

    [Serializable]
    public class FaixaAtributo
    {
        public TipoAtributoManopla atributo;
        [Min(0)] public int minimo = 1;
        [Min(0)] public int maximo = 5;
    }

    [Serializable]
    public class ConfiguracaoClasse
    {
        public ClasseManopla classe;
        [Range(0f, 100f)] public float chance;
        [Header("Quantos tipos de atributos o item recebe (nao o valor dos pontos)")]
        [InspectorName("Quantidade de atributos - minima")]
        [Tooltip("Quantos atributos diferentes o item recebe. Ex.: 1 a 2 sorteia um ou dois tipos da lista abaixo.")]
        [Min(0)] public int quantidadeMinima;
        [InspectorName("Quantidade de atributos - maxima")]
        [Tooltip("Nao e o valor de Forca: e a quantidade de tipos sorteados. Nao pode superar o tamanho da lista Atributos.")]
        [Min(0)] public int quantidadeMaxima = 1;
        public List<FaixaAtributo> atributos = new List<FaixaAtributo>();
    }

    [Serializable]
    public class ValorAtributo
    {
        public TipoAtributoManopla atributo;
        public int valor;
    }

    [Serializable]
    public class TextoAtributo
    {
        public TMP_Text textoNome;
        [UnityEngine.Serialization.FormerlySerializedAs("texto")]
        public TMP_Text textoValor;
        [Header("Comparacao com a manopla equipada na mesma mao")]
        public GameObject setaUp;
        public GameObject setaDown;
        [Tooltip("Mostra somente o tamanho da diferenca, sem sinal. Ex.: 2 para +2 ou -2.")]
        public TMP_Text textoDiferenca;
        public GameObject sinalPositivo;
        public GameObject sinalNegativo;
    }

    [Serializable]
    public class EstadoGerado
    {
        public int versao = 1;
        public string nome;
        public string descricao;
        public ClasseManopla classe;
        public AfinidadeDivinaManopla afinidade;
        // Campo legado mantido somente para preservar o JSON dos saves existentes.
        public Color cor;
        public List<ValorAtributo> atributos = new List<ValorAtributo>();
    }

    // =====================================================================
    // CAMPOS DO INSPECTOR
    // =====================================================================

    // ---------- BLOCO: EQUIPAMENTO ----------
    [Header("Equipamento")]
    [SerializeField] private LadoMaoEquipamento ladoMao = LadoMaoEquipamento.Direita;

    // ---------- BLOCO: MAO DO AVATAR (esconder ao equipar) ----------
    [Header("Mao do Avatar - Transform onde a luva encaixa")]
    [SerializeField] private Transform transformMaoAvatar;

    [Header("Mao do Avatar - Esconder ao equipar")]
    [Tooltip("Marque para esconder a mao do avatar enquanto esta manopla estiver equipada.")]
    [SerializeField] private bool esconderMaoAoEquipar = false;

    [Tooltip("Arraste aqui os objetos do avatar a esconder (ex.: Mao Direita). Todos os Renderers dentro deles sao escondidos. " +
        "Se ficar vazio, esconde automaticamente os Renderers da mao onde a luva encaixa (funciona em itens criados em runtime).")]
    [UnityEngine.Serialization.FormerlySerializedAs("renderersMaoParaEsconder")]
    [SerializeField] private GameObject[] objetosMaoParaEsconder;

    // ---------- BLOCO: PREFAB COMPLETO E EIXO ----------
    [Header("Prefab Completo")]
    [Tooltip(
        "Referência opcional ao prefab completo da manopla. " +
        "O objeto raiz deste componente será movido por inteiro."
    )]
    [SerializeField] private GameObject luvaVisual;

    [Header("Eixo de Equipamento")]
    [Tooltip(
        "Objeto vazio filho que representa o ponto e a orientação da mão. " +
        "Deixe vazio para manter o comportamento antigo. Se não for atribuído, " +
        "o script procura automaticamente por EixoEquipamento ou PoseEquipamento."
    )]
    [SerializeField] private Transform eixoEquipamento;

    // ---------- BLOCO: POPUP (posicao e tempo) ----------
    [Header("Popup")]
    [SerializeField] private GameObject popupInfo;
    private Vector3? escalaVisualPopup;
    private Vector3 escalaLocalPopup;
    [SerializeField] private float tempoParaFecharPopup = 10f;

    [Tooltip("Camera usada como referência para posicionar o popup.")]
    [SerializeField] private Camera cameraJogador;

    [Tooltip(
        "Posição local do popup em relação à câmera. " +
        "X = esquerda/direita, Y = baixo/cima, Z = distância à frente."
    )]
    [SerializeField] private Vector3 posicaoPopupNaCamera = new Vector3(0f, 0f, 1.5f);

    [Tooltip("Rotação local manual do popup em relação à câmera.")]
    [SerializeField] private Vector3 rotacaoPopupNaCamera = Vector3.zero;

    [Tooltip("Enquanto estiver aberto, mantém o popup na posição relativa à câmera.")]
    [SerializeField] private bool manterPopupNaFrenteDaCamera = true;

    [Tooltip("Distância lateral entre popups abertos ao mesmo tempo.")]
    [SerializeField, Min(0f)] private float espacamentoHorizontalPopups = 0.45f;

    // ---------- BLOCO: RESTRICAO DE USO (padrao do peitoral) ----------
    [Header("Restricao de uso")]
    [SerializeField] private TipoAtributoManopla atributoRestricao = TipoAtributoManopla.Resistencia;
    [SerializeField, Min(0)] private int valorMinimoParaUsar;
    [SerializeField] private GameObject grupoRestricao;
    [SerializeField] private TMP_Text textoAtributoRestricao;
    [SerializeField] private TMP_Text textoValorRestricao;
    [SerializeField] private TMP_Text textoMensagemRestricao;

    // ---------- BLOCO: ATRIBUTOS E CLASSES (sorteio) ----------
    [Header("Identidade")]
    [SerializeField] private GameObject prefabObjeto;
    [Tooltip("Nome mostrado no popup. Vazio usa o nome atual do prefab. Nao altera IDs nem atributos salvos.")]
    [SerializeField] private string nomeExibicao;
    [TextArea(3, 8)] [SerializeField] private string descricao;

    [Header("Classes: chance independente; zero desativa")]
    [SerializeField] private List<ConfiguracaoClasse> classes = CriarClassesPadrao();

    // ---------- BLOCO: DURABILIDADE ----------
    [Header("Durabilidade / vida da manopla")]
    [SerializeField, Min(0.01f)] private float vidaMaxima = 100f;
    [SerializeField, Min(0f)] private float vidaAtual = 100f;
    [Tooltip("Desgaste por minuto de jogo, somente enquanto equipada. Nao desgasta guardada ou solta.")]
    [SerializeField, Min(0f)] private float desgasteNaturalPorMinuto = 0.5f;
    [SerializeField] private TMP_Text textoDurabilidadeAtual;
    [SerializeField] private TMP_Text textoDurabilidadeTotal;

    // ---------- BLOCO: POPUP DE ATRIBUTOS (textos) ----------
    [Header("Popup de atributos (nao controla abertura ou posicionamento)")]
    [SerializeField] private TMP_Text textoNome;
    [SerializeField] private TMP_Text textoClasse;
    [SerializeField] private TMP_Text textoDescricao;
    [Header("Cinco linhas do popup: Elemento 0 e a primeira linha (topo)")]
    [Tooltip("Associe o texto do nome e o texto do numero em cada linha. O tipo vem do sorteio, nao desta lista.")]
    [SerializeField] private List<TextoAtributo> textosValores = CriarLinhasPopup();

    [SerializeField, HideInInspector] private EstadoGerado resultado;

    // ---------- BLOCO: ESCALA ----------

    [Header("Escala")]
    [Tooltip(
        "Mantido por compatibilidade com prefabs antigos. " +
        "A escala original do prefab é preservada."
    )]
    public Vector3 escalaEquipado = Vector3.one;

    // =====================================================================
    // ESTADO INTERNO
    // =====================================================================

    private XRBaseInteractable interactable;
    private Coroutine corotinaFecharPopup;

    private bool jaEquipado;
    private System.Action restaurarEstadoEquipamento;
    private System.Action restaurarVisibilidadeMao;

    private Transform paiOriginal;
    private Vector3 escalaOriginalLocal;
    private Vector3 posicaoOriginalLocal;
    private Quaternion rotacaoOriginalLocal;

    private Vector3 escalaOriginalMundo;
    private bool escalaOriginalMundoCapturada;
    private readonly System.Collections.Generic.Dictionary<Renderer, bool> visibilidadeOriginalMao =
        new System.Collections.Generic.Dictionary<Renderer, bool>();

    private bool destruindoPorDurabilidade;
    private double vidaPrecisa;
    private float ultimaVidaPublicada = float.NaN;

    public bool JaEquipado => jaEquipado;
    public bool EsconderMaoAoEquipar => esconderMaoAoEquipar;
    public LadoMaoEquipamento LadoMao => ladoMao;
    public Transform TransformMaoConfigurada => transformMaoAvatar;
    public SkinnedMeshRenderer RendererMao => rendererMaoAvatar;
    public float VidaAtual => vidaAtual;
    public float VidaMaxima => vidaMaxima;
    public float VidaFaltando => Mathf.Max(0f, vidaMaxima - vidaAtual);
    public bool EstaQuebrado => vidaAtual <= 0f || destruindoPorDurabilidade;
    public bool Gerado => resultado != null && !EhResultadoVazioLegado(resultado);
    public ClasseManopla Classe => Gerado ? resultado.classe : ClasseManopla.Comum;
    public AfinidadeDivinaManopla Afinidade => Gerado ? resultado.afinidade : AfinidadeDivinaManopla.Nenhuma;


    #region Ciclo de vida (Unity)
    private void Awake()
    {
        interactable = GetComponent<XRBaseInteractable>();
        BuscarPopup();
        if (popupInfo != null)
        {
            escalaVisualPopup = popupInfo.transform.lossyScale;
            escalaLocalPopup = popupInfo.transform.localScale;
        }

        if (cameraJogador == null)
            cameraJogador = Camera.main;

        if (interactable == null)
        {
            Debug.LogWarning(
                "[EquiparManoplas] Nenhum XRBaseInteractable encontrado em: " +
                gameObject.name,
                this
            );
        }

        if (popupInfo != null)
            popupInfo.SetActive(false);

        if (eixoEquipamento == null)
            eixoEquipamento = EncontrarEixoEquipamento();

        SalvarTransformOriginal();
        escalaOriginalMundo = transform.lossyScale;
        escalaOriginalMundoCapturada = true;

        GarantirGeracao();
    }

    private void Start()
    {
        /*
         * Captura a escala real depois dos Awake dos outros componentes.
         * Não altera o tamanho visual original da manopla.
         */

        if (!EstaArmazenadoNoInventario() && !jaEquipado)
            AplicarEscalaMundoComoLocal(escalaOriginalMundo);

        GarantirGeracao();

        if (popupInfo != null)
            popupInfo.SetActive(false);
    }

    private void Update()
    {
        // Desgaste natural somente enquanto equipada.
        if (destruindoPorDurabilidade) return;
        var estado = GetComponent<EstadoItemInventario>();
        if (estado != null && estado.estaNoInventario) return;
        if (vidaAtual <= 0f) { AplicarDesgaste(0d); return; }
        if (!JaEquipado) return;
        AplicarDesgaste((double)desgasteNaturalPorMinuto * Time.deltaTime / 60d);
    }

    private void LateUpdate()
    {
        if (jaEquipado)
            EsconderMaoSeConfigurado();

        /*
         * Mantém a escala original enquanto a manopla não estiver equipada.
         */
        if (!jaEquipado && !EstaArmazenadoNoInventario() &&
            escalaOriginalMundoCapturada &&
            isActiveAndEnabled &&
            gameObject.activeInHierarchy)
        {
            AplicarEscalaMundoComoLocal(escalaOriginalMundo);
        }

        // A manopla continua ativa enquanto o popup esta aberto, mesmo se o laser sair.
        // Reconsulta a mesma mao para refletir trocas e retiradas sem gravar bonus.
        if (popupInfo != null && popupInfo.activeInHierarchy)
        {
            if (Gerado)
            {
                AtualizarIdentidadePopup();
                AtualizarLinhasAtributos(resultado.atributos);
            }
            AtualizarRestricaoPopup();
            if (manterPopupNaFrenteDaCamera)
                PosicionarPopupNaCamera();
        }
    }

    private void OnEnable()
    {
        if (!Gerado) StartCoroutine(GerarAposRestauracao());

        if (interactable == null)
            interactable = GetComponent<XRBaseInteractable>();

        if (interactable == null)
            return;

        interactable.hoverEntered.AddListener(OnHoverEntered);
        interactable.hoverExited.AddListener(OnHoverExited);
    }

    private void OnDisable()
    {
        if (interactable != null)
        {
            interactable.hoverEntered.RemoveListener(OnHoverEntered);
            interactable.hoverExited.RemoveListener(OnHoverExited);
        }

        if (jaEquipado && !gameObject.activeInHierarchy)
            RestaurarPartesMao();

        CancelarFechamentoPendente();
        RemoverPopupVisivel();

        if (popupInfo != null)
            popupInfo.SetActive(false);
    }

    private void OnDestroy()
    {
        RestaurarPartesMao();
        RemoverPopupVisivel();
    }

    private void Reset()
    {
#if UNITY_EDITOR
        prefabObjeto = UnityEditor.PrefabUtility.GetCorrespondingObjectFromSource(gameObject);
#endif
        classes = CriarClassesPadrao();
        BuscarPopup();
    }


    private void OnValidate()
    {
        if (eixoEquipamento == null)
            eixoEquipamento = EncontrarEixoEquipamento();
        NormalizarLinhasPopup();
        if (float.IsNaN(vidaMaxima) || float.IsInfinity(vidaMaxima)) vidaMaxima = 100f;
        vidaMaxima = Mathf.Max(0.01f, vidaMaxima);
        if (float.IsNaN(vidaAtual) || float.IsInfinity(vidaAtual)) vidaAtual = vidaMaxima;
        vidaAtual = Mathf.Clamp(vidaAtual, 0f, vidaMaxima);
        if (float.IsNaN(desgasteNaturalPorMinuto) || float.IsInfinity(desgasteNaturalPorMinuto)) desgasteNaturalPorMinuto = 0.5f;
        desgasteNaturalPorMinuto = Mathf.Max(0f, desgasteNaturalPorMinuto);
    }

    private void NormalizarLinhasPopup()
    {
        if (textosValores == null) textosValores = CriarLinhasPopup();
        while (textosValores.Count < LimiteLinhasPopup) textosValores.Add(new TextoAtributo());
        if (textosValores.Count > LimiteLinhasPopup)
            textosValores.RemoveRange(LimiteLinhasPopup, textosValores.Count - LimiteLinhasPopup);
        for (int i = 0; i < textosValores.Count; i++)
            if (textosValores[i] == null) textosValores[i] = new TextoAtributo();
    }

    #endregion

    #region Equipar e desequipar (fluxo principal)
    private bool EstaArmazenadoNoInventario()
    {
        var persistente = GetComponent<ItemPersistente>();
        return EstadoItemInventario.EstaNoInventario(this) ||
            (persistente != null && persistente.EstaNoInventario()) || GetComponentInParent<SlotInventario>(true) != null;
    }

    private void SalvarTransformOriginal()
    {
        paiOriginal = transform.parent;
        escalaOriginalLocal = transform.localScale;
        posicaoOriginalLocal = transform.localPosition;
        rotacaoOriginalLocal = transform.localRotation;
    }

    public void Equipar()
    {
        if (jaEquipado)
            return;

        GerenciadorEquipamentosPlayer gerenciador =
            GerenciadorEquipamentosPlayer.Instancia ?? FindFirstObjectByType<GerenciadorEquipamentosPlayer>();

        if (gerenciador == null)
        {
            Debug.LogWarning("[EquiparManoplas] GerenciadorEquipamentosPlayer não encontrado.", this);
            return;
        }

        gerenciador.TentarEquipar(this);
    }

    public bool PodeEquiparNaMao(Transform mao)
    {
        if (mao == null)
        {
            Debug.LogWarning("[EquiparManoplas] A mão de destino não foi configurada.", this);
            return false;
        }

        return true;
    }

    internal bool EquiparNaMao(Transform mao, SkinnedMeshRenderer rendererMao = null)
    {
        if (jaEquipado || !PodeEquiparNaMao(mao))
            return jaEquipado;

        transformMaoAvatar = mao;
        if (rendererMao != null)
            rendererMaoAvatar = rendererMao;
        GarantirGeracao();
        CapturarEstadosAntesDeEquipar();
        jaEquipado = true;

        EncaixarPrefabCompletoNaMao();

        DesativarInteracaoDoItem();
        DesativarFisicaDoItem();
        EsconderMaoSeConfigurado();

        AplicarAtributos();
        FinalizarEquipamento();
        return true;
    }

    private bool ValidarReferencias()
    {
        if (transformMaoAvatar == null)
        {
            Debug.LogWarning(
                "[EquiparManoplas] O campo 'Transform Mao Avatar' não foi atribuído em: " +
                gameObject.name,
                this
            );

            return false;
        }

        if (eixoEquipamento == null)
            eixoEquipamento = EncontrarEixoEquipamento();

        return true;
    }

    private void EncaixarPrefabCompletoNaMao()
    {
        if (transformMaoAvatar == null)
            return;

        gameObject.SetActive(true);

        /*
         * Mantém a escala de mundo durante a troca de pai.
         */
        transform.SetParent(transformMaoAvatar, true);

        /*
         * Não utiliza escalaEquipado nem Vector3.one.
         * A escala original do prefab é preservada.
         */
        if (escalaOriginalMundoCapturada)
        {
            AplicarEscalaMundoComoLocal(escalaOriginalMundo);
        }
        else
        {
            transform.localScale = escalaOriginalLocal;
        }

        AtivarHierarquiaCompleta(transform);

        if (eixoEquipamento != null)
        {
            AlinharEixoEquipamentoComAMao();
        }
        else
        {
            /*
             * Fallback para os prefabs antigos que ainda não possuem eixo.
             */
            transform.localPosition = Vector3.zero;
            transform.localRotation = Quaternion.identity;
        }
    }

    private Transform EncontrarEixoEquipamento()
    {
        Transform[] filhos = GetComponentsInChildren<Transform>(true);

        for (int i = 0; i < filhos.Length; i++)
        {
            Transform filho = filhos[i];
            if (filho == null || filho == transform)
                continue;

            string nome = filho.name.Trim();
            if (nome == "EixoEquipamento" || nome == "PoseEquipamento" ||
                nome == "PosicaoEquipe" || nome == "PosicaoEquipamento" || nome == "PontoEquipamento")
                return filho;
        }

        return null;
    }

    private void AlinharEixoEquipamentoComAMao()
    {
        if (transformMaoAvatar == null || eixoEquipamento == null)
            return;

        /*
         * Descobre a rotação do eixo em relação à raiz antes de girar a raiz.
         * Isso funciona mesmo se o eixo estiver dentro de outro objeto filho.
         */
        Quaternion rotacaoEixoRelativa =
            Quaternion.Inverse(transform.rotation) * eixoEquipamento.rotation;

        /*
         * Faz o eixo ter exatamente a rotação da mão.
         */
        transform.rotation =
            transformMaoAvatar.rotation * Quaternion.Inverse(rotacaoEixoRelativa);

        /*
         * Depois da rotação, corrige a posição para que o eixo coincida
         * exatamente com o ponto da mão.
         */
        Vector3 deslocamento = transformMaoAvatar.position - eixoEquipamento.position;
        transform.position += deslocamento;
    }

    private void AtivarHierarquiaCompleta(Transform raiz)
    {
        if (raiz == null)
            return;

        raiz.gameObject.SetActive(true);

        for (int i = 0; i < raiz.childCount; i++)
        {
            AtivarHierarquiaCompleta(raiz.GetChild(i));
        }
    }

    private void DesativarInteracaoDoItem()
    {
        XRBaseInteractable[] interactables =
            GetComponentsInChildren<XRBaseInteractable>(true);

        for (int i = 0; i < interactables.Length; i++)
        {
            if (interactables[i] != null)
                interactables[i].enabled = false;
        }

        if (popupInfo != null)
        {
            popupInfo.SetActive(false);
            RemoverPopupVisivel();
        }
    }

    private void DesativarFisicaDoItem()
    {
        Rigidbody[] rigidbodies =
            GetComponentsInChildren<Rigidbody>(true);

        for (int i = 0; i < rigidbodies.Length; i++)
        {
            Rigidbody rb = rigidbodies[i];

            if (rb == null)
                continue;

            if (!rb.isKinematic)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.detectCollisions = false;
        }

        Collider[] colliders =
            GetComponentsInChildren<Collider>(true);

        for (int i = 0; i < colliders.Length; i++)
        {
            if (colliders[i] != null)
                colliders[i].enabled = false;
        }
    }

    private void AplicarAtributos()
    {
        // Reservado para futuros bônus e efeitos da manopla.
    }

    private void FinalizarEquipamento()
    {
        if (popupInfo != null)
            popupInfo.SetActive(false);

        gameObject.SetActive(true);
    }

    internal System.Action CapturarEstadoEquipadoParaCarga()
    {
        bool equipado = jaEquipado;
        var restauracao = restaurarEstadoEquipamento;
        var visibilidade = restaurarVisibilidadeMao;
        var visibilidadeMao = new Dictionary<Renderer, bool>(visibilidadeOriginalMao);
        return () =>
        {
            jaEquipado = equipado;
            restaurarEstadoEquipamento = restauracao;
            restaurarVisibilidadeMao = visibilidade;
            visibilidadeOriginalMao.Clear();
            foreach (var parte in visibilidadeMao) visibilidadeOriginalMao.Add(parte.Key, parte.Value);
            if (equipado)
            {
                partesMaoCacheProntas = false;
                EsconderMaoSeConfigurado();
            }
        };
    }

    public void Desequipar()
    {
        if (!jaEquipado)
            return;

        restaurarEstadoEquipamento?.Invoke();
        restaurarEstadoEquipamento = null;

        transform.SetParent(paiOriginal, false);
        transform.localPosition = posicaoOriginalLocal;
        transform.localRotation = rotacaoOriginalLocal;

        if (escalaOriginalMundoCapturada)
            AplicarEscalaMundoComoLocal(escalaOriginalMundo);
        else
            transform.localScale = escalaOriginalLocal;

        jaEquipado = false;
    }

    private void CapturarEstadosAntesDeEquipar()
    {
        var estados = new List<System.Action>();
        foreach (var componente in GetComponentsInChildren<XRBaseInteractable>(true))
        {
            var alvo = componente; bool ativo = alvo.enabled;
            estados.Add(() => { if (alvo != null) alvo.enabled = ativo; });
        }
        foreach (var componente in GetComponentsInChildren<Collider>(true))
        {
            var alvo = componente; bool ativo = alvo.enabled;
            estados.Add(() => { if (alvo != null) alvo.enabled = ativo; });
        }
        foreach (var componente in GetComponentsInChildren<Rigidbody>(true))
        {
            var alvo = componente; bool cinematico = alvo.isKinematic, colisoes = alvo.detectCollisions, gravidade = alvo.useGravity;
            estados.Add(() => { if (alvo != null) { alvo.isKinematic = cinematico; alvo.detectCollisions = colisoes; alvo.useGravity = gravidade; } });
        }
        var mao = rendererMaoAvatar;
        if (mao != null)
        {
            bool visivel = mao.enabled;
            restaurarVisibilidadeMao = () => { if (mao != null) mao.enabled = visivel; };
            estados.Add(restaurarVisibilidadeMao);
        }
        estados.Add(RestaurarPartesMao);
        restaurarEstadoEquipamento = () => { foreach (var restaurar in estados) restaurar(); };
    }

    internal void PrepararQuebraPorDurabilidade()
    {
        if (!jaEquipado) return;
        jaEquipado = false;
        restaurarVisibilidadeMao?.Invoke();
        RestaurarPartesMao();
        restaurarVisibilidadeMao = null;
        restaurarEstadoEquipamento = null;
        var gerenciador = GetComponentInParent<GerenciadorEquipamentosPlayer>();
        if (gerenciador == null) gerenciador = GerenciadorEquipamentosPlayer.Instancia;
        gerenciador?.NotificarManoplaDestruida(this);
        LayoutPopupsEquipamentos.Remover(popupInfo);
    }

    private void AplicarEscalaMundoComoLocal(Vector3 escalaMundo)
    {
        EscalaVisualEquipamento.AplicarNoMundo(transform, escalaMundo);
    }

    #endregion

    #region Esconder mao do avatar
    // Preenchido em runtime pelo GerenciadorEquipamentosPlayer ao equipar (nao aparece no Inspector).
    private SkinnedMeshRenderer rendererMaoAvatar;

    private readonly List<Renderer> partesMaoCache = new List<Renderer>(8);
    private bool partesMaoCacheProntas;

    private void EsconderMaoSeConfigurado()
    {
        if (!jaEquipado || !esconderMaoAoEquipar)
            return;

        if (!partesMaoCacheProntas)
            ColetarPartesMao();

        for (int i = 0; i < partesMaoCache.Count; i++)
            OcultarParteMao(partesMaoCache[i]);
    }

    private void ColetarPartesMao()
    {
        partesMaoCache.Clear();

        if (rendererMaoAvatar != null)
            partesMaoCache.Add(rendererMaoAvatar);

        bool manual = false;
        if (objetosMaoParaEsconder != null)
        {
            for (int i = 0; i < objetosMaoParaEsconder.Length; i++)
            {
                GameObject alvo = objetosMaoParaEsconder[i];
                if (alvo == null) continue;
                manual = true;
                partesMaoCache.AddRange(alvo.GetComponentsInChildren<Renderer>(true));
            }
        }

        // Sem objetos manuais: usa a mao onde a luva encaixa.
        if (!manual && transformMaoAvatar != null)
            partesMaoCache.AddRange(transformMaoAvatar.GetComponentsInChildren<Renderer>(true));

        partesMaoCacheProntas = true;
    }

    private void OcultarParteMao(Renderer parte)
    {
        // Nunca oculta a propria manopla.
        if (parte == null || parte.transform == transform || parte.transform.IsChildOf(transform))
            return;

        if (!visibilidadeOriginalMao.ContainsKey(parte))
            visibilidadeOriginalMao.Add(parte, parte.enabled);

        parte.enabled = false;
    }

    private void RestaurarPartesMao()
    {
        foreach (var parte in visibilidadeOriginalMao)
            if (parte.Key != null) parte.Key.enabled = parte.Value;

        visibilidadeOriginalMao.Clear();
        partesMaoCache.Clear();
        partesMaoCacheProntas = false;
    }

    #endregion

    #region Popup de informacoes (hover, posicao, fechamento)
    private void OnHoverEntered(HoverEnterEventArgs args)
    {
        if (!isActiveAndEnabled || !gameObject.activeInHierarchy || jaEquipado)
            return;

        bool gerou = GarantirGeracao();
        CancelarFechamentoPendente();

        if (popupInfo == null || !gerou)
            return;

        AtualizarRestricaoPopup();
        popupInfo.SetActive(true);
        RegistrarPopupVisivel();
        PosicionarPopupNaCamera();
    }

    private void PosicionarPopupNaCamera()
    {
        if (popupInfo == null)
            return;
        if (cameraJogador == null)
            cameraJogador = Camera.main;
        if (cameraJogador == null)
            return;

        LayoutPopupsEquipamentos.Atualizar(popupInfo, cameraJogador,
            posicaoPopupNaCamera, rotacaoPopupNaCamera, espacamentoHorizontalPopups, escalaVisualPopup);
    }

    private void OnHoverExited(HoverExitEventArgs args)
    {
        CancelarFechamentoPendente();

        /*
         * Ao guardar a manopla no inventário, o GameObject pode ser
         * desativado antes de o XRI terminar de disparar o hoverExited.
         * Nesse caso, não se pode iniciar uma coroutine.
         */
        if (!isActiveAndEnabled || !gameObject.activeInHierarchy || popupInfo == null)
            return;

        corotinaFecharPopup = StartCoroutine(FecharPopupAposEspera());
    }

    private IEnumerator FecharPopupAposEspera()
    {
        yield return new WaitForSeconds(tempoParaFecharPopup);

        /*
         * O item pode ter sido guardado no inventário durante a espera.
         */
        if (!isActiveAndEnabled || !gameObject.activeInHierarchy)
        {
            corotinaFecharPopup = null;
            yield break;
        }

        if (popupInfo != null)
        {
            popupInfo.SetActive(false);
            RemoverPopupVisivel();
        }

        corotinaFecharPopup = null;
    }

    private void CancelarFechamentoPendente()
    {
        if (corotinaFecharPopup == null)
            return;

        StopCoroutine(corotinaFecharPopup);
        corotinaFecharPopup = null;
    }

    private void RegistrarPopupVisivel()
    {
        PosicionarPopupNaCamera();
    }

    private void RemoverPopupVisivel()
    {
        LayoutPopupsEquipamentos.Remover(popupInfo);
        if (popupInfo != null && escalaVisualPopup.HasValue)
            popupInfo.transform.localScale = escalaLocalPopup;
    }

    #endregion

    #region Atributos e classes (sorteio, bonus, comparacao)

    private const int LimiteLinhasPopup = 5;

    private static List<TextoAtributo> CriarLinhasPopup()
    {
        var linhas = new List<TextoAtributo>();
        for (int i = 0; i < LimiteLinhasPopup; i++) linhas.Add(new TextoAtributo());
        return linhas;
    }

    private IEnumerator GerarAposRestauracao()
    {
        yield return null;
        if (isActiveAndEnabled) GarantirGeracao();
    }

    public void PrepararMigracaoSaveLegado()
    {
        resultado = null;
        // A verificacao sincronica do save legado precisa continuar enxergando os extras antigos.
        if (isActiveAndEnabled) StartCoroutine(GerarAposRestauracao());
    }

    private void BuscarPopup()
    {
        if (popupInfo != null) return;
        Transform filho = transform.Find("PopUp");
        if (filho != null) popupInfo = filho.gameObject;
    }

    // Idempotente: abrir menu, reequipar ou reativar o objeto nunca refaz o sorteio.
    public bool GarantirGeracao()
    {
        if (Gerado) { AtualizarPopup(); return true; }
        var ativas = new List<ConfiguracaoClasse>();
        var vistas = new HashSet<ClasseManopla>();
        if (classes == null) classes = CriarClassesPadrao();
        foreach (var configuracao in classes)
        {
            if (configuracao == null || configuracao.chance <= 0f) continue;
            if (!Enum.IsDefined(typeof(ClasseManopla), configuracao.classe) ||
                !vistas.Add(configuracao.classe) || float.IsNaN(configuracao.chance) ||
                float.IsInfinity(configuracao.chance) || !FaixasValidas(configuracao))
            {
                Debug.LogError("[EquiparManoplas] Classe repetida ou faixa de atributos invalida.", this);
                return false;
            }
            ativas.Add(configuracao);
        }
        if (ativas.Count == 0)
        {
            Debug.LogError("[EquiparManoplas] Ative pelo menos uma classe com chance maior que zero.", this);
            return false;
        }
        ConfiguracaoClasse classe = Flecha.SortearClassePonderada(ativas.ToArray());
        var pool = new List<FaixaAtributo>(classe.atributos);
        int quantidade = UnityEngine.Random.Range(classe.quantidadeMinima, classe.quantidadeMaxima + 1);
        var estado = new EstadoGerado
        {
            nome = ObterNomePrefab(), descricao = descricao, classe = classe.classe,
            afinidade = SortearAfinidade(classe.classe, () => UnityEngine.Random.value)
        };
        for (int i = 0; i < quantidade; i++)
        {
            int indice = UnityEngine.Random.Range(0, pool.Count);
            FaixaAtributo faixa = pool[indice];
            pool.RemoveAt(indice);
            estado.atributos.Add(new ValorAtributo { atributo = faixa.atributo,
                valor = UnityEngine.Random.Range(faixa.minimo, faixa.maximo + 1) });
        }
        resultado = estado;
        AtualizarPopup();
        return true;
    }

    private static bool FaixasValidas(ConfiguracaoClasse classe)
    {
        if (classe.atributos == null || classe.quantidadeMinima < 0 ||
            classe.quantidadeMaxima < classe.quantidadeMinima || classe.quantidadeMaxima > classe.atributos.Count)
            return false;
        var tipos = new HashSet<TipoAtributoManopla>();
        foreach (var faixa in classe.atributos)
            if (faixa == null || !Enum.IsDefined(typeof(TipoAtributoManopla), faixa.atributo) ||
                !tipos.Add(faixa.atributo) || faixa.minimo < 0 || faixa.maximo < faixa.minimo || faixa.maximo == int.MaxValue)
                return false;
        return true;
    }

    // Mesmo resultado probabilistico de repetir rodadas vazias, sem loop ilimitado
    // que congelaria o Unity quando as chances fossem muito baixas.
    internal static int SortearClasse(double[] chances, Func<double> aleatorio)
    {
        var aprovadas = new List<int>();
        var falhasRestantes = new double[chances.Length + 1];
        falhasRestantes[chances.Length] = 1d;
        for (int i = chances.Length - 1; i >= 0; i--)
        {
            if (double.IsNaN(chances[i]) || chances[i] < 0d || chances[i] > 1d)
                throw new ArgumentOutOfRangeException(nameof(chances));
            falhasRestantes[i] = (1d - chances[i]) * falhasRestantes[i + 1];
        }
        if (falhasRestantes[0] >= 1d) throw new InvalidOperationException("Todas as classes desativadas.");
        for (int i = 0; i < chances.Length; i++)
        {
            double probabilidade = chances[i];
            if (aprovadas.Count == 0)
            {
                double algumaPassa = 1d - falhasRestantes[i];
                probabilidade = algumaPassa > 0d ? probabilidade / algumaPassa : 0d;
            }
            if (probabilidade > 0d && (probabilidade >= 1d || aleatorio() < probabilidade)) aprovadas.Add(i);
        }
        int desempate = Math.Min(aprovadas.Count - 1, (int)(aleatorio() * aprovadas.Count));
        return aprovadas[desempate];
    }

    internal static AfinidadeDivinaManopla SortearAfinidade(ClasseManopla classe, Func<double> aleatorio)
    {
        if (classe != ClasseManopla.Divino) return AfinidadeDivinaManopla.Nenhuma;
        return aleatorio() < 0.5d ? AfinidadeDivinaManopla.Luz : AfinidadeDivinaManopla.Trevas;
    }

    private string ObterNomePrefab()
    {
        if (prefabObjeto != null) return prefabObjeto.name;
        var persistente = GetComponent<ItemPersistente>();
        if (persistente != null && persistente.PrefabReferencia != null) return persistente.PrefabReferencia.name;
        return gameObject.name.Replace("(Clone)", "").Trim();
    }

    public int ObterValor(TipoAtributoManopla atributo)
    {
        if (!Gerado) return 0;
        foreach (var valor in resultado.atributos) if (valor.atributo == atributo) return valor.valor;
        return 0;
    }

    public void AtualizarPopup()
    {
        if (!Gerado) return;
        BuscarPopup();
        AtualizarDurabilidadeVisual();
        AtualizarIdentidadePopup();
        if (textoClasse != null)
        {
            textoClasse.text = resultado.classe.ToString() +
                (resultado.afinidade == AfinidadeDivinaManopla.Nenhuma ? "" : " - " + resultado.afinidade);
        }
        AtualizarLinhasAtributos(resultado.atributos);
    }

    internal bool AtendeRestricao(StatusPlayer jogador)
    {
        if (valorMinimoParaUsar <= 0) return true;
        if (jogador == null) return false;

        var equipamentos = jogador.GetComponent<GerenciadorEquipamentosPlayer>();
        EquiparManoplas atual = null;
        if (equipamentos != null)
            atual = ladoMao == LadoMaoEquipamento.Esquerda ? equipamentos.LuvaEsquerda : equipamentos.LuvaDireita;
        int bonusRemovidoNaTroca = atual != null && atual != this && atual.JaEquipado &&
            atual.gameObject.activeInHierarchy ? atual.ObterValor(atributoRestricao) : 0;
        return Espada.AtendeRestricaoAtributo(Espada.ObterAtributoTotal(jogador, atributoRestricao),
            bonusRemovidoNaTroca, valorMinimoParaUsar);
    }

    private void AtualizarRestricaoPopup()
    {
        if (popupInfo == null) return;
        if (grupoRestricao == null)
        {
            Transform achado = popupInfo.transform.Find("Fundo/Restricao");
            if (achado != null) grupoRestricao = achado.gameObject;
        }
        if (grupoRestricao == null) return;

        Camera camera = cameraJogador != null ? cameraJogador : Camera.main;
        StatusPlayer jogador = camera != null ? camera.GetComponentInParent<StatusPlayer>() : null;
        if (jogador == null && GerenciadorEquipamentosPlayer.Instancia != null)
            jogador = GerenciadorEquipamentosPlayer.Instancia.GetComponent<StatusPlayer>();

        bool restrito = !AtendeRestricao(jogador);
        grupoRestricao.SetActive(restrito);
        if (!restrito) return;

        Transform grupo = grupoRestricao.transform;
        if (textoAtributoRestricao == null) { Transform t = grupo.Find("Atributo"); if (t != null) textoAtributoRestricao = t.GetComponent<TMP_Text>(); }
        if (textoValorRestricao == null) { Transform t = grupo.Find("Valor"); if (t != null) textoValorRestricao = t.GetComponent<TMP_Text>(); }
        if (textoMensagemRestricao == null) { Transform t = grupo.Find("Descricao"); if (t != null) textoMensagemRestricao = t.GetComponent<TMP_Text>(); }
        if (textoAtributoRestricao != null)
            textoAtributoRestricao.text = atributoRestricao == TipoAtributoManopla.Mana ? "MP" : atributoRestricao.ToString();
        if (textoValorRestricao != null)
            textoValorRestricao.text = valorMinimoParaUsar.ToString(CultureInfo.InvariantCulture);
        if (textoMensagemRestricao != null)
            textoMensagemRestricao.text = "Seu valor está abaixo do mínimo";
    }

    private void AtualizarIdentidadePopup()
    {
        // Textos editoriais usam a configuracao atual, nunca o snapshot do sorteio.
        if (textoNome != null)
            textoNome.text = string.IsNullOrWhiteSpace(nomeExibicao) ? ObterNomePrefab() : nomeExibicao.Trim();
        if (textoDescricao != null) textoDescricao.text = descricao ?? string.Empty;
    }

    private void AtualizarLinhasAtributos(IReadOnlyList<ValorAtributo> atributos)
    {
        NormalizarLinhasPopup();
        EquiparManoplas equipada = ObterManoplaComparacao(out bool comparacaoDisponivel);
        atributos = CriarAtributosComparacao(atributos, equipada);
        for (int i = 0; i < LimiteLinhasPopup; i++)
        {
            TextoAtributo linha = textosValores[i];
            ValorAtributo valor = atributos != null && i < atributos.Count ? atributos[i] : null;
            if (linha.textoNome != null)
                linha.textoNome.text = valor != null ? (valor.atributo == TipoAtributoManopla.Mana ? "MP" : valor.atributo.ToString()) : string.Empty;
            if (linha.textoValor != null)
                linha.textoValor.text = valor != null ? "+" + valor.valor.ToString(CultureInfo.InvariantCulture) : string.Empty;
            AtualizarComparacaoLinha(linha, valor, equipada, comparacaoDisponivel);
        }
    }

    private static IReadOnlyList<ValorAtributo> CriarAtributosComparacao(
        IReadOnlyList<ValorAtributo> candidata, EquiparManoplas equipada)
    {
        var linhas = new List<ValorAtributo>();
        var tipos = new HashSet<TipoAtributoManopla>();
        if (candidata != null)
            foreach (var valor in candidata)
                if (valor != null && tipos.Add(valor.atributo)) linhas.Add(valor);
        if (equipada != null && equipada.resultado != null)
            foreach (var valor in equipada.resultado.atributos)
                if (valor != null && tipos.Add(valor.atributo))
                    linhas.Add(new ValorAtributo { atributo = valor.atributo, valor = 0 });
        return linhas;
    }

    private EquiparManoplas ObterManoplaComparacao(out bool disponivel)
    {
        disponivel = false;
        EquiparManoplas candidata = this;
        var gerenciador = GetComponentInParent<GerenciadorEquipamentosPlayer>();
        if (gerenciador == null) gerenciador = GerenciadorEquipamentosPlayer.Instancia;
        if (gerenciador == null) return null;
        EquiparManoplas atual = candidata.LadoMao == LadoMaoEquipamento.Esquerda ?
            gerenciador.LuvaEsquerda : gerenciador.LuvaDireita;
        // Mao sem equipamento: compara com zero. Nao soma a outra mao nem o valor base do player.
        if (atual == null || !atual.JaEquipado)
        {
            disponivel = true;
            return null;
        }
        EquiparManoplas atributos = atual;
        // Nao inventa uma vantagem se a manopla antiga ainda nao possui dados de atributos.
        disponivel = atributos != null && atributos.Gerado;
        return atributos;
    }

    private static void AtualizarComparacaoLinha(TextoAtributo linha, ValorAtributo valor,
        EquiparManoplas equipada, bool disponivel)
    {
        bool comparar = valor != null && disponivel;
        long diferenca = comparar ? (long)valor.valor - (equipada != null ? equipada.ObterValor(valor.atributo) : 0) : 0;
        bool maior = comparar && diferenca > 0;
        bool menor = comparar && diferenca < 0;
        DefinirIndicador(linha.setaUp, maior);
        DefinirIndicador(linha.setaDown, menor);
        DefinirIndicador(linha.sinalPositivo, maior);
        DefinirIndicador(linha.sinalNegativo, menor);
        if (linha.textoDiferenca != null)
            linha.textoDiferenca.text = comparar ? Math.Abs(diferenca).ToString(CultureInfo.InvariantCulture) : string.Empty;
    }

    private static void DefinirIndicador(GameObject indicador, bool ativo)
    {
        if (indicador != null && indicador.activeSelf != ativo) indicador.SetActive(ativo);
    }

    public string ExportarEstadoJson() => Gerado ? JsonUtility.ToJson(resultado) : null;

    public void RestaurarEstadoJson(string json)
    {
        resultado = LerEValidarEstadoJson(json);
        if (resultado == null)
        {
            PrepararMigracaoSaveLegado();
            return;
        }
        AtualizarPopup();
    }

    // Unity serializa classes inline como objetos vazios, mesmo antes do primeiro sorteio.
    // Nao confundir esse placeholder com um Comum valido que sorteou zero atributos.
    internal static bool EhResultadoVazioLegado(EstadoGerado estado)
    {
        return estado != null && estado.versao == 1 &&
            string.IsNullOrEmpty(estado.nome) && string.IsNullOrEmpty(estado.descricao) &&
            estado.classe == ClasseManopla.Comum && estado.afinidade == AfinidadeDivinaManopla.Nenhuma &&
            estado.atributos != null && estado.atributos.Count == 0 &&
            estado.cor == default(Color);
    }

    public static EstadoGerado LerEValidarEstadoJson(string json)
    {
        EstadoGerado estado = JsonUtility.FromJson<EstadoGerado>(json);
        if (EhResultadoVazioLegado(estado)) return null; // Migra somente o placeholder conhecido.
        if (estado == null || estado.versao != 1 || string.IsNullOrWhiteSpace(estado.nome) || estado.atributos == null ||
            !Enum.IsDefined(typeof(ClasseManopla), estado.classe) ||
            !Enum.IsDefined(typeof(AfinidadeDivinaManopla), estado.afinidade))
            throw new System.IO.InvalidDataException("Estado de manopla invalido.");
        var tipos = new HashSet<TipoAtributoManopla>();
        foreach (var valor in estado.atributos)
            if (valor == null || valor.valor < 0 || !Enum.IsDefined(typeof(TipoAtributoManopla), valor.atributo) || !tipos.Add(valor.atributo))
                throw new System.IO.InvalidDataException("Atributo de manopla invalido.");
        return estado;
    }

    private static List<ConfiguracaoClasse> CriarClassesPadrao()
    {
        var lista = new List<ConfiguracaoClasse>();
        int[] minimos = { 0, 1, 2, 3, 4, 6, 15, 15 };
        int[] maximos = { 1, 2, 3, 4, 5, 8, 15, 15 };
        for (int i = 0; i < 8; i++)
        {
            var classe = new ConfiguracaoClasse { classe = (ClasseManopla)i,
                chance = i == 0 ? 70f : i == 1 ? 25f : i == 2 ? 5f : 0f,
                quantidadeMinima = minimos[i], quantidadeMaxima = maximos[i] };
            foreach (TipoAtributoManopla tipo in Enum.GetValues(typeof(TipoAtributoManopla)))
                classe.atributos.Add(new FaixaAtributo { atributo = tipo, minimo = 1, maximo = 5 });
            lista.Add(classe);
        }
        return lista;
    }

    #endregion

    #region Durabilidade
    // Gancho para um futuro evento de combate. Nao aplica desgaste de combate automaticamente.
    public void AplicarDesgasteCombate(float quantidade)
    {
        if (JaEquipado) AplicarDesgaste(quantidade);
    }

    private void AplicarDesgaste(double quantidade)
    {
        if (destruindoPorDurabilidade || double.IsNaN(quantidade) || double.IsInfinity(quantidade) || quantidade < 0d) return;
        if (vidaAtual != ultimaVidaPublicada) vidaPrecisa = vidaAtual; // Save ou reparo alterou o campo.
        vidaPrecisa = CalcularVidaRestante(vidaPrecisa, quantidade);
        vidaAtual = (float)vidaPrecisa;
        ultimaVidaPublicada = vidaAtual;
        AtualizarDurabilidadeVisual();
        if (vidaAtual > 0f) return;
        destruindoPorDurabilidade = true;
        PrepararQuebraPorDurabilidade();
        GetComponent<ItemPersistente>()?.RegistrarConsumoPermanente();
        gameObject.SetActive(false);
        Destroy(gameObject);
    }

    internal static double CalcularVidaRestante(double atual, double desgaste)
    {
        return Math.Max(0d, atual - desgaste);
    }

    public void RepararCompleto()
    {
        if (destruindoPorDurabilidade) return;
        vidaAtual = vidaMaxima;
        ultimaVidaPublicada = float.NaN;
        AtualizarDurabilidadeVisual();
    }

    public void AtualizarDurabilidadeVisual()
    {
        if (textoDurabilidadeAtual != null) textoDurabilidadeAtual.text = vidaAtual.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"));
        if (textoDurabilidadeTotal != null) textoDurabilidadeTotal.text = vidaMaxima.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR"));
    }

    #endregion

}

// Compartilhado por todos os tipos de equipamento; nao depende de componente na cena.
internal static class EscalaVisualEquipamento
{
    public static void AplicarNoMundo(Transform alvo, Vector3 escalaMundo)
    {
        Transform pai = alvo.parent;
        Quaternion rotacao = alvo.localRotation;
        Vector3 atual = alvo.localScale;
        // Cada eixo do item pode apontar para um eixo diferente do osso.
        Vector3 nova = new Vector3(
            ConverterEixo(escalaMundo.x, pai, rotacao * Vector3.right, atual.x),
            ConverterEixo(escalaMundo.y, pai, rotacao * Vector3.up, atual.y),
            ConverterEixo(escalaMundo.z, pai, rotacao * Vector3.forward, atual.z));
        if (nova != atual)
            alvo.localScale = nova;
    }

    private static float ConverterEixo(float tamanho, Transform pai, Vector3 direcao, float atual)
    {
        float fator = pai != null ? pai.TransformVector(direcao).magnitude : 1f;
        if (fator <= 0.000001f) return atual;
        float escala = Mathf.Abs(tamanho) / fator;
        if (float.IsNaN(escala) || float.IsInfinity(escala) || escala <= 0f) return atual;
        return atual < 0f ? -escala : escala;
    }
}

internal static class LayoutPopupsEquipamentos
{
    private sealed class Entrada
    {
        public GameObject popup;
        public Camera camera;
        public Vector3 posicao;
        public Vector3 rotacao;
        public float espacamento;
        public float meiaLargura;
        public float centroVisual;
        public float centroNaLinha;
        public Vector3? escalaVisual;
    }

    private static readonly List<Entrada> entradas = new List<Entrada>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Limpar() { entradas.Clear(); }

    public static void Atualizar(GameObject popup, Camera camera, Vector3 posicao,
        Vector3 rotacao, float espacamento, Vector3? escalaVisual = null)
    {
        entradas.RemoveAll(e => e.popup == null || e.camera == null || !e.popup.activeInHierarchy);
        if (popup == null || !popup.activeInHierarchy || camera == null)
            return;
        Entrada entrada = entradas.Find(e => e.popup == popup);
        if (entrada == null)
        {
            entrada = new Entrada { popup = popup };
            entradas.Add(entrada);
        }
        entrada.camera = camera;
        entrada.posicao = posicao;
        entrada.rotacao = rotacao;
        entrada.espacamento = Mathf.Max(0f, espacamento);
        entrada.escalaVisual = escalaVisual;
        Reorganizar();
    }

    public static void Remover(GameObject popup)
    {
        entradas.RemoveAll(e => e.popup == null || e.popup == popup ||
            e.camera == null || !e.popup.activeInHierarchy);
        Reorganizar();
    }

    private static readonly Vector3[] cantosPopup = new Vector3[4];
    private const float FolgaEntreBordas = 0.03f;

    private static void MedirLargura(Entrada entrada)
    {
        float minimo = float.PositiveInfinity;
        float maximo = float.NegativeInfinity;
        Transform painel = entrada.popup.transform;
        Vector3 direita = entrada.camera.transform.right;
        // Mede somente UI visivel, incluindo o botao. Nao usa o tamanho do equipamento.
        foreach (UnityEngine.UI.Graphic visual in entrada.popup.GetComponentsInChildren<UnityEngine.UI.Graphic>(false))
        {
            if (!visual.isActiveAndEnabled) continue;
            visual.rectTransform.GetWorldCorners(cantosPopup);
            foreach (Vector3 canto in cantosPopup)
            {
                float x = Vector3.Dot(canto - painel.position, direita);
                minimo = Mathf.Min(minimo, x);
                maximo = Mathf.Max(maximo, x);
            }
        }
        bool valido = !float.IsInfinity(minimo) && !float.IsInfinity(maximo) &&
            !float.IsNaN(minimo) && !float.IsNaN(maximo);
        entrada.meiaLargura = valido ? (maximo - minimo) * 0.5f : 0f;
        entrada.centroVisual = valido ? (maximo + minimo) * 0.5f : 0f;
    }

    private static void Reorganizar()
    {
        // Primeiro aplica a orientacao final para medir a largura projetada na camera,
        // mesmo com escalas diferentes ou pivots fora do centro.
        foreach (Entrada entrada in entradas)
        {
            entrada.popup.transform.rotation = entrada.camera.transform.rotation * Quaternion.Euler(entrada.rotacao);
            if (entrada.escalaVisual.HasValue)
                EscalaVisualEquipamento.AplicarNoMundo(entrada.popup.transform, entrada.escalaVisual.Value);
            MedirLargura(entrada);
        }
        foreach (Entrada primeira in entradas)
        {
            if (entradas.Find(e => e.camera == primeira.camera) != primeira) continue;
            Entrada anterior = null;
            float distanciaMinima = 0f;
            foreach (Entrada entrada in entradas)
                if (entrada.camera == primeira.camera)
                    distanciaMinima = Mathf.Max(distanciaMinima, entrada.espacamento);

            foreach (Entrada entrada in entradas)
            {
                if (entrada.camera != primeira.camera) continue;
                // Preserva a distancia configurada como minimo entre centros e aumenta
                // automaticamente quando as larguras precisam de mais espaco.
                entrada.centroNaLinha = anterior == null ? 0f : anterior.centroNaLinha +
                    Mathf.Max(distanciaMinima, anterior.meiaLargura + entrada.meiaLargura + FolgaEntreBordas);
                anterior = entrada;
            }
            float centroConjunto = (-primeira.meiaLargura + anterior.centroNaLinha + anterior.meiaLargura) * 0.5f;
            Transform referencia = primeira.camera.transform;
            Vector3 origem = referencia.TransformPoint(primeira.posicao);
            foreach (Entrada entrada in entradas)
            {
                if (entrada.camera != primeira.camera) continue;
                entrada.popup.transform.position = origem + referencia.right *
                    (entrada.centroNaLinha - centroConjunto - entrada.centroVisual);
            }
        }
    }
}
