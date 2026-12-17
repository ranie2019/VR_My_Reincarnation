using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[DisallowMultipleComponent]
public class SlotInventario : MonoBehaviour, IXRSelectFilter, IXRHoverFilter
{
    [Header("Filho visual do slot")]
    [SerializeField] private GameObject visualSlot;

    [Header("Socket do slot")]
    [SerializeField] private XRSocketInteractor socketInteractor;
    [SerializeField] private Transform pontoEncaixe;

    [Header("Margem de seguranca (0.8 = 80% do slot)")]
    [SerializeField] private float margemDeSeguranca = 0.8f;

    [Header("Limite visual final do item")]
    [SerializeField] private Vector3 tamanhoVisualMaximoSlot = Vector3.zero;

    [Header("Retirada pelo Slot")]
    [SerializeField] private bool permitirRetiradaPorLaserNoSlot = true;
    [SerializeField] private XRSimpleInteractable interactableRetiradaPorSlot;
    [SerializeField] private Collider[] collidersRetiradaPorSlot;
    [SerializeField] private BoxCollider areaRetiradaLaserSlot;

    [Header("Contador")]
    [SerializeField] private TMP_Text contadorTMP;

    [Header("Stack")]
    [SerializeField] private int limiteStack = 99;

    [Header("Diagnostico Stack")]
    [SerializeField] private int diagnosticoQuantidadePilha;
    [SerializeField] private int diagnosticoRenderersAtivosTopo;
    [SerializeField] private int diagnosticoRenderersAtivosEscondidos;
    [SerializeField] private string diagnosticoTopoPilha;
    [SerializeField] private int diagnosticoAtualizacoesDaPilha;
    [SerializeField] private int diagnosticoAlteracoesFisicasReais;

    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip somAdicionarItem;
    [SerializeField] private AudioClip somRetirarItem;

    private readonly List<XRGrabInteractable> pilhaItens = new();
    private readonly Dictionary<XRGrabInteractable, EstadoOriginalItem> estadosOriginais = new();
    private readonly HashSet<XRGrabInteractable> itensRestauradosDoSave = new();
    private readonly HashSet<XRGrabInteractable> itensComEscalaVisualPendente = new();
    private readonly Dictionary<XRGrabInteractable, Vector3> escalasVisuaisInventario = new();
    private static readonly Dictionary<string, float> fatoresCanonicosPorTipo = new();
    private static readonly List<SlotInventario> slotsAtivosParaEscala = new();
    private static bool atualizandoFatoresCanonicos;

    private XRGrabInteractable itemGuardado;
    private XRGrabInteractable itemComListenerRetiradaExterna;
    private string nomeItemAtual = string.Empty;
    private bool ignorarProximoExited = false;
    // O Canvas Menu pode iniciar inativo. Nesse caso este componente ainda nao
    // recebeu o estado do InventarioVR quando o SaveManager restaura os itens.
    // Fechado por padrao impede que itens restaurados aparecam no mundo.
    private bool inventarioAberto;
    public bool VisualEstaDisponivel => inventarioAberto && visivelNaRolagem && gameObject.activeInHierarchy;
    private bool visivelNaRolagem = true;
    private bool operacaoInternaSocket;
    private bool atualizandoTopo;
    private bool aguardarFrameVisualParaEscala;
    private Coroutine rotinaRecalculoEscalaQuandoVisivel;
    private const string NomeAreaRetiradaLaserSlot = "__AreaRetiradaLaserSlot";
    private const int MaxTentativasRecalculoEscalaVisual = 20;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void LimparCacheCanonicoDeEscala()
    {
        fatoresCanonicosPorTipo.Clear();
        slotsAtivosParaEscala.Clear();
        atualizandoFatoresCanonicos = false;
    }

    private void Awake()
    {
        if (socketInteractor == null)
            socketInteractor = GetComponent<XRSocketInteractor>();

        SincronizarPontoEncaixeDoSocket();
        ConfigurarInteractableRetiradaPorSlot();

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();

        if (contadorTMP == null)
            contadorTMP = GetComponentInChildren<TMP_Text>(true);

        AtualizarContadorTMP();
    }

    private void OnEnable()
    {
        if (!slotsAtivosParaEscala.Contains(this))
            slotsAtivosParaEscala.Add(this);

        ConfigurarInteractableRetiradaPorSlot();

        if (socketInteractor != null)
        {
            socketInteractor.selectEntered.AddListener(OnItemEncaixado);
            socketInteractor.selectExited.AddListener(OnItemRetirado);
            socketInteractor.hoverEntered.AddListener(OnItemHoverEntrouNoSocket);
            RegistrarFiltrosInteracao();
        }

        RegistrarEventoRetiradaPorSlot();
        RegistrarFiltroNoItemGuardado();
    }

    private void OnDisable()
    {
        slotsAtivosParaEscala.Remove(this);
        RemoverFiltroDoItemGuardado();
        RemoverListenerRetiradaExterna();
        RemoverEventoRetiradaPorSlot();

        if (interactableRetiradaPorSlot != null)
            interactableRetiradaPorSlot.enabled = false;

        if (areaRetiradaLaserSlot != null)
            areaRetiradaLaserSlot.enabled = false;

        if (socketInteractor != null)
        {
            RemoverFiltrosInteracao();
            socketInteractor.selectEntered.RemoveListener(OnItemEncaixado);
            socketInteractor.selectExited.RemoveListener(OnItemRetirado);
            socketInteractor.hoverEntered.RemoveListener(OnItemHoverEntrouNoSocket);
        }
    }

    private void OnValidate()
    {
        margemDeSeguranca = Mathf.Clamp(margemDeSeguranca, 0.01f, 1f);
        limiteStack = Mathf.Clamp(limiteStack, 1, 99);

        if (socketInteractor == null)
            socketInteractor = GetComponent<XRSocketInteractor>();

        if (interactableRetiradaPorSlot == null)
            interactableRetiradaPorSlot = GetComponent<XRSimpleInteractable>();

        if ((collidersRetiradaPorSlot == null || collidersRetiradaPorSlot.Length == 0) &&
            TryGetComponent(out Collider colliderSlot))
        {
            collidersRetiradaPorSlot = new[] { colliderSlot };
        }

        SincronizarPontoEncaixeDoSocket();
    }

    private void ConfigurarInteractableRetiradaPorSlot()
    {
        if (!permitirRetiradaPorLaserNoSlot)
        {
            if (interactableRetiradaPorSlot != null)
                interactableRetiradaPorSlot.enabled = false;

            if (areaRetiradaLaserSlot != null)
                areaRetiradaLaserSlot.enabled = false;

            return;
        }

        if (interactableRetiradaPorSlot == null)
            interactableRetiradaPorSlot = GetComponent<XRSimpleInteractable>();

        if (interactableRetiradaPorSlot == null && GetComponent<XRBaseInteractable>() == null)
            interactableRetiradaPorSlot = gameObject.AddComponent<XRSimpleInteractable>();

        if (interactableRetiradaPorSlot == null)
            return;

        bool estavaHabilitado = interactableRetiradaPorSlot.enabled;
        if (estavaHabilitado)
            interactableRetiradaPorSlot.enabled = false;

        GarantirAreaRetiradaLaserSlot();
        SincronizarCollidersRetiradaPorSlot();
        AtualizarEstadoInteractableRetiradaPorSlot();
    }

    private void RegistrarEventoRetiradaPorSlot()
    {
        if (!permitirRetiradaPorLaserNoSlot || interactableRetiradaPorSlot == null)
            return;

        interactableRetiradaPorSlot.selectEntered.RemoveListener(AoSlotSelecionadoParaRetirada);
        interactableRetiradaPorSlot.selectEntered.AddListener(AoSlotSelecionadoParaRetirada);
    }

    private void RemoverEventoRetiradaPorSlot()
    {
        if (interactableRetiradaPorSlot != null)
            interactableRetiradaPorSlot.selectEntered.RemoveListener(AoSlotSelecionadoParaRetirada);
    }

    private void SincronizarCollidersRetiradaPorSlot()
    {
        if (interactableRetiradaPorSlot == null)
            return;

        List<Collider> collidersInteractable = interactableRetiradaPorSlot.colliders;
        for (int i = collidersInteractable.Count - 1; i >= 0; i--)
        {
            if (collidersInteractable[i] == null || ComponentePertenceAItemInventario(collidersInteractable[i]))
                collidersInteractable.RemoveAt(i);
        }

        if (collidersRetiradaPorSlot == null || collidersRetiradaPorSlot.Length == 0)
            collidersRetiradaPorSlot = GetComponents<Collider>();

        bool possuiCollider = AdicionarColliderRetirada(areaRetiradaLaserSlot, collidersInteractable);
        possuiCollider |= AdicionarCollidersRetirada(collidersRetiradaPorSlot, collidersInteractable);

        if (!possuiCollider && visualSlot != null)
            AdicionarCollidersRetirada(visualSlot.GetComponentsInChildren<Collider>(true), collidersInteractable);
    }

    private void GarantirAreaRetiradaLaserSlot()
    {
        if (areaRetiradaLaserSlot == null)
        {
            Transform existente = transform.Find(NomeAreaRetiradaLaserSlot);
            if (existente != null)
                areaRetiradaLaserSlot = existente.GetComponent<BoxCollider>();
        }

        if (areaRetiradaLaserSlot == null)
        {
            GameObject area = new GameObject(NomeAreaRetiradaLaserSlot);
            area.transform.SetParent(transform, false);
            areaRetiradaLaserSlot = area.AddComponent<BoxCollider>();
        }

        BoxCollider origem = ObterBoxColliderBaseDoSlot();
        Transform areaTransform = areaRetiradaLaserSlot.transform;
        Transform parentAlvo = origem != null ? origem.transform : transform;
        if (areaTransform.parent != parentAlvo)
            areaTransform.SetParent(parentAlvo, false);

        areaTransform.localPosition = Vector3.zero;
        areaTransform.localRotation = Quaternion.identity;
        areaTransform.localScale = Vector3.one;
        areaRetiradaLaserSlot.gameObject.layer = parentAlvo.gameObject.layer;
        areaRetiradaLaserSlot.isTrigger = false;
        areaRetiradaLaserSlot.enabled = false;

        if (origem != null)
        {
            areaRetiradaLaserSlot.center = origem.center;
            areaRetiradaLaserSlot.size = origem.size;
            return;
        }

        areaRetiradaLaserSlot.center = Vector3.zero;
        areaRetiradaLaserSlot.size = Vector3.one * 0.5f;
    }

    private BoxCollider ObterBoxColliderBaseDoSlot()
    {
        if (collidersRetiradaPorSlot != null)
        {
            for (int i = 0; i < collidersRetiradaPorSlot.Length; i++)
            {
                BoxCollider box = collidersRetiradaPorSlot[i] as BoxCollider;
                if (box != null && box != areaRetiradaLaserSlot && !ComponentePertenceAItemInventario(box))
                    return box;
            }
        }

        BoxCollider boxLocal = GetComponent<BoxCollider>();
        if (boxLocal != null && boxLocal != areaRetiradaLaserSlot)
            return boxLocal;

        if (visualSlot == null)
            return null;

        BoxCollider[] boxesVisuais = visualSlot.GetComponentsInChildren<BoxCollider>(true);
        for (int i = 0; i < boxesVisuais.Length; i++)
        {
            BoxCollider box = boxesVisuais[i];
            if (box != null && box != areaRetiradaLaserSlot && !ComponentePertenceAItemInventario(box))
                return box;
        }

        return null;
    }

    private bool AdicionarColliderRetirada(Collider colliderSlot, List<Collider> destino)
    {
        if (colliderSlot == null || destino == null || ComponentePertenceAItemInventario(colliderSlot))
            return false;

        if (!destino.Contains(colliderSlot))
            destino.Add(colliderSlot);

        return true;
    }

    private bool AdicionarCollidersRetirada(Collider[] origem, List<Collider> destino)
    {
        if (origem == null || destino == null)
            return false;

        bool adicionou = false;
        for (int i = 0; i < origem.Length; i++)
        {
            Collider colliderSlot = origem[i];
            if (colliderSlot == null || ComponentePertenceAItemInventario(colliderSlot))
                continue;

            if (!destino.Contains(colliderSlot))
                destino.Add(colliderSlot);

            adicionou = true;
        }

        return adicionou;
    }

    private void AtualizarEstadoInteractableRetiradaPorSlot()
    {
        if (interactableRetiradaPorSlot == null)
            return;

        bool deveFicarAtivo = permitirRetiradaPorLaserNoSlot &&
                              inventarioAberto &&
                              visivelNaRolagem &&
                              itemGuardado != null &&
                              TopoDaPilha() == itemGuardado;

        if (areaRetiradaLaserSlot != null && areaRetiradaLaserSlot.enabled != deveFicarAtivo)
            areaRetiradaLaserSlot.enabled = deveFicarAtivo;

        if (interactableRetiradaPorSlot.enabled != deveFicarAtivo)
            interactableRetiradaPorSlot.enabled = deveFicarAtivo;
    }

    private void LateUpdate()
    {
        if (DeveManterPivotNoPontoEncaixe())
        {
            PosicionarItemNoPontoDoSlot(itemGuardado.transform);
            GarantirEscalaVisualDoItemGuardado();
            TentarSelecionarTopoNoSocket();
            AtualizarEstadoInteractableRetiradaPorSlot();
            return;
        }

        if (inventarioAberto && visivelNaRolagem && itemGuardado != null)
        {
            PosicionarItemNoPontoDoSlot(itemGuardado.transform);
            GarantirEscalaVisualDoItemGuardado();
            TentarSelecionarTopoNoSocket();
        }

        AtualizarEstadoInteractableRetiradaPorSlot();
    }

    public bool canProcess => isActiveAndEnabled;

    public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
    {
        SalvarEstadoOriginalSeItem(interactable?.transform);

        var item = interactable?.transform != null
            ? interactable.transform.GetComponent<XRGrabInteractable>()
            : null;

        if (ItemPertenceAOutroSlot(item, "Filtro select"))
            return false;

        if (itemGuardado != null && interactable?.transform == itemGuardado.transform)
            return PodeSelecionarItemGuardado(interactor);

        return PodeInteragirCom(interactable?.transform);
    }

    public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable interactable)
    {
        SalvarEstadoOriginalSeItem(interactable?.transform);

        var item = interactable?.transform != null
            ? interactable.transform.GetComponent<XRGrabInteractable>()
            : null;

        if (ItemPertenceAOutroSlot(item, "Filtro hover"))
            return false;

        return PodeInteragirCom(interactable?.transform);
    }

    private bool PodeInteragirCom(Transform interactableTransform)
    {
        var item = interactableTransform != null
            ? interactableTransform.GetComponent<XRGrabInteractable>()
            : null;

        if (ItemPertenceAOutroSlot(item, "PodeInteragirCom"))
            return false;

        // Aba filtrada do inventario (Equipamento/Consumo/Missao) so aceita itens da propria categoria.
        if ((itemGuardado == null || interactableTransform != itemGuardado.transform) &&
            !FiltroCategoriaInventario.PermiteItem(item))
            return false;

        if (inventarioAberto && visivelNaRolagem)
            return true;

        if (itemGuardado == null || interactableTransform == null)
            return false;

        return interactableTransform == itemGuardado.transform;
    }

    private bool PodeSelecionarItemGuardado(IXRSelectInteractor interactor)
    {
        if (EhSocketDoSlot(interactor))
            return PodeInteragirCom(itemGuardado.transform);

        if (EhOutroSocket(interactor))
            return false;

        return inventarioAberto && visivelNaRolagem && !atualizandoTopo;
    }

    private bool EhSocketDoSlot(IXRSelectInteractor interactor)
    {
        return socketInteractor != null && interactor is Component componente && componente == socketInteractor;
    }

    private bool EhOutroSocket(IXRSelectInteractor interactor)
    {
        return socketInteractor != null &&
               interactor is XRSocketInteractor outroSocket &&
               outroSocket != socketInteractor;
    }

    private void RegistrarFiltrosInteracao()
    {
        RegistrarFiltroSelecao();
        RegistrarFiltroHover();
    }

    private void RemoverFiltrosInteracao()
    {
        socketInteractor.selectFilters.Remove(this);
        socketInteractor.hoverFilters.Remove(this);
    }

    private void RegistrarFiltroSelecao()
    {
        var filtros = socketInteractor.selectFilters;

        for (int i = 0; i < filtros.count; i++)
        {
            if (ReferenceEquals(filtros.GetAt(i), this))
                return;
        }

        filtros.Add(this);
    }

    private void RegistrarFiltroHover()
    {
        var filtros = socketInteractor.hoverFilters;

        for (int i = 0; i < filtros.count; i++)
        {
            if (ReferenceEquals(filtros.GetAt(i), this))
                return;
        }

        filtros.Add(this);
    }

    private void RegistrarFiltroNoItemGuardado()
    {
        if (itemGuardado == null)
            return;

        RegistrarListenerRetiradaExterna(itemGuardado);

        var filtros = itemGuardado.selectFilters;
        for (int i = 0; i < filtros.count; i++)
        {
            if (ReferenceEquals(filtros.GetAt(i), this))
                return;
        }

        filtros.Add(this);
    }

    private void RemoverFiltroDoItemGuardado()
    {
        if (itemGuardado == null)
            return;

        itemGuardado.selectFilters.Remove(this);

        if (itemComListenerRetiradaExterna == itemGuardado)
            RemoverListenerRetiradaExterna();
    }

    private void RegistrarListenerRetiradaExterna(XRGrabInteractable item)
    {
        if (item == null || itemComListenerRetiradaExterna == item)
            return;

        RemoverListenerRetiradaExterna();
        item.selectEntered.RemoveListener(AoItemGuardadoSelecionadoPorInteractorExterno);
        item.selectEntered.AddListener(AoItemGuardadoSelecionadoPorInteractorExterno);
        itemComListenerRetiradaExterna = item;
    }

    private void RemoverListenerRetiradaExterna()
    {
        if (itemComListenerRetiradaExterna != null)
            itemComListenerRetiradaExterna.selectEntered.RemoveListener(AoItemGuardadoSelecionadoPorInteractorExterno);

        itemComListenerRetiradaExterna = null;
    }

    private void SincronizarPontoEncaixeDoSocket()
    {
        if (socketInteractor == null)
            return;

        if (pontoEncaixe == null)
            pontoEncaixe = BuscarPontoEncaixeNoSlot();

        if (pontoEncaixe == null)
            pontoEncaixe = socketInteractor.attachTransform;

        if (pontoEncaixe != null && socketInteractor.attachTransform != pontoEncaixe)
            socketInteractor.attachTransform = pontoEncaixe;
    }

    private Transform BuscarPontoEncaixeNoSlot()
    {
        Transform direto = transform.Find("PontoEncaixe");
        if (direto != null)
            return direto;

        Transform[] filhos = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < filhos.Length; i++)
        {
            if (filhos[i] != transform && filhos[i].name == "PontoEncaixe")
                return filhos[i];
        }

        return null;
    }

    private bool DeveManterPivotNoPontoEncaixe()
    {
        return itemGuardado != null &&
               socketInteractor != null &&
               socketInteractor.IsSelecting(itemGuardado) &&
               SelecionadoApenasPeloSocket(itemGuardado);
    }

    private bool SelecionadoApenasPeloSocket(XRGrabInteractable item)
    {
        if (item == null || item.interactorsSelecting.Count == 0)
            return false;

        for (int i = 0; i < item.interactorsSelecting.Count; i++)
        {
            if (!EhSocketDoSlot(item.interactorsSelecting[i]))
                return false;
        }

        return true;
    }

    // --- STACK LIFO -----------------------------------------------------------

    private XRGrabInteractable TopoDaPilha()
    {
        return pilhaItens.Count > 0 ? pilhaItens[pilhaItens.Count - 1] : null;
    }

    private EstadoItemInventario ObterEstadoInventario(XRGrabInteractable item, bool criarSeNecessario)
    {
        if (item == null)
            return null;

        var estado = item.GetComponent<EstadoItemInventario>();
        if (estado == null && criarSeNecessario)
            estado = item.gameObject.AddComponent<EstadoItemInventario>();

        return estado;
    }

    private bool ItemPertenceAOutroSlot(XRGrabInteractable item, string contexto)
    {
        var estado = ObterEstadoInventario(item, false);
        if (estado == null || !estado.estaNoInventario || estado.slotAtual == this)
            return false;

        return true;
    }

    private bool PodeAceitarItemNoSlot(XRGrabInteractable item, string contexto)
    {
        if (item == null)
            return false;

        if (ItemPertenceAOutroSlot(item, contexto))
            return false;

        var estado = ObterEstadoInventario(item, false);
        if (estado != null && estado.estaNoInventario && estado.slotAtual == this && !pilhaItens.Contains(item))
            return false;

        return true;
    }

    private EstadoItemInventario MarcarItemAceitoPeloSlot(XRGrabInteractable item, bool escondido, string contexto)
    {
        var estado = ObterEstadoInventario(item, true);
        if (estado == null)
            return null;

        if (estadosOriginais.TryGetValue(item, out EstadoOriginalItem estadoOriginal))
            PrepararInteractableParaInventario(item, estadoOriginal);

        estado.MarcarAceito(this, escondido);
        MarcarPersistenciaComoInventario(item);
        return estado;
    }

    private void MarcarItemComoTopo(XRGrabInteractable item)
    {
        var estado = ObterEstadoInventario(item, true);
        if (estado == null)
            return;

        estado.MarcarTopo(this);
        MarcarPersistenciaComoInventario(item);
    }

    private void MarcarItemComoEscondidoNaPilha(XRGrabInteractable item)
    {
        var estado = ObterEstadoInventario(item, true);
        if (estado == null)
            return;

        estado.MarcarEscondido(this);
        MarcarPersistenciaComoInventario(item);
    }

    private void LiberarEstadoInventarioDoItem(XRGrabInteractable item)
    {
        var estado = ObterEstadoInventario(item, false);
        if (estado != null)
            estado.Liberar();

        MarcarPersistenciaComoSoltoNaCena(item);
    }

    private void MarcarPersistenciaComoInventario(XRGrabInteractable item)
    {
        ItemPersistente persistente = item != null ? item.GetComponent<ItemPersistente>() : null;
        if (persistente != null)
            persistente.MarcarComoNoInventario();
    }

    private void MarcarPersistenciaComoSoltoNaCena(XRGrabInteractable item)
    {
        ItemPersistente persistente = item != null ? item.GetComponent<ItemPersistente>() : null;
        if (persistente != null)
            persistente.MarcarComoSoltoNaCena();
    }

    private void RejeitarSelecaoDoSocket(XRGrabInteractable item, string contexto)
    {
        if (item == null || socketInteractor == null || socketInteractor.interactionManager == null)
            return;

        if (!socketInteractor.IsSelecting(item))
            return;

        bool operacaoAnterior = operacaoInternaSocket;
        operacaoInternaSocket = true;

        try
        {
            socketInteractor.interactionManager.SelectExit(
                (IXRSelectInteractor)socketInteractor,
                (IXRSelectInteractable)item
            );
        }
        finally
        {
            operacaoInternaSocket = operacaoAnterior;
        }
    }

    private void OnItemHoverEntrouNoSocket(HoverEnterEventArgs args)
    {
        SalvarEstadoOriginalSeItem(args.interactableObject?.transform);

        if (!inventarioAberto || !visivelNaRolagem || pilhaItens.Count == 0)
            return;

        var itemExtra = args.interactableObject.transform.GetComponent<XRGrabInteractable>();
        if (itemExtra == null || itemExtra == itemGuardado || pilhaItens.Contains(itemExtra))
            return;

        if (!PodeAceitarItemNoSlot(itemExtra, "hover do socket"))
            return;

        TentarEmpilharItemExtra(itemExtra);
    }

    private bool TentarEmpilharItemExtra(XRGrabInteractable itemExtra)
    {
        if (itemExtra == null || pilhaItens.Count == 0)
            return false;

        if (pilhaItens.Contains(itemExtra))
            return false;

        if (!PodeAceitarItemNoSlot(itemExtra, "empilhar item extra"))
            return false;

        string nomeExtra = ObterNomeItem(itemExtra);
        if (string.IsNullOrEmpty(nomeExtra) || nomeExtra != nomeItemAtual)
            return false;

        if (pilhaItens.Count >= limiteStack)
            return false;

        SalvarEstadoOriginalSeNecessario(itemExtra);
        AtualizarRenderersAtivosNoEstadoOriginal(itemExtra, estadosOriginais[itemExtra]);
        MarcarItemAceitoPeloSlot(itemExtra, false, "empilhar item extra");

        XRGrabInteractable topoAnterior = TopoDaPilha();
        pilhaItens.Add(itemExtra);
        InvalidarEscalaVisualParaRecalculo(itemExtra);
        InvalidarEscalaVisualParaRecalculo(topoAnterior);
        AtualizarContadorTMP();

        TrocarTopoSelecionado(topoAnterior, itemExtra);
        TocarSom(somAdicionarItem);
        return true;
    }

    private void TrocarTopoSelecionado(XRGrabInteractable topoAnterior, XRGrabInteractable novoTopo)
    {
        if (novoTopo == null)
            return;

        atualizandoTopo = true;
        operacaoInternaSocket = true;

        try
        {
            RemoverFiltroDoItemGuardado();

            var manager = socketInteractor != null ? socketInteractor.interactionManager : null;
            if (manager != null && topoAnterior != null && socketInteractor.IsSelecting(topoAnterior))
                manager.SelectExit((IXRSelectInteractor)socketInteractor, (IXRSelectInteractable)topoAnterior);

            if (topoAnterior != null && topoAnterior != novoTopo)
                EsconderItemNaPilha(topoAnterior);

            AplicarVisualNoSlot(novoTopo, true);

            SelecionarTopoNoSocket(novoTopo);
            RegistrarFiltroNoItemGuardado();
            AtualizarContadorTMP();
        }
        finally
        {
            operacaoInternaSocket = false;
            atualizandoTopo = false;
        }
    }

    private void EsconderItemNaPilha(XRGrabInteractable item)
    {
        if (item == null)
            return;

        SalvarEstadoOriginalSeNecessario(item);
        EstadoOriginalItem estado = estadosOriginais[item];
        ParentarItemNoSlot(item);
        PosicionarItemNoPontoDoSlot(item.transform);

        foreach (var estadoRenderer in estado.Renderers)
        {
            if (estadoRenderer.Renderer != null)
                estadoRenderer.Renderer.enabled = false;
        }

        SetUiDoItemVisivel(estado, false);

        AplicarCollidersDoItemDaPilha(item, estado, false);
        AplicarFisicaDoItemDaPilha(item, estado, false);

        MarcarItemComoEscondidoNaPilha(item);
    }

    private void AplicarVisualNoSlot(XRGrabInteractable item, bool forcarEscalaMesmoInvisivel = false)
    {
        if (item == null)
            return;

        SalvarEstadoOriginalSeNecessario(item);
        EstadoOriginalItem estado = estadosOriginais[item];
        AtualizarRenderersAtivosNoEstadoOriginal(item, estado);
        AtivarRenderersOriginaisDoItem(item, estado);

        itemGuardado = item;
        MarcarItemComoTopo(item);
        item.gameObject.SetActive(true);

        ParentarItemNoSlot(item);
        PosicionarItemNoPontoDoSlot(item.transform);

        ReaplicarEscalaBaseRestauradaDoSave(item, estado);

        foreach (var estadoRenderer in estado.Renderers)
        {
            if (estadoRenderer.Renderer != null)
                estadoRenderer.Renderer.enabled = estadoRenderer.Enabled && inventarioAberto && visivelNaRolagem;
        }

        SetUiDoItemVisivel(estado, false);

        AplicarCollidersDoItemDaPilha(item, estado, true);
        AplicarFisicaDoItemDaPilha(item, estado, true);

        bool forcarRecalculo = forcarEscalaMesmoInvisivel ||
                               itensRestauradosDoSave.Contains(item) ||
                               itensComEscalaVisualPendente.Contains(item);
        AplicarOuAgendarEscalaVisual(item, estado, forcarRecalculo);
        AtualizarVisibilidadeDaPilha();

        Physics.SyncTransforms();
    }

    private void PrepararEscalaVisualPendenteNoSlot(XRGrabInteractable item, EstadoOriginalItem estado)
    {
        if (item == null || estado == null)
            return;

        ReaplicarEscalaBaseRestauradaDoSave(item, estado);
        GarantirEscalaOriginal(item.transform);
        PrepararEscalaParaSlot(item.transform, estado);
        PosicionarItemNoPontoDoSlot(item.transform);
    }

    private void AplicarOuAgendarEscalaVisual(XRGrabInteractable item, EstadoOriginalItem estado, bool forcarRecalculo)
    {
        if (item == null || estado == null)
            return;

        if (!SlotVisualProntoParaCalcularEscala(item, estado))
        {
            PrepararEscalaVisualPendenteNoSlot(item, estado);

            if (forcarRecalculo || itensRestauradosDoSave.Contains(item) || !escalasVisuaisInventario.ContainsKey(item))
                MarcarEscalaVisualPendente(item);

            AgendarRecalculoEscalaQuandoVisivel();
            return;
        }

        AplicarEscalaVisualFixaNoSlot(item, estado, forcarRecalculo);
    }

    private void MarcarEscalaVisualPendente(XRGrabInteractable item)
    {
        if (item == null)
            return;

        itensComEscalaVisualPendente.Add(item);
        escalasVisuaisInventario.Remove(item);
    }

    private bool SlotVisualProntoParaCalcularEscala(XRGrabInteractable item, EstadoOriginalItem estado)
    {
        if (item == null || estado == null || aguardarFrameVisualParaEscala)
            return false;

        if (!inventarioAberto || !visivelNaRolagem || !gameObject.activeInHierarchy || !item.gameObject.activeInHierarchy)
            return false;

        for (int i = 0; i < estado.Renderers.Length; i++)
        {
            Renderer renderer = estado.Renderers[i].Renderer;
            if (renderer == null || !estado.Renderers[i].Enabled)
                continue;

            if (renderer.enabled && renderer.gameObject.activeInHierarchy)
                return true;
        }

        return false;
    }

    private void AgendarRecalculoEscalaQuandoVisivel()
    {
        if (!isActiveAndEnabled || rotinaRecalculoEscalaQuandoVisivel != null)
            return;

        rotinaRecalculoEscalaQuandoVisivel = StartCoroutine(RecalcularEscalaQuandoVisivel());
    }

    private IEnumerator RecalcularEscalaQuandoVisivel()
    {
        for (int tentativa = 0; tentativa < MaxTentativasRecalculoEscalaVisual; tentativa++)
        {
            // Calcula depois que o socket/XR terminou de atualizar a transformacao
            // e os Renderer.bounds deste frame.
            yield return new WaitForEndOfFrame();

            if (!inventarioAberto || !visivelNaRolagem || !gameObject.activeInHierarchy)
                break;

            aguardarFrameVisualParaEscala = false;
            if (TentarRecalcularEscalaPendenteVisivel())
                break;

            if (tentativa == MaxTentativasRecalculoEscalaVisual - 1)
            {
                // Diagnostico: o item continua sem escala ajustada ao slot (aparece grande demais).
                XRGrabInteractable itemPendente = itemGuardado != null ? itemGuardado : TopoDaPilha();
                Debug.LogWarning("[SlotInventario] Escala visual nao ajustada apos " + MaxTentativasRecalculoEscalaVisual +
                    " tentativas. slot=" + name + " item=" + (itemPendente != null ? itemPendente.name : "(nenhum)") +
                    " aberto=" + inventarioAberto + " visivel=" + visivelNaRolagem +
                    " pendente=" + (itemPendente != null && itensComEscalaVisualPendente.Contains(itemPendente)) +
                    " registrada=" + (itemPendente != null && escalasVisuaisInventario.ContainsKey(itemPendente)), this);
            }
        }

        rotinaRecalculoEscalaQuandoVisivel = null;
    }

    private bool TentarRecalcularEscalaPendenteVisivel()
    {
        XRGrabInteractable item = itemGuardado != null ? itemGuardado : TopoDaPilha();
        if (item == null || !estadosOriginais.TryGetValue(item, out EstadoOriginalItem estado))
            return false;

        bool precisaRecalcular = itensRestauradosDoSave.Contains(item) ||
                                 itensComEscalaVisualPendente.Contains(item) ||
                                 !escalasVisuaisInventario.ContainsKey(item);

        if (!precisaRecalcular)
            return true;

        if (!inventarioAberto || !visivelNaRolagem)
            return false;

        item.gameObject.SetActive(true);
        AtivarRenderersOriginaisDoItem(item, estado);
        ParentarItemNoSlot(item);
        PosicionarItemNoPontoDoSlot(item.transform);
        Physics.SyncTransforms();
        AplicarOuAgendarEscalaVisual(item, estado, true);
        AtualizarVisibilidadeVisual();
        Physics.SyncTransforms();

        return escalasVisuaisInventario.ContainsKey(item) &&
               !itensComEscalaVisualPendente.Contains(item) &&
               !itensRestauradosDoSave.Contains(item);
    }

    private static void AtivarRenderersOriginaisDoItem(XRGrabInteractable item, EstadoOriginalItem estado)
    {
        if (item == null || estado == null)
            return;

        bool algumRendererAtivo = false;
        for (int i = 0; i < estado.Renderers.Length; i++)
        {
            Renderer renderer = estado.Renderers[i].Renderer;
            if (renderer != null && estado.Renderers[i].Enabled && renderer.gameObject.activeInHierarchy)
            {
                renderer.enabled = true;
                algumRendererAtivo = true;
            }
        }

        // Itens restaurados de save podem chegar com os renderers ja desligados;
        // nesse caso a captura inicial registra todos como invisiveis. Garanta
        // que ao menos o mesh principal volte a ser renderizado no inventario.
        if (algumRendererAtivo)
            return;

        Renderer[] renderers = item.GetComponentsInChildren<Renderer>(true);
        Renderer rendererPrincipal = null;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer candidato = renderers[i];
            if (candidato == null || !candidato.gameObject.activeInHierarchy)
                continue;

            if (candidato is MeshRenderer || candidato is SkinnedMeshRenderer)
            {
                rendererPrincipal = candidato;
                break;
            }

            if (rendererPrincipal == null)
                rendererPrincipal = candidato;
        }

        if (rendererPrincipal == null)
            return;

        rendererPrincipal.enabled = true;
        for (int i = 0; i < estado.Renderers.Length; i++)
        {
            if (estado.Renderers[i].Renderer == rendererPrincipal)
            {
                estado.Renderers[i] = new EstadoRenderer(rendererPrincipal, true);
                break;
            }
        }
    }

    private void GarantirEscalaVisualDoItemGuardado()
    {
        XRGrabInteractable item = itemGuardado;
        if (item == null || !inventarioAberto || !visivelNaRolagem ||
            !estadosOriginais.TryGetValue(item, out EstadoOriginalItem estado))
            return;

        if (!escalasVisuaisInventario.TryGetValue(item, out Vector3 escalaVisual) || !EscalaValida(escalaVisual))
        {
            AgendarRecalculoEscalaQuandoVisivel();
            return;
        }

        // O XR pode reaplicar a escala-alvo capturada antes do encaixe. Reaplica
        // a escala visual calculada e verifica novamente o limite do slot.
        Vector3 escalaAtual = item.transform.lossyScale;
        // Rotacao do menu, troca de slot e o pivot de encaixe podem invalidar
        // os limites sem alterar a escala numerica do item.
        if ((escalaAtual - escalaVisual).sqrMagnitude <= 0.00000001f)
        {
            if (EscalaVisualAtualCabeNoSlot(item)) return;
            // O encaixe alinha o pivot, mas meshes como flechas possuem centro
            // deslocado. Recentraliza antes de tentar reduzir a escala outra vez.
            var escalavel = item.GetComponent<ItemInventarioEscalavel>();
            if (escalavel != null && TryObterBoundsVisualPermitido(out Bounds permitido) &&
                escalavel.CentralizarVisualAtualNoSlot(transform, permitido)) return;
        }

        Vector3 escalaLocal = ConverterEscalaMundoParaLocal(escalaVisual, item.transform.parent);
        item.transform.localScale = escalaLocal;
        item.SetTargetLocalScale(escalaLocal);
        Physics.SyncTransforms();

        if (!EscalaVisualAtualCabeNoSlot(item))
        {
            InvalidarEscalaVisualParaRecalculo(item);
            AplicarEscalaVisualFixaNoSlot(item, estado, true);
            return;
        }

        RegistrarEscalaVisualInventario(item);
    }

    private void AplicarEscalaVisualFixaNoSlot(XRGrabInteractable item, EstadoOriginalItem estado, bool forcarRecalculo = false)
    {
        if (item == null || estado == null)
            return;

        if (!SlotVisualProntoParaCalcularEscala(item, estado))
        {
            PrepararEscalaVisualPendenteNoSlot(item, estado);
            MarcarEscalaVisualPendente(item);
            AgendarRecalculoEscalaQuandoVisivel();
            return;
        }

        if (!forcarRecalculo && TentarAplicarEscalaVisualInventario(item, estado))
        {
            PosicionarItemNoPontoDoSlot(item.transform);
            return;
        }

        escalasVisuaisInventario.Remove(item);
        ReaplicarEscalaBaseRestauradaDoSave(item, estado);
        GarantirEscalaOriginal(item.transform);
        PosicionarItemNoPontoDoSlot(item.transform);
        PrepararEscalaParaSlot(item.transform, estado);
        PosicionarItemNoPontoDoSlot(item.transform);
        if (!AjustarEscalaVisualFinalNoSlot(item.transform, estado))
        {
            MarcarEscalaVisualPendente(item);
            AgendarRecalculoEscalaQuandoVisivel();
            return;
        }

        RegistrarEscalaVisualInventario(item);
        itensComEscalaVisualPendente.Remove(item);
        itensRestauradosDoSave.Remove(item);
    }

    private void RestaurarItemParaMundo(XRGrabInteractable item, bool aguardarXR = true)
    {
        if (item == null)
            return;

        LimparEscalaVisualInventario(item);

        if (!estadosOriginais.TryGetValue(item, out EstadoOriginalItem estado))
        {
            RestaurarEscalaEParentParaMundo(item);
            RestaurarFisicaDoItem(item);
            LiberarEstadoInventarioDoItem(item);
            if (aguardarXR) StartCoroutine(RestaurarFisicaQuandoXRTerminar(item));
            Physics.SyncTransforms();
            return;
        }

        RestaurarEscalaEParentParaMundo(item);

        var escalaComp = item.GetComponent<EscalaOriginalItem>();
        if (escalaComp != null && escalaComp.inicializado)
            escalaComp.LimparTravaDoSlot(this);

        foreach (var estadoRenderer in estado.Renderers)
        {
            if (estadoRenderer.Renderer != null)
                estadoRenderer.Renderer.enabled = estadoRenderer.Enabled;
        }

        RestaurarUiOriginalDoItem(estado);

        RestaurarFisicaDoItem(item);
        LiberarEstadoInventarioDoItem(item);
        if (aguardarXR) StartCoroutine(RestaurarEscalaOriginalNoProximoFrame(item));
        if (aguardarXR) StartCoroutine(RestaurarFisicaQuandoXRTerminar(item));

        Physics.SyncTransforms();
    }

    // Uma retirada manual pode terminar com o item vestido ou em outro slot
    // antes do fim da selecao XR. A rotina antiga nao deve mais mover a peca.
    private static bool ContinuaSolto(XRGrabInteractable item)
    {
        return item != null && !EstadoItemInventario.EstaNoInventario(item) &&
            string.IsNullOrEmpty(GerenciadorEquipamentosPlayer.IdentificarPosicaoVestida(item.gameObject));
    }

    private IEnumerator RestaurarEscalaOriginalNoProximoFrame(XRGrabInteractable item)
    {
        yield return null;

        if (!ContinuaSolto(item))
            yield break;

        RestaurarEscalaEParentParaMundo(item);

        yield return new WaitForFixedUpdate();

        if (ContinuaSolto(item))
            RestaurarEscalaEParentParaMundo(item);

        while (ContinuaSolto(item) && item.isSelected)
            yield return null;

        if (ContinuaSolto(item))
            RestaurarEscalaEParentParaMundo(item);
    }

    private IEnumerator RestaurarFisicaQuandoXRTerminar(XRGrabInteractable item)
    {
        yield return null;

        while (ContinuaSolto(item) && item.isSelected)
            yield return null;

        if (item == null)
            yield break;

        yield return new WaitForFixedUpdate();
        if (ContinuaSolto(item)) RestaurarFisicaDoItem(item);
    }

    private void RestaurarFisicaDoItem(XRGrabInteractable item)
    {
        if (item == null)
            return;

        item.gameObject.SetActive(true);

        if (!estadosOriginais.TryGetValue(item, out EstadoOriginalItem estado))
        {
            item.enabled = true;

            foreach (var collider in item.GetComponentsInChildren<Collider>(true))
            {
                if (collider != null)
                    collider.enabled = true;
            }

            var rbFallback = item.GetComponent<Rigidbody>();
            if (rbFallback != null)
            {
                rbFallback.isKinematic = false;
                rbFallback.useGravity = true;
                rbFallback.detectCollisions = true;
                rbFallback.WakeUp();
            }

            return;
        }

        item.enabled = estado.GrabEnabled;

        foreach (var estadoCollider in estado.Colliders)
        {
            if (estadoCollider.Collider != null)
                estadoCollider.Collider.enabled = estadoCollider.Enabled;
        }

        Rigidbody rb = item.GetComponent<Rigidbody>();
        if (rb != null)
        {
            if (estado.TinhaRigidbody)
            {
                if (estado.ForcarFisicaDinamicaAoSair)
                {
                    rb.isKinematic = false;
                    rb.useGravity = true;
                    rb.detectCollisions = true;
                }
                else
                {
                    rb.isKinematic = estado.RigidbodyKinematic;
                    rb.useGravity = estado.RigidbodyUseGravity;
                    rb.detectCollisions = estado.RigidbodyDetectCollisions;
                }

                rb.constraints = estado.ConstraintsOriginal;
                rb.collisionDetectionMode = estado.CollisionDetectionModeOriginal;
                rb.interpolation = estado.InterpolationOriginal;
                rb.linearDamping = estado.LinearDampingOriginal;
                rb.angularDamping = estado.AngularDampingOriginal;
            }
            else
            {
                rb.isKinematic = false;
                rb.useGravity = true;
                rb.detectCollisions = true;
            }

            rb.WakeUp();
        }

        item.throwOnDetach = estado.ThrowOnDetachOriginal;

    }

    private void RestaurarEscalaEParentParaMundo(XRGrabInteractable item)
    {
        if (item == null)
            return;

        if (!estadosOriginais.TryGetValue(item, out EstadoOriginalItem estado))
        {
            item.transform.SetParent(null, true);
            return;
        }

        item.transform.SetParent(null, true);

        var escalaComp = item.GetComponent<EscalaOriginalItem>();
        if (escalaComp != null && escalaComp.inicializado)
            escalaComp.LimparTravaDoSlot(this);

        Vector3 escalaOriginalMundo = ObterEscalaOriginalMundoDoEstado(item, estado);
        item.transform.localScale = escalaOriginalMundo;
        item.SetTargetLocalScale(escalaOriginalMundo);
    }

    private void RestaurarEscalaOriginalDoEstado(XRGrabInteractable item, EstadoOriginalItem estado, bool restaurarTargetOriginal)
    {
        if (item == null || estado == null)
            return;

        Transform itemTransform = item.transform;

        var escalaComp = item.GetComponent<EscalaOriginalItem>();
        if (escalaComp != null && escalaComp.inicializado)
            escalaComp.LimparTravaDoSlot(this);

        Vector3 escalaOriginalMundo = ObterEscalaOriginalMundoDoEstado(item, estado);
        Vector3 escalaLocalOriginal = ConverterEscalaMundoParaLocal(escalaOriginalMundo, itemTransform.parent);

        itemTransform.localScale = escalaLocalOriginal;
        item.SetTargetLocalScale(restaurarTargetOriginal && itemTransform.parent == estado.ParentOriginal
            ? estado.TargetLocalScaleOriginal
            : escalaLocalOriginal);
    }

    private void TentarSelecionarTopoNoSocket()
    {
        if (!inventarioAberto || !visivelNaRolagem || itemGuardado == null || socketInteractor == null)
            return;

        SelecionarTopoNoSocket(itemGuardado);
    }

    private void SelecionarTopoNoSocket(XRGrabInteractable item)
    {
        if (item == null || !item.isActiveAndEnabled || socketInteractor == null ||
            !socketInteractor.isActiveAndEnabled || socketInteractor.interactionManager == null)
            return;

        if (socketInteractor.IsSelecting(item))
            return;

        IXRSelectInteractor interactor = socketInteractor;
        IXRSelectInteractable interactable = item;
        XRInteractionManager manager = socketInteractor.interactionManager;
        if (manager.isActiveAndEnabled && manager.CanSelect(interactor, interactable))
            manager.SelectEnter(interactor, interactable);
    }

    private void SalvarEstadoOriginalSeNecessario(XRGrabInteractable item)
    {
        if (item == null || estadosOriginais.ContainsKey(item))
            return;

        var estado = new EstadoOriginalItem(item);
        estadosOriginais.Add(item, estado);

        var escalaComp = item.GetComponent<EscalaOriginalItem>();
        if (escalaComp == null)
            escalaComp = item.gameObject.AddComponent<EscalaOriginalItem>();

        Vector3 escalaOriginalMundo = ObterEscalaBaseLimpaParaInventario(item, estado);
        if (EscalaValida(escalaOriginalMundo))
            escalaComp.DefinirEscalaOriginal(escalaOriginalMundo);

        var itemEscalavel = item.GetComponent<ItemInventarioEscalavel>();
        if (itemEscalavel != null && EscalaValida(escalaOriginalMundo))
            itemEscalavel.ForcarEscalaOriginalMundo(escalaOriginalMundo);
    }

    private static void AtualizarRenderersAtivosNoEstadoOriginal(XRGrabInteractable item, EstadoOriginalItem estado)
    {
        if (item == null || estado == null)
            return;

        Renderer[] atuais = item.GetComponentsInChildren<Renderer>(true);
        EstadoRenderer[] renderersAtualizados = new EstadoRenderer[atuais.Length];

        for (int i = 0; i < atuais.Length; i++)
        {
            Renderer renderer = atuais[i];
            if (renderer == null)
                continue;

            bool estavaAtivo = renderer.enabled && renderer.gameObject.activeInHierarchy;
            for (int j = 0; j < estado.Renderers.Length; j++)
            {
                if (estado.Renderers[j].Renderer != renderer)
                    continue;

                // Mantém o estado original ativo se outro fluxo já o ocultou,
                // mas incorpora renderers ativados após a captura inicial.
                estavaAtivo |= estado.Renderers[j].Enabled;
                break;
            }

            renderersAtualizados[i] = new EstadoRenderer(renderer, estavaAtivo);
        }

        estado.Renderers = renderersAtualizados;
    }

    private void SalvarEstadoOriginalSeItem(Transform itemTransform)
    {
        if (itemTransform == null)
            return;

        var item = itemTransform.GetComponent<XRGrabInteractable>();
        if (item != null)
            SalvarEstadoOriginalSeNecessario(item);
    }

    private static string ObterNomeItem(XRGrabInteractable item)
    {
        if (item == null)
            return string.Empty;

        var dados = item.GetComponent<ItemInventarioDados>();
        if (dados != null && !string.IsNullOrWhiteSpace(dados.NomeItem))
            return LimparNomeItem(dados.NomeItem);

        return ObterNomeLimpo(item.transform);
    }

    private static string ObterNomeLimpo(Transform item)
    {
        return item == null ? string.Empty : LimparNomeItem(item.name);
    }

    public static string LimparNomeItem(string nome)
    {
        return string.IsNullOrEmpty(nome) ? string.Empty : nome.Replace("(Clone)", string.Empty).Trim();
    }

    public List<XRGrabInteractable> ObterItensParaSave()
    {
        RemoverItensNulosDaPilha();
        return new List<XRGrabInteractable>(pilhaItens);
    }

    public int ObterQuantidadeRealParaSave()
    {
        RemoverItensNulosDaPilha();
        return pilhaItens.Count;
    }

    public XRGrabInteractable ObterItemRepresentanteParaSave()
    {
        RemoverItensNulosDaPilha();
        return TopoDaPilha();
    }

    public bool PossuiItem()
    {
        RemoverItensNulosDaPilha();
        return pilhaItens.Count > 0;
    }

    public bool PodeRetirarItemParaEquipamento(XRGrabInteractable item)
    {
        RemoverItensNulosDaPilha();
        return item != null && itemGuardado == item && TopoDaPilha() == item;
    }

    public bool RetirarItemParaEquipamento(XRGrabInteractable item) => RetirarTopoParaMundo(item, false);

    internal bool RetirarTopoParaMundo(XRGrabInteractable item, bool aguardarXR)
    {
        if (!PodeRetirarItemParaEquipamento(item))
            return false;

        RemoverFiltroDoItemGuardado();
        LiberarSelecaoSocketSemEvento(item);
        pilhaItens.RemoveAt(pilhaItens.Count - 1);

        bool podeAtualizarEfeitos = inventarioAberto && visivelNaRolagem && gameObject.activeInHierarchy && enabled;
        if (podeAtualizarEfeitos)
            TocarSom(somRetirarItem);

        itemGuardado = null;
        RestaurarItemParaMundo(item, aguardarXR);
        AtualizarContadorTMP();

        if (pilhaItens.Count == 0)
        {
            nomeItemAtual = string.Empty;
            return true;
        }

        PromoverNovoTopoAposRetirada();
        return true;
    }

    public int ObterQuantidadeAtual()
    {
        return ObterQuantidadeRealParaSave();
    }

    public ItemInventarioDados ObterItemRepresentante()
    {
        XRGrabInteractable item = ObterItemRepresentanteParaSave();
        return item != null ? item.GetComponent<ItemInventarioDados>() : null;
    }

    internal System.Action CapturarRecuperacaoCarga()
    {
        var itens = new List<XRGrabInteractable>(pilhaItens);
        var originais = new Dictionary<XRGrabInteractable, EstadoOriginalItem>(estadosOriginais);
        var escalas = new Dictionary<XRGrabInteractable, Vector3>(escalasVisuaisInventario);
        var restaurados = new HashSet<XRGrabInteractable>(itensRestauradosDoSave);
        bool aberto = inventarioAberto, visivel = visivelNaRolagem;
        return () =>
        {
            StopAllCoroutines(); rotinaRecalculoEscalaQuandoVisivel = null;
            LimparItensSalvosDoSlot(false, true);
            inventarioAberto = aberto; visivelNaRolagem = visivel;
            for (int i = 0; i < itens.Count; i++)
                if (itens[i] == null || !RestaurarItemSalvoNoSlot(itens[i], i < itens.Count - 1))
                    throw new System.InvalidOperationException("Nao foi possivel recuperar as mesmas instancias do slot.");
            estadosOriginais.Clear();
            foreach (var par in originais) estadosOriginais.Add(par.Key, par.Value);
            escalasVisuaisInventario.Clear();
            foreach (var par in escalas) escalasVisuaisInventario.Add(par.Key, par.Value);
            itensRestauradosDoSave.Clear(); itensRestauradosDoSave.UnionWith(restaurados);
            AtualizarContadorTMP(); AtualizarVisibilidadeVisual();
            TentarSelecionarTopoNoSocket();
        };
    }

    // Reserva reversivel: a destruicao pertence a confirmacao da entrega.
    internal bool ReservarUnidadeParaConsumo(out XRGrabInteractable reservado)
    {
        reservado = TopoDaPilha();
        if (reservado == null) return false;
        RemoverFiltroDoItemGuardado();
        LiberarSelecaoSocketSemEvento(reservado);
        pilhaItens.RemoveAt(pilhaItens.Count - 1);
        itensRestauradosDoSave.Remove(reservado);
        itensComEscalaVisualPendente.Remove(reservado);
        escalasVisuaisInventario.Remove(reservado);
        estadosOriginais.Remove(reservado);
        reservado.selectFilters.Remove(this);
        itemGuardado = null;
        reservado.gameObject.SetActive(false);
        if (pilhaItens.Count > 0) PromoverNovoTopoAposRetirada();
        else nomeItemAtual = string.Empty;
        AtualizarContadorTMP(); AtualizarVisibilidadeVisual();
        return true;
    }

    public bool ConsumirUmaUnidade(out ItemInventarioDados itemConsumido)
    {
        itemConsumido = null;
        RemoverItensNulosDaPilha();

        XRGrabInteractable consumido = TopoDaPilha();
        if (consumido == null)
        {
            AtualizarContadorTMP();
            AtualizarVisibilidadeVisual();
            return false;
        }

        itemConsumido = consumido.GetComponent<ItemInventarioDados>();
        RemoverFiltroDoItemGuardado();

        pilhaItens.RemoveAt(pilhaItens.Count - 1);
        itensRestauradosDoSave.Remove(consumido);
        itensComEscalaVisualPendente.Remove(consumido);
        escalasVisuaisInventario.Remove(consumido);
        estadosOriginais.Remove(consumido);
        consumido.selectFilters.Remove(this);

        if (itemGuardado == consumido)
            itemGuardado = null;

        consumido.GetComponent<ItemPersistente>()?.RegistrarConsumoPermanente();
        Destroy(consumido.gameObject);

        if (pilhaItens.Count == 0)
        {
            nomeItemAtual = string.Empty;
            ignorarProximoExited = false;
            AtualizarContadorTMP();
            AtualizarVisibilidadeVisual();
            Physics.SyncTransforms();
            return true;
        }

        PromoverNovoTopoAposRetirada();
        nomeItemAtual = ObterNomeItem(TopoDaPilha());
        AtualizarContadorTMP();
        AtualizarVisibilidadeVisual();
        Physics.SyncTransforms();
        return true;
    }

    public void LimparItensSalvosDoSlot(bool destruirItens)
    {
        LimparItensSalvosDoSlot(destruirItens, false);
    }

    internal void LimparItensSalvosDoSlot(bool destruirItens, bool preservarEstadoParaCarga)
    {
        RemoverFiltroDoItemGuardado();

        for (int i = pilhaItens.Count - 1; i >= 0; i--)
        {
            XRGrabInteractable item = pilhaItens[i];
            if (item == null)
                continue;

            item.selectFilters.Remove(this);

            if (destruirItens)
                Destroy(item.gameObject);
            else if (!preservarEstadoParaCarga)
                RestaurarItemParaMundo(item);
        }

        pilhaItens.Clear();
        estadosOriginais.Clear();
        itensRestauradosDoSave.Clear();
        itensComEscalaVisualPendente.Clear();
        escalasVisuaisInventario.Clear();
        itemGuardado = null;
        nomeItemAtual = string.Empty;
        ignorarProximoExited = false;
        AtualizarContadorTMP();
        AtualizarVisibilidadeVisual();
    }

    // Somente leitura: usa as mesmas regras de capacidade e nome da restauracao.
    public bool ValidarEntradaSave(XRGrabInteractable item, int quantidade, bool substituir)
    {
        if (item == null || quantidade < 1 || quantidade > limiteStack) return false;
        if (substituir) return true;
        return pilhaItens.Count + quantidade <= limiteStack &&
            (pilhaItens.Count == 0 || string.IsNullOrWhiteSpace(nomeItemAtual) ||
             string.Equals(nomeItemAtual, ObterNomeItem(item)));
    }

    internal bool PodeReceberTroca(XRGrabInteractable anterior, XRGrabInteractable saindo)
    {
        if (anterior == null || pilhaItens.Contains(anterior)) return false;
        int restantes = pilhaItens.Count - (saindo != null && TopoDaPilha() == saindo ? 1 : 0);
        return restantes < limiteStack && (restantes == 0 ||
            string.IsNullOrWhiteSpace(nomeItemAtual) || nomeItemAtual == ObterNomeItem(anterior));
    }

    public bool RestaurarItemSalvoNoSlot(XRGrabInteractable item, bool esconderNaPilha)
    {
        if (item == null || pilhaItens.Count >= limiteStack)
            return false;

        string nomeItem = ObterNomeItem(item);
        if (pilhaItens.Count > 0 &&
            !string.IsNullOrWhiteSpace(nomeItemAtual) &&
            !string.Equals(nomeItemAtual, nomeItem))
        {
            return false;
        }

        // A troca ocorre antes do LateUpdate. Capture a malha solta visivel
        // e deixe o slot controlar a visibilidade a partir deste ponto.
        item.GetComponent<VisualArmaduraVestida>()?.PrepararVisualSolto();
        SalvarEstadoOriginalSeNecessario(item);
        itensRestauradosDoSave.Add(item);
        escalasVisuaisInventario.Remove(item);

        DesarmarRespawnItemColetado(item);
        MarcarItemAceitoPeloSlot(item, esconderNaPilha, "restauracao save");
        pilhaItens.Add(item);
        nomeItemAtual = nomeItem;

        if (esconderNaPilha)
        {
            ReaplicarEscalaBaseRestauradaDoSave(item, estadosOriginais[item]);
            EsconderItemNaPilha(item);
        }
        else
        {
            if (itemGuardado != null && itemGuardado != item)
            {
                RemoverFiltroDoItemGuardado();
                EsconderItemNaPilha(itemGuardado);
            }

            AplicarVisualNoSlot(item);
            RegistrarFiltroNoItemGuardado();
        }

        AtualizarContadorTMP();
        AtualizarVisibilidadeVisual();
        return true;
    }

    private static void DesarmarRespawnItemColetado(XRGrabInteractable item)
    {
        if (item == null)
            return;

        Respawnitem[] respawns = item.GetComponentsInChildren<Respawnitem>(true);
        for (int i = 0; i < respawns.Length; i++)
        {
            if (respawns[i] != null)
                respawns[i].DesarmarComoItemColetado();
        }
    }

    public void FinalizarRestauracaoDoSave()
    {
        RemoverItensNulosDaPilha();

        if (pilhaItens.Count == 0)
        {
            RemoverFiltroDoItemGuardado();
            itemGuardado = null;
            nomeItemAtual = string.Empty;
            AtualizarContadorTMP();
            AtualizarVisibilidadeVisual();
            return;
        }

        XRGrabInteractable topo = TopoDaPilha();
        if (topo == null)
        {
            AtualizarContadorTMP();
            AtualizarVisibilidadeVisual();
            return;
        }

        atualizandoTopo = true;
        operacaoInternaSocket = true;

        try
        {
            if (itemGuardado != topo)
                RemoverFiltroDoItemGuardado();

            for (int i = 0; i < pilhaItens.Count - 1; i++)
            {
                XRGrabInteractable item = pilhaItens[i];
                if (item != null && item != topo)
                    EsconderItemNaPilha(item);
            }

            AplicarVisualNoSlot(topo);
            SelecionarTopoNoSocket(topo);
            RegistrarFiltroNoItemGuardado();
            nomeItemAtual = ObterNomeItem(topo);
        }
        finally
        {
            operacaoInternaSocket = false;
            atualizandoTopo = false;
        }

        AtualizarContadorTMP();
        AtualizarVisibilidadeVisual();
    }

    public void ForcarRecalculoVisualAposLoad()
    {
        RemoverItensNulosDaPilha();

        if (pilhaItens.Count == 0)
        {
            RemoverFiltroDoItemGuardado();
            itemGuardado = null;
            nomeItemAtual = string.Empty;
            AtualizarContadorTMP();
            AtualizarVisibilidadeVisual();
            return;
        }

        XRGrabInteractable topo = TopoDaPilha();
        if (topo == null)
        {
            AtualizarContadorTMP();
            AtualizarVisibilidadeVisual();
            return;
        }

        atualizandoTopo = true;
        operacaoInternaSocket = true;

        try
        {
            if (itemGuardado != topo)
                RemoverFiltroDoItemGuardado();

            for (int i = 0; i < pilhaItens.Count; i++)
            {
                XRGrabInteractable item = pilhaItens[i];
                if (item == null)
                    continue;

                escalasVisuaisInventario.Remove(item);
                MarcarEscalaVisualPendente(item);

                if (item != topo)
                {
                    EsconderItemNaPilha(item);
                }
            }

            itensRestauradosDoSave.Add(topo);
            MarcarEscalaVisualPendente(topo);
            AplicarVisualNoSlot(topo, true);
            SelecionarTopoNoSocket(topo);
            RegistrarFiltroNoItemGuardado();
            nomeItemAtual = ObterNomeItem(topo);
        }
        finally
        {
            operacaoInternaSocket = false;
            atualizandoTopo = false;
        }

        AtualizarContadorTMP();
        AtualizarVisibilidadeVisual();
        Physics.SyncTransforms();
    }

    private void RemoverItensNulosDaPilha()
    {
        for (int i = pilhaItens.Count - 1; i >= 0; i--)
        {
            if (pilhaItens[i] == null)
                pilhaItens.RemoveAt(i);
        }
    }

    // --- ENCAIXE --------------------------------------------------------------

    private void OnItemEncaixado(SelectEnterEventArgs args)
    {
        if (operacaoInternaSocket)
            return;

        if (!inventarioAberto || !visivelNaRolagem)
            return;

        var item = args.interactableObject.transform.GetComponent<XRGrabInteractable>();
        if (item == null)
            return;

        if (!PodeAceitarItemNoSlot(item, "selectEntered"))
        {
            RejeitarSelecaoDoSocket(item, "item pertence a outro slot");
            return;
        }

        if (pilhaItens.Count > 0)
        {
            if (pilhaItens.Contains(item))
            {
                itemGuardado = item;
                ReancorarItemAtualNoSlot();
                AtualizarContadorTMP();
                AtualizarVisibilidadeVisual();
                return;
            }

            if (!TentarEmpilharItemExtra(item))
                RejeitarSelecaoDoSocket(item, "item recusado pela pilha");

            return;
        }

        SalvarEstadoOriginalSeNecessario(item);
        AtualizarRenderersAtivosNoEstadoOriginal(item, estadosOriginais[item]);
        MarcarItemAceitoPeloSlot(item, false, "primeiro item do slot");

        pilhaItens.Add(item);
        InvalidarEscalaVisualParaRecalculo(item);
        nomeItemAtual = ObterNomeItem(item);

        AplicarVisualNoSlot(item, true);
        RegistrarFiltroNoItemGuardado();
        AtualizarContadorTMP();
        TocarSom(somAdicionarItem);
    }

    private void PosicionarItemNoPontoDoSlot(Transform item)
    {
        Transform ponto = ObterPontoEncaixe();

        if (ponto != null)
        {
            item.SetPositionAndRotation(ponto.position, ponto.rotation);
            return;
        }

        item.SetPositionAndRotation(transform.position, transform.rotation);
    }

    private Transform ObterPontoEncaixe()
    {
        if (pontoEncaixe != null)
            return pontoEncaixe;

        if (socketInteractor != null && socketInteractor.attachTransform != null)
            return socketInteractor.attachTransform;

        return transform;
    }

    private void ParentarItemNoSlot(XRGrabInteractable item)
    {
        if (item == null)
            return;

        // Os slots vivem dentro de uma hierarquia de UI com escala nao uniforme.
        // Tornar o item filho dela deforma meshes (por exemplo, a madeira) e faz
        // a conversao de escala por lossyScale perder precisao. Mantenha o item
        // na raiz da cena; LateUpdate e PosicionarItemNoPontoDoSlot continuam
        // alinhando sua posicao/rotacao ao encaixe sem herdar a escala da UI.
        item.transform.SetParent(null, true);
    }

    // --- RETIRADA -------------------------------------------------------------

    private void OnItemRetirado(SelectExitEventArgs args)
    {
        // Fechar o inventario desativa temporariamente o XRSocketInteractor.
        // Essa saida tecnica nao representa uma retirada feita pelo jogador.
        if (operacaoInternaSocket || args.isCanceled || !inventarioAberto)
            return;

        if (ignorarProximoExited)
        {
            ignorarProximoExited = false;
            return;
        }

        if (itemGuardado == null)
            return;

        var item = itemGuardado.transform;
        if (item == null)
            return;

        if (args.interactableObject == null || args.interactableObject.transform != item)
            return;

        XRGrabInteractable itemRemovido = itemGuardado;
        if (TopoDaPilha() != itemRemovido)
            return;

        RemoverFiltroDoItemGuardado();

        pilhaItens.RemoveAt(pilhaItens.Count - 1);

        bool podeAtualizarEfeitos = inventarioAberto && visivelNaRolagem && gameObject.activeInHierarchy && enabled;
        if (podeAtualizarEfeitos)
            TocarSom(somRetirarItem);

        itemGuardado = null;
        RestaurarItemParaMundo(itemRemovido);
        AtualizarContadorTMP();

        if (pilhaItens.Count == 0)
        {
            nomeItemAtual = string.Empty;
            return;
        }

        PromoverNovoTopoAposRetirada();
    }

    private void AoItemGuardadoSelecionadoPorInteractorExterno(SelectEnterEventArgs args)
    {
        if (operacaoInternaSocket || atualizandoTopo || itemGuardado == null)
            return;

        if (!inventarioAberto || !visivelNaRolagem)
            return;

        if (args == null || args.interactableObject == null || args.interactorObject == null)
            return;

        if (args.interactableObject.transform != itemGuardado.transform)
            return;

        if (EhSocketDoSlot(args.interactorObject) || EhOutroSocket(args.interactorObject))
            return;

        RetirarItemGuardadoParaInteractorExterno(itemGuardado);
    }

    private void AoSlotSelecionadoParaRetirada(SelectEnterEventArgs args)
    {
        if (args == null)
            return;

        TentarRetirarItemPeloSlot(args.interactorObject);
    }

    private void TentarRetirarItemPeloSlot(IXRSelectInteractor interactor)
    {
        if (!PodeRetirarItemPeloSlot(interactor))
            return;

        XRGrabInteractable itemRemovido = itemGuardado;
        XRInteractionManager manager = ObterInteractionManagerParaRetirada(interactor);
        if (itemRemovido == null || manager == null)
            return;

        IXRSelectInteractable slotInteractable = interactableRetiradaPorSlot;
        if (slotInteractable != null && interactor.IsSelecting(slotInteractable))
            manager.SelectExit(interactor, slotInteractable);

        RetirarItemGuardadoParaInteractorExterno(itemRemovido);

        if (itemRemovido == null ||
            pilhaItens.Contains(itemRemovido) ||
            !itemRemovido.gameObject.activeInHierarchy ||
            !itemRemovido.enabled)
        {
            return;
        }

        MonoBehaviour interactorBehaviour = interactor as MonoBehaviour;
        if (!manager.isActiveAndEnabled || interactorBehaviour == null || !interactorBehaviour.isActiveAndEnabled ||
            !manager.CanSelect(interactor, (IXRSelectInteractable)itemRemovido))
            return;

        manager.SelectEnter(interactor, (IXRSelectInteractable)itemRemovido);
    }

    private bool PodeRetirarItemPeloSlot(IXRSelectInteractor interactor)
    {
        return permitirRetiradaPorLaserNoSlot &&
               inventarioAberto &&
               visivelNaRolagem &&
               !operacaoInternaSocket &&
               !atualizandoTopo &&
               itemGuardado != null &&
               TopoDaPilha() == itemGuardado &&
               interactor != null &&
               !EhSocketDoSlot(interactor) &&
               !EhOutroSocket(interactor);
    }

    private XRInteractionManager ObterInteractionManagerParaRetirada(IXRSelectInteractor interactor)
    {
        if (interactableRetiradaPorSlot != null && interactableRetiradaPorSlot.interactionManager != null)
            return interactableRetiradaPorSlot.interactionManager;

        if (socketInteractor != null && socketInteractor.interactionManager != null)
            return socketInteractor.interactionManager;

        return interactor is XRBaseInteractor baseInteractor ? baseInteractor.interactionManager : null;
    }

    private void RetirarItemGuardadoParaInteractorExterno(XRGrabInteractable itemRemovido)
    {
        if (itemRemovido == null || TopoDaPilha() != itemRemovido)
            return;

        RemoverFiltroDoItemGuardado();
        LiberarSelecaoSocketSemEvento(itemRemovido);

        pilhaItens.RemoveAt(pilhaItens.Count - 1);

        bool podeAtualizarEfeitos = inventarioAberto && visivelNaRolagem && gameObject.activeInHierarchy && enabled;
        if (podeAtualizarEfeitos)
            TocarSom(somRetirarItem);

        itemGuardado = null;
        RestaurarItemParaMundo(itemRemovido);
        AtualizarContadorTMP();

        if (pilhaItens.Count == 0)
        {
            nomeItemAtual = string.Empty;
            return;
        }

        PromoverNovoTopoAposRetirada();
    }

    private void LiberarSelecaoSocketSemEvento(XRGrabInteractable item)
    {
        if (socketInteractor == null || item == null || socketInteractor.interactionManager == null)
            return;

        if (!socketInteractor.IsSelecting(item))
            return;

        bool operacaoAnterior = operacaoInternaSocket;
        operacaoInternaSocket = true;

        try
        {
            socketInteractor.interactionManager.SelectExit(
                (IXRSelectInteractor)socketInteractor,
                (IXRSelectInteractable)item
            );
        }
        finally
        {
            operacaoInternaSocket = operacaoAnterior;
        }
    }

    private void PromoverNovoTopoAposRetirada()
    {
        XRGrabInteractable novoTopo = TopoDaPilha();
        if (novoTopo == null)
            return;

        atualizandoTopo = true;
        operacaoInternaSocket = true;

        try
        {
            InvalidarEscalaVisualParaRecalculo(novoTopo);
            AplicarVisualNoSlot(novoTopo, true);
            SelecionarTopoNoSocket(novoTopo);
            RegistrarFiltroNoItemGuardado();
            AtualizarContadorTMP();
        }
        finally
        {
            operacaoInternaSocket = false;
            atualizandoTopo = false;
        }
    }

    private void LiberarItem(Transform item)
    {
        var grab = item != null ? item.GetComponent<XRGrabInteractable>() : null;
        if (grab != null)
            RestaurarItemParaMundo(grab);
    }

    // --- ESCALA ---------------------------------------------------------------

    private void ReaplicarEscalaBaseRestauradaDoSave(XRGrabInteractable item, EstadoOriginalItem estado)
    {
        if (item == null || estado == null)
            return;

        var escalaComp = item.GetComponent<EscalaOriginalItem>();
        if (escalaComp == null)
            escalaComp = item.gameObject.AddComponent<EscalaOriginalItem>();

        Vector3 escalaOriginalMundo = ObterEscalaBaseLimpaParaInventario(item, estado);

        if (!EscalaValida(escalaOriginalMundo))
            return;

        escalaComp.DefinirEscalaOriginal(escalaOriginalMundo);
        escalaComp.LimparTravaDoSlot(this);

        var itemEscalavel = item.GetComponent<ItemInventarioEscalavel>();
        if (itemEscalavel != null)
            itemEscalavel.ForcarEscalaOriginalMundo(escalaOriginalMundo);

        Vector3 escalaLocalOriginal = ConverterEscalaMundoParaLocal(escalaOriginalMundo, item.transform.parent);
        item.transform.localScale = escalaLocalOriginal;
        item.SetTargetLocalScale(escalaLocalOriginal);
        Physics.SyncTransforms();
    }

    private void RegistrarEscalaVisualInventario(XRGrabInteractable item)
    {
        if (item == null || !EscalaValida(item.transform.localScale))
            return;

        // A escala calculada pertence somente a esta instância neste slot.
        escalasVisuaisInventario[item] = item.transform.lossyScale;
    }

    private static void RegistrarFatorCanonicoDeEscala(string chave, float fator)
    {
        if (string.IsNullOrWhiteSpace(chave) || !ValorFinito(fator) || fator <= 0f || fator > 1f)
            return;

        bool mudou = !fatoresCanonicosPorTipo.TryGetValue(chave, out float fatorAtual) || fator < fatorAtual - 0.00001f;
        if (!mudou)
            return;

        fatoresCanonicosPorTipo[chave] = fator;
        if (atualizandoFatoresCanonicos)
            return;

        atualizandoFatoresCanonicos = true;
        try
        {
            // Cada rodada aplica o menor fator conhecido a todas as instancias
            // ativas do tipo. Uma instancia excepcional pode exigir outra
            // reducao, por isso repetimos ate o fator comum estabilizar.
            for (int rodada = 0; rodada < 100; rodada++)
            {
                float fatorAntesDaRodada = fatoresCanonicosPorTipo[chave];
                for (int i = slotsAtivosParaEscala.Count - 1; i >= 0; i--)
                {
                    SlotInventario slot = slotsAtivosParaEscala[i];
                    if (slot == null)
                    {
                        slotsAtivosParaEscala.RemoveAt(i);
                        continue;
                    }

                    slot.AplicarFatorCanonicoNaPilha(chave);
                }

                if (fatoresCanonicosPorTipo[chave] >= fatorAntesDaRodada - 0.00001f)
                    break;
            }
        }
        finally
        {
            atualizandoFatoresCanonicos = false;
        }
    }

    private void AplicarFatorCanonicoNaPilha(string chave)
    {
        if (string.IsNullOrEmpty(chave) || pilhaItens.Count == 0)
            return;

        bool alterouVisual = false;
        for (int i = 0; i < pilhaItens.Count; i++)
        {
            XRGrabInteractable item = pilhaItens[i];
            if (item == null || !string.Equals(CriarChaveEscalaVisual(item), chave, System.StringComparison.Ordinal))
                continue;

            if (!estadosOriginais.TryGetValue(item, out EstadoOriginalItem estado))
                continue;

            item.gameObject.SetActive(true);
            AtivarRenderersOriginaisDoItem(item, estado);
            ParentarItemNoSlot(item);
            ReaplicarEscalaBaseRestauradaDoSave(item, estado);
            PosicionarItemNoPontoDoSlot(item.transform);
            PrepararEscalaParaSlot(item.transform, estado);

            if (AjustarEscalaVisualFinalNoSlot(item.transform, estado))
            {
                RegistrarEscalaVisualInventario(item);
                itensComEscalaVisualPendente.Remove(item);
                itensRestauradosDoSave.Remove(item);
            }
            else
            {
                MarcarEscalaVisualPendente(item);
            }

            alterouVisual = true;
        }

        if (alterouVisual)
            AtualizarVisibilidadeVisual();
    }

    private void InvalidarEscalaVisualParaRecalculo(XRGrabInteractable item)
    {
        if (item == null)
            return;

        escalasVisuaisInventario.Remove(item);
        itensComEscalaVisualPendente.Add(item);

        var escalaComp = item.GetComponent<EscalaOriginalItem>();
        if (escalaComp != null && escalaComp.inicializado)
            escalaComp.LimparTravaDoSlot(this);
    }

    private bool TentarAplicarEscalaVisualInventario(XRGrabInteractable item, EstadoOriginalItem estado)
    {
        if (item == null || estado == null || itensRestauradosDoSave.Contains(item))
            return false;

        string chave = CriarChaveEscalaVisual(item);
        if (string.IsNullOrEmpty(chave) || !fatoresCanonicosPorTipo.ContainsKey(chave))
            return false;

        ReaplicarEscalaBaseRestauradaDoSave(item, estado);
        GarantirEscalaOriginal(item.transform);
        PosicionarItemNoPontoDoSlot(item.transform);
        PrepararEscalaParaSlot(item.transform, estado);

        if (!AjustarEscalaVisualFinalNoSlot(item.transform, estado))
            return false;

        RegistrarEscalaVisualInventario(item);
        itensComEscalaVisualPendente.Remove(item);
        itensRestauradosDoSave.Remove(item);
        return true;
    }

    private bool EscalaVisualAtualCabeNoSlot(XRGrabInteractable item)
    {
        if (item == null || !TryObterBoundsVisualPermitido(out Bounds boundsPermitido))
            return false;

        ItemInventarioEscalavel itemEscalavel = item.GetComponent<ItemInventarioEscalavel>();
        if (itemEscalavel == null)
            itemEscalavel = item.gameObject.AddComponent<ItemInventarioEscalavel>();

        return itemEscalavel.EscalaVisualAtualCabeNoSlot(transform, boundsPermitido);
    }

    private static string LimparNomeItemParaEscala(string nome)
    {
        string limpo = LimparNomeItem(nome);
        if (string.IsNullOrEmpty(limpo))
            return string.Empty;

        int abreParenteses = limpo.LastIndexOf('(');
        int fechaParenteses = limpo.EndsWith(")") ? limpo.Length - 1 : -1;

        if (abreParenteses > 0 && fechaParenteses > abreParenteses)
        {
            string conteudo = limpo.Substring(abreParenteses + 1, fechaParenteses - abreParenteses - 1).Trim();
            if (EhNumeroInteiroPositivo(conteudo))
                limpo = limpo.Substring(0, abreParenteses).Trim();
        }

        return limpo;
    }

    private static string CriarChaveEscalaVisual(XRGrabInteractable item)
    {
        if (item == null)
            return string.Empty;

        ItemInventarioDados dados = item.GetComponent<ItemInventarioDados>();
        // A escala compartilhada deve seguir a identidade usada pela pilha,
        // inclusive quando variantes de prefab representam o mesmo recurso.
        if (dados != null && !string.IsNullOrWhiteSpace(dados.NomeItem))
            return "tipo:" + LimparNomeItemParaEscala(dados.NomeItem);

        ItemPersistente persistente = item.GetComponent<ItemPersistente>();
        if (persistente != null && !string.IsNullOrWhiteSpace(persistente.ObterNomeItem()))
            return "tipo:" + LimparNomeItemParaEscala(persistente.ObterNomeItem());

        if (persistente != null && !string.IsNullOrWhiteSpace(persistente.ObterTipoItemId()))
            return "tipo:" + LimparNomeItemParaEscala(persistente.ObterTipoItemId());

        if (dados != null && dados.PrefabParaStack != null)
            return "tipo:" + LimparNomeItemParaEscala(dados.PrefabParaStack.name);

        if (persistente != null && persistente.PrefabReferencia != null)
            return "tipo:" + LimparNomeItemParaEscala(persistente.PrefabReferencia.name);

        return "tipo:" + LimparNomeItemParaEscala(item.name);
    }

    private static bool EhNumeroInteiroPositivo(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return false;

        for (int i = 0; i < texto.Length; i++)
        {
            if (!char.IsDigit(texto[i]))
                return false;
        }

        return true;
    }

    private static void AplicarEscalaLocalNoItem(XRGrabInteractable item, Vector3 escalaLocal)
    {
        if (item == null || !EscalaValida(escalaLocal))
            return;

        item.transform.localScale = escalaLocal;
        item.SetTargetLocalScale(escalaLocal);
        Physics.SyncTransforms();
    }

    private void LimparEscalaVisualInventario(XRGrabInteractable item)
    {
        if (item == null)
            return;

        itensRestauradosDoSave.Remove(item);
        itensComEscalaVisualPendente.Remove(item);
        escalasVisuaisInventario.Remove(item);
    }

    private void GarantirEscalaOriginal(Transform item)
    {
        if (item == null)
            return;

        var comp = item.GetComponent<EscalaOriginalItem>();
        if (comp != null && comp.inicializado && EscalaValida(comp.escalaOriginal))
            return;

        if (!item.gameObject.activeInHierarchy || !EscalaValida(item.lossyScale))
            return;

        if (comp == null)
        {
            comp = item.gameObject.AddComponent<EscalaOriginalItem>();
            comp.DefinirEscalaOriginal(item.lossyScale);
            return;
        }

        if (!comp.inicializado || !EscalaValida(comp.escalaOriginal))
        {
            comp.DefinirEscalaOriginal(item.lossyScale);
        }
    }

    private bool AjustarEscalaVisualFinalNoSlot(Transform item, EstadoOriginalItem estado)
    {
        if (item == null)
            return false;

        var itemEscalavel = item.GetComponent<ItemInventarioEscalavel>();
        if (itemEscalavel == null)
            itemEscalavel = item.gameObject.AddComponent<ItemInventarioEscalavel>();

        if (!TryObterBoundsVisualPermitido(out Bounds boundsPermitido))
            return false;

        XRGrabInteractable grab = item.GetComponent<XRGrabInteractable>();
        Vector3 escalaOriginal = ObterEscalaBaseLimpaParaInventario(grab, estado);
        if (EscalaValida(escalaOriginal))
            itemEscalavel.ForcarEscalaOriginalMundo(escalaOriginal);

        string chave = CriarChaveEscalaVisual(grab);
        float fatorMaximo = !string.IsNullOrEmpty(chave) &&
                            fatoresCanonicosPorTipo.TryGetValue(chave, out float fatorCanonico)
            ? fatorCanonico
            : 1f;

        if (!itemEscalavel.AjustarRenderersParaSlotVisual(
                transform,
                boundsPermitido,
                escalaOriginal,
                fatorMaximo,
                out float fatorAprovado))
            return false;

        if (!string.IsNullOrEmpty(chave))
            RegistrarFatorCanonicoDeEscala(chave, fatorAprovado);

        return true;
    }

    private bool TryObterBoundsVisualPermitido(out Bounds boundsPermitido)
    {
        float margem = Mathf.Clamp(margemDeSeguranca, 0.01f, 1f);
        BoxCollider slotCollider = GetComponent<BoxCollider>();

        Vector3 centro = slotCollider != null ? slotCollider.center : Vector3.zero;
        Vector3 tamanho = slotCollider != null ? slotCollider.size : Vector3.one;

        if (!VetorFinito(centro) || !TamanhoValido(tamanho))
        {
            boundsPermitido = default;
            return false;
        }

        if (TamanhoVisualConfiguradoValido())
        {
            tamanho = tamanhoVisualMaximoSlot;
        }
        else if (TryObterBoundsDoVisualSlot(out Bounds boundsVisual))
        {
            centro = new Vector3(boundsVisual.center.x, boundsVisual.center.y, centro.z);

            if (slotCollider != null)
            {
                tamanho = new Vector3(
                    Mathf.Min(tamanho.x, boundsVisual.size.x),
                    Mathf.Min(tamanho.y, boundsVisual.size.y),
                    tamanho.z);
            }
            else
            {
                tamanho = new Vector3(boundsVisual.size.x, boundsVisual.size.y, Mathf.Max(boundsVisual.size.z, 0.01f));
            }
        }

        tamanho *= margem;
        if (!VetorFinito(centro) || !TamanhoValido(tamanho))
        {
            boundsPermitido = default;
            return false;
        }

        boundsPermitido = new Bounds(centro, tamanho);
        return true;
    }

    private bool TryObterBoundsDoVisualSlot(out Bounds boundsVisual)
    {
        boundsVisual = default;
        if (visualSlot == null)
            return false;

        RectTransform rect = visualSlot.transform as RectTransform;
        if (rect == null)
            return false;

        Vector3[] cantos = new Vector3[4];
        rect.GetWorldCorners(cantos);

        bool iniciou = false;
        for (int i = 0; i < cantos.Length; i++)
        {
            if (!VetorFinito(cantos[i]))
                continue;

            Vector3 pontoLocal = transform.InverseTransformPoint(cantos[i]);
            if (!VetorFinito(pontoLocal))
                continue;

            if (!iniciou)
            {
                boundsVisual = new Bounds(pontoLocal, Vector3.zero);
                iniciou = true;
            }
            else
            {
                boundsVisual.Encapsulate(pontoLocal);
            }
        }

        return iniciou &&
               VetorFinito(boundsVisual.center) &&
               TamanhoValido(new Vector3(boundsVisual.size.x, boundsVisual.size.y, 0.01f));
    }

    private bool TamanhoVisualConfiguradoValido()
    {
        return VetorFinito(tamanhoVisualMaximoSlot) &&
               tamanhoVisualMaximoSlot.x > 0f &&
               tamanhoVisualMaximoSlot.y > 0f &&
               tamanhoVisualMaximoSlot.z > 0f;
    }

    private static bool TamanhoValido(Vector3 tamanho)
    {
        return VetorFinito(tamanho) && tamanho.x > 0f && tamanho.y > 0f && tamanho.z > 0f;
    }

    private void PrepararEscalaParaSlot(Transform item, EstadoOriginalItem estado)
    {
        if (item == null || estado == null)
            return;

        var escalaComp = item.GetComponent<EscalaOriginalItem>();
        if (escalaComp == null)
            escalaComp = item.gameObject.AddComponent<EscalaOriginalItem>();

        var itemEscalavel = item.GetComponent<ItemInventarioEscalavel>();
        Vector3 escalaOriginalMundo = ObterEscalaBaseLimpaParaInventario(
            item.GetComponent<XRGrabInteractable>(),
            estado);

        if (!EscalaValida(escalaOriginalMundo))
            return;

        escalaComp.DefinirEscalaOriginal(escalaOriginalMundo);
        escalaComp.LimparTravaDoSlot(this);

        if (itemEscalavel != null)
            itemEscalavel.ForcarEscalaOriginalMundo(escalaOriginalMundo);
    }

    private Vector3 ObterEscalaOriginalMundo(XRGrabInteractable item, EstadoOriginalItem estado)
    {
        Vector3 escalaBaseLimpa = ObterEscalaBaseLimpaParaInventario(item, estado);
        if (EscalaValida(escalaBaseLimpa))
            return escalaBaseLimpa;

        if (item != null)
        {
            var escalaComp = item.GetComponent<EscalaOriginalItem>();
            if (escalaComp != null && escalaComp.inicializado && EscalaValida(escalaComp.escalaOriginal))
                return escalaComp.escalaOriginal;

            var itemEscalavel = item.GetComponent<ItemInventarioEscalavel>();
            if (itemEscalavel != null && itemEscalavel.PossuiEscalaOriginalMundoValida())
                return itemEscalavel.ObterEscalaOriginalMundo();
        }

        if (estado != null && EscalaValida(estado.LossyScaleOriginal))
            return estado.LossyScaleOriginal;

        Vector3 escalaAtual = item != null ? item.transform.lossyScale : Vector3.one;
        return EscalaValida(escalaAtual) ? escalaAtual : Vector3.one;
    }

    private Vector3 ObterEscalaBaseLimpaParaInventario(XRGrabInteractable item, EstadoOriginalItem estado)
    {
        // A escala capturada antes da entrada pertence a esta instância.
        // Não substituí-la pela escala do prefab: instâncias do mesmo item
        // podem ter tamanhos diferentes na cena.
        if (estado != null && EscalaValida(estado.LossyScaleOriginal))
            return estado.LossyScaleOriginal;

        if (item != null)
        {
            var escalaComp = item.GetComponent<EscalaOriginalItem>();
            if (escalaComp != null && escalaComp.inicializado && EscalaValida(escalaComp.escalaOriginal))
                return escalaComp.escalaOriginal;

            var itemEscalavel = item.GetComponent<ItemInventarioEscalavel>();
            if (itemEscalavel != null && itemEscalavel.PossuiEscalaOriginalMundoValida())
                return itemEscalavel.ObterEscalaOriginalMundo();
        }

        if (item != null && TentarObterEscalaBaseDeReferencia(item, out Vector3 escalaReferencia))
            return escalaReferencia;

        if (item != null)
        {
            Vector3 escalaAtual = item.transform.lossyScale;
            if (EscalaValida(escalaAtual))
                return escalaAtual;
        }

        return Vector3.one;
    }

    private static bool TentarObterEscalaBaseDeReferencia(XRGrabInteractable item, out Vector3 escalaReferencia)
    {
        escalaReferencia = Vector3.one;
        if (item == null)
            return false;

        ItemInventarioDados dados = item.GetComponent<ItemInventarioDados>();
        if (dados != null && TentarObterEscalaDoPrefab(dados.PrefabParaStack, out escalaReferencia))
            return true;

        ItemPersistente persistente = item.GetComponent<ItemPersistente>();
        if (persistente != null && TentarObterEscalaDoPrefab(persistente.PrefabReferencia, out escalaReferencia))
            return true;

        if (TentarObterEscalaDoDatabase(item, dados, persistente, out escalaReferencia))
            return true;

        return false;
    }

    private static bool TentarObterEscalaDoDatabase(
        XRGrabInteractable item,
        ItemInventarioDados dados,
        ItemPersistente persistente,
        out Vector3 escalaReferencia)
    {
        escalaReferencia = Vector3.one;

        ItemDatabaseLocal database = ItemDatabaseLocal.Instancia != null
            ? ItemDatabaseLocal.Instancia
            : UnityEngine.Object.FindFirstObjectByType<ItemDatabaseLocal>();

        if (database == null)
            return false;

        return TentarObterEscalaDoDatabasePorId(database, dados != null ? dados.NomeItem : null, out escalaReferencia) ||
               TentarObterEscalaDoDatabasePorId(database, persistente != null ? persistente.ObterTipoItemId() : null, out escalaReferencia) ||
               TentarObterEscalaDoDatabasePorId(database, persistente != null ? persistente.ObterItemIdLegado() : null, out escalaReferencia) ||
               TentarObterEscalaDoDatabasePorId(database, persistente != null ? persistente.ObterNomeItem() : null, out escalaReferencia) ||
               TentarObterEscalaDoDatabasePorId(database, item != null ? LimparNomeItemParaEscala(item.name) : null, out escalaReferencia);
    }

    private static bool TentarObterEscalaDoDatabasePorId(
        ItemDatabaseLocal database,
        string id,
        out Vector3 escalaReferencia)
    {
        escalaReferencia = Vector3.one;

        if (database == null || string.IsNullOrWhiteSpace(id))
            return false;

        return TentarObterEscalaDoPrefab(database.ObterPrefab(id), out escalaReferencia);
    }

    private static bool TentarObterEscalaDoPrefab(GameObject prefab, out Vector3 escala)
    {
        escala = Vector3.one;
        if (prefab == null)
            return false;

        Vector3 escalaPrefab = prefab.transform.lossyScale;
        if (!EscalaValida(escalaPrefab))
            return false;

        escala = escalaPrefab;
        return true;
    }

    private Vector3 ObterEscalaOriginalMundoDoEstado(XRGrabInteractable item, EstadoOriginalItem estado)
    {
        if (estado != null && EscalaValida(estado.LossyScaleOriginal))
            return estado.LossyScaleOriginal;

        return ObterEscalaOriginalMundo(item, estado);
    }

    private static bool EscalaValida(Vector3 escala)
    {
        const float minimo = 0.0001f;
        return VetorFinito(escala) &&
               Mathf.Abs(escala.x) > minimo &&
               Mathf.Abs(escala.y) > minimo &&
               Mathf.Abs(escala.z) > minimo;
    }

    private void SetUiDoItemVisivel(EstadoOriginalItem estado, bool visivel)
    {
        if (estado == null)
            return;

        for (int i = 0; i < estado.Canvases.Length; i++)
        {
            Canvas canvas = estado.Canvases[i].Canvas;
            if (canvas != null)
                canvas.enabled = visivel && estado.Canvases[i].Enabled;
        }

        for (int i = 0; i < estado.Graphics.Length; i++)
        {
            Graphic graphic = estado.Graphics[i].Graphic;
            if (graphic != null)
                graphic.enabled = visivel && estado.Graphics[i].Enabled;
        }
    }

    private void RestaurarUiOriginalDoItem(EstadoOriginalItem estado)
    {
        if (estado == null)
            return;

        for (int i = 0; i < estado.Canvases.Length; i++)
        {
            Canvas canvas = estado.Canvases[i].Canvas;
            if (canvas != null)
                canvas.enabled = estado.Canvases[i].Enabled;
        }

        for (int i = 0; i < estado.Graphics.Length; i++)
        {
            Graphic graphic = estado.Graphics[i].Graphic;
            if (graphic != null)
                graphic.enabled = estado.Graphics[i].Enabled;
        }
    }

    private static float DividirSeguro(float valor, float divisor)
    {
        if (!ValorFinito(valor))
            return 1f;

        if (!ValorFinito(divisor) || Mathf.Approximately(divisor, 0f))
            return valor;

        float resultado = valor / divisor;
        return ValorFinito(resultado) ? resultado : valor;
    }

    private static Vector3 ConverterEscalaMundoParaLocal(Vector3 escalaMundo, Transform parent)
    {
        if (!EscalaValida(escalaMundo))
            return Vector3.one;

        Vector3 escalaParent = parent != null ? parent.lossyScale : Vector3.one;
        Vector3 escalaLocal = new Vector3(
            DividirSeguro(escalaMundo.x, escalaParent.x),
            DividirSeguro(escalaMundo.y, escalaParent.y),
            DividirSeguro(escalaMundo.z, escalaParent.z)
        );

        return EscalaValida(escalaLocal) ? escalaLocal : Vector3.one;
    }

    private static bool VetorFinito(Vector3 valor)
    {
        return ValorFinito(valor.x) && ValorFinito(valor.y) && ValorFinito(valor.z);
    }

    private static bool ValorFinito(float valor)
    {
        return !float.IsNaN(valor) && !float.IsInfinity(valor);
    }

    private void TocarSom(AudioClip clip)
    {
        if (audioSource != null && clip != null)
            audioSource.PlayOneShot(clip);
    }

    // --- ABRIR / FECHAR INVENTARIO -------------------------------------------

    private void SetVisualSlotVisivel(bool visivel)
    {
        if (visualSlot == null)
            return;

        foreach (var canvas in visualSlot.GetComponentsInChildren<Canvas>(true))
        {
            if (ComponentePertenceAItemInventario(canvas))
                continue;

            canvas.enabled = visivel;
        }

        foreach (var graphic in visualSlot.GetComponentsInChildren<Graphic>(true))
        {
            if (ComponentePertenceAItemInventario(graphic))
                continue;

            graphic.enabled = visivel;
        }

        foreach (var renderer in visualSlot.GetComponentsInChildren<Renderer>(true))
        {
            if (ComponentePertenceAItemInventario(renderer))
                continue;

            renderer.enabled = visivel;
        }
    }

    private void AtualizarVisibilidadeVisual()
    {
        bool visivel = inventarioAberto && visivelNaRolagem;

        SetVisualSlotVisivel(visivel);
        if (itemGuardado != null && estadosOriginais.TryGetValue(itemGuardado, out EstadoOriginalItem estadoTopo))
            AtivarRenderersOriginaisDoItem(itemGuardado, estadoTopo);

        AtualizarVisibilidadeDaPilha();

        if (itemGuardado != null)
        {
            foreach (var r in itemGuardado.GetComponentsInChildren<Renderer>(true))
            {
                if (r != null)
                    r.enabled = visivel && RendererEraOriginalmenteAtivo(itemGuardado, r);
            }

            if (estadosOriginais.TryGetValue(itemGuardado, out EstadoOriginalItem estado))
                SetUiDoItemVisivel(estado, false);
        }

        AtualizarContadorTMP();
        AtualizarEstadoInteractableRetiradaPorSlot();
    }

    private void AtualizarVisibilidadeDaPilha()
    {
        diagnosticoAtualizacoesDaPilha++;
        RemoverItensNulosDaPilha();

        XRGrabInteractable topo = TopoDaPilha();
        bool slotVisivel = inventarioAberto && visivelNaRolagem;

        diagnosticoQuantidadePilha = pilhaItens.Count;
        diagnosticoRenderersAtivosTopo = 0;
        diagnosticoRenderersAtivosEscondidos = 0;
        diagnosticoTopoPilha = topo != null ? topo.name : string.Empty;

        if (topo == null)
        {
            itemGuardado = null;
            return;
        }

        itemGuardado = topo;

        for (int i = 0; i < pilhaItens.Count; i++)
        {
            XRGrabInteractable item = pilhaItens[i];
            if (item == null)
                continue;

            bool ehTopo = item == topo;
            if (!ehTopo || !slotVisivel)
            {
                item.GetComponent<Espada>()?.FecharPopup();
                item.GetComponentInChildren<Flecha>(true)?.FecharPopup();
                item.GetComponent<Picareta>()?.FecharPopup();
                item.GetComponent<Escudo>()?.FecharPopup();
                item.GetComponent<Machado>()?.FecharPopup();
            }
            EstadoOriginalItem estado = estadosOriginais.TryGetValue(item, out EstadoOriginalItem estadoEncontrado)
                ? estadoEncontrado
                : null;

            if (ehTopo)
                MarcarItemComoTopo(item);
            else
                MarcarItemComoEscondidoNaPilha(item);

            item.gameObject.SetActive(true);
            AplicarRenderersDoItemDaPilha(item, estado, ehTopo && slotVisivel);
            AplicarUiDoItemDaPilha(item, estado, false);
            bool topoInterativo = ehTopo && slotVisivel;
            AplicarCollidersDoItemDaPilha(item, estado, topoInterativo);
            AplicarFisicaDoItemDaPilha(item, estado, topoInterativo);

            int renderersAtivos = ContarRenderersAtivos(item);
            if (ehTopo)
                diagnosticoRenderersAtivosTopo += renderersAtivos;
            else
                diagnosticoRenderersAtivosEscondidos += renderersAtivos;
        }
    }

    private void AplicarRenderersDoItemDaPilha(XRGrabInteractable item, EstadoOriginalItem estado, bool visivel)
    {
        if (item == null)
            return;

        if (estado != null)
        {
            for (int i = 0; i < estado.Renderers.Length; i++)
            {
                Renderer renderer = estado.Renderers[i].Renderer;
                if (renderer != null)
                    renderer.enabled = visivel && estado.Renderers[i].Enabled;
            }

            return;
        }

        foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer != null)
                renderer.enabled = visivel;
        }
    }

    private void AplicarUiDoItemDaPilha(XRGrabInteractable item, EstadoOriginalItem estado, bool visivel)
    {
        if (item == null)
            return;

        if (estado != null)
        {
            SetUiDoItemVisivel(estado, visivel);
            return;
        }

        foreach (Canvas canvas in item.GetComponentsInChildren<Canvas>(true))
        {
            if (canvas != null)
                canvas.enabled = visivel;
        }

        foreach (Graphic graphic in item.GetComponentsInChildren<Graphic>(true))
        {
            if (graphic != null)
                graphic.enabled = visivel;
        }
    }

    private void AplicarCollidersDoItemDaPilha(XRGrabInteractable item, EstadoOriginalItem estado, bool ativo)
    {
        if (item == null)
            return;

        if (estado != null)
        {
            for (int i = 0; i < estado.Colliders.Length; i++)
            {
                Collider collider = estado.Colliders[i].Collider;
                if (collider != null)
                    collider.enabled = ativo && estado.Colliders[i].Enabled;
            }

            return;
        }

        foreach (Collider collider in item.GetComponentsInChildren<Collider>(true))
        {
            if (collider != null)
                collider.enabled = ativo;
        }
    }

    private void AplicarFisicaDoItemDaPilha(XRGrabInteractable item, EstadoOriginalItem estado, bool ehTopo)
    {
        if (item == null)
            return;

        PrepararInteractableParaInventario(item, estado);

        bool grabAtivo = ehTopo && (estado == null || estado.GrabEnabled);
        if (item.enabled != grabAtivo)
        {
            item.enabled = grabAtivo;
            diagnosticoAlteracoesFisicasReais++;
        }

        Rigidbody rb = item.GetComponent<Rigidbody>();
        if (rb == null)
            return;

        ZerarVelocidadeRigidbody(rb);

        if (!rb.isKinematic)
        {
            rb.isKinematic = true;
            diagnosticoAlteracoesFisicasReais++;
        }

        if (rb.useGravity)
        {
            rb.useGravity = false;
            diagnosticoAlteracoesFisicasReais++;
        }

        bool colisaoNecessariaParaInteracao = grabAtivo;
        if (rb.detectCollisions != colisaoNecessariaParaInteracao)
        {
            rb.detectCollisions = colisaoNecessariaParaInteracao;
            diagnosticoAlteracoesFisicasReais++;
        }
    }

    private void PrepararInteractableParaInventario(XRGrabInteractable item, EstadoOriginalItem estado)
    {
        if (item == null || estado == null || !item.throwOnDetach)
            return;

        item.throwOnDetach = false;
        diagnosticoAlteracoesFisicasReais++;
    }

    private static void ZerarVelocidadeRigidbody(Rigidbody rb)
    {
        if (rb == null || rb.isKinematic)
            return;

        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
    }

    private int ContarRenderersAtivos(XRGrabInteractable item)
    {
        if (item == null)
            return 0;

        int total = 0;
        foreach (Renderer renderer in item.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy)
                total++;
        }

        return total;
    }

    private static bool ComponentePertenceAItemInventario(Component componente)
    {
        if (componente == null)
            return false;

        EstadoItemInventario estado = componente.GetComponentInParent<EstadoItemInventario>(true);
        return estado != null && estado.estaNoInventario;
    }

    private bool RendererEraOriginalmenteAtivo(XRGrabInteractable item, Renderer renderer)
    {
        if (item == null || renderer == null || !estadosOriginais.TryGetValue(item, out EstadoOriginalItem estado))
            return true;

        for (int i = 0; i < estado.Renderers.Length; i++)
        {
            if (estado.Renderers[i].Renderer == renderer)
                return estado.Renderers[i].Enabled;
        }

        return true;
    }

    private int ultimaQuantidadeNotificada = -1;

    private void AtualizarContadorTMP()
    {
        if (ultimaQuantidadeNotificada != pilhaItens.Count)
        {
            if (ultimaQuantidadeNotificada >= 0)
                SaveManager.Instancia?.SolicitarSalvamentoInventario();
            ultimaQuantidadeNotificada = pilhaItens.Count;
        }
        if (contadorTMP != null)
            contadorTMP.text = pilhaItens.Count.ToString();

        AtualizarEstadoInteractableRetiradaPorSlot();
    }

    public void SetVisivelNaRolagem(bool visivel)
    {
        if (visivelNaRolagem == visivel)
            return;

        visivelNaRolagem = visivel;

        if (inventarioAberto && visivelNaRolagem)
        {
            aguardarFrameVisualParaEscala = true;
            ReancorarItemAtualNoSlot();
            AgendarRecalculoEscalaQuandoVisivel();
        }

        AtualizarVisibilidadeVisual();
    }

    private void ReancorarItemAtualNoSlot()
    {
        XRGrabInteractable item = itemGuardado != null ? itemGuardado : TopoDaPilha();
        if (item == null)
            return;

        itemGuardado = item;

        ParentarItemNoSlot(item);
        PosicionarItemNoPontoDoSlot(item.transform);

        if (estadosOriginais.TryGetValue(item, out EstadoOriginalItem estado))
        {
            if (inventarioAberto && visivelNaRolagem)
            {
                bool forcarRecalculo = itensRestauradosDoSave.Contains(item) ||
                                       itensComEscalaVisualPendente.Contains(item) ||
                                       aguardarFrameVisualParaEscala ||
                                       !escalasVisuaisInventario.ContainsKey(item);
                AplicarOuAgendarEscalaVisual(item, estado, forcarRecalculo);
            }
            else
            {
                PrepararEscalaVisualPendenteNoSlot(item, estado);
            }
        }

        RegistrarFiltroNoItemGuardado();
        Physics.SyncTransforms();
    }

    public void SetInventarioAberto(bool aberto)
    {
        if (inventarioAberto == aberto)
        {
            // O inventario pode ter sido restaurado enquanto o Canvas estava
            // inativo; reaplica o estado tambem quando o valor ja coincide.
            AtualizarVisibilidadeVisual();
            AtualizarEstadoInteractableRetiradaPorSlot();
            return;
        }

        inventarioAberto = aberto;

        if (aberto)
        {
            ignorarProximoExited = false;
            aguardarFrameVisualParaEscala = true;
            ReancorarItemAtualNoSlot();
            AgendarRecalculoEscalaQuandoVisivel();
        }

        AtualizarVisibilidadeVisual();
    }

    public bool DeveExibirItemNoInventario =>
        inventarioAberto && visivelNaRolagem && isActiveAndEnabled && gameObject.activeInHierarchy;

    private readonly struct EstadoRenderer
    {
        public readonly Renderer Renderer;
        public readonly bool Enabled;

        public EstadoRenderer(Renderer renderer)
        {
            Renderer = renderer;
            Enabled = renderer != null && renderer.enabled;
        }

        public EstadoRenderer(Renderer renderer, bool enabled)
        {
            Renderer = renderer;
            Enabled = renderer != null && enabled;
        }
    }

    private readonly struct EstadoCollider
    {
        public readonly Collider Collider;
        public readonly bool Enabled;

        public EstadoCollider(Collider collider)
        {
            Collider = collider;
            Enabled = collider != null && collider.enabled;
        }
    }

    private readonly struct EstadoCanvas
    {
        public readonly Canvas Canvas;
        public readonly bool Enabled;

        public EstadoCanvas(Canvas canvas)
        {
            Canvas = canvas;
            Enabled = canvas != null && canvas.enabled;
        }
    }

    private readonly struct EstadoGraphic
    {
        public readonly Graphic Graphic;
        public readonly bool Enabled;

        public EstadoGraphic(Graphic graphic)
        {
            Graphic = graphic;
            Enabled = graphic != null && graphic.enabled;
        }
    }

    private sealed class EstadoOriginalItem
    {
        public readonly Transform ParentOriginal;
        public readonly Vector3 LocalScaleOriginal;
        public readonly Vector3 LossyScaleOriginal;
        public readonly Vector3 TargetLocalScaleOriginal;
        public readonly bool GrabEnabled;
        public readonly Rigidbody Rigidbody;
        public readonly bool TinhaRigidbody;
        public readonly bool RigidbodyKinematic;
        public readonly bool RigidbodyUseGravity;
        public readonly bool RigidbodyDetectCollisions;
        public readonly bool ThrowOnDetachOriginal;
        public readonly bool ForcarFisicaDinamicaAoSair;
        public readonly RigidbodyConstraints ConstraintsOriginal;
        public readonly CollisionDetectionMode CollisionDetectionModeOriginal;
        public readonly RigidbodyInterpolation InterpolationOriginal;
        public readonly float LinearDampingOriginal;
        public readonly float AngularDampingOriginal;
        public EstadoRenderer[] Renderers;
        public readonly EstadoCollider[] Colliders;
        public readonly EstadoCanvas[] Canvases;
        public readonly EstadoGraphic[] Graphics;

        public EstadoOriginalItem(XRGrabInteractable item)
        {
            Transform transformItem = item.transform;
            ParentOriginal = transformItem.parent;
            LocalScaleOriginal = transformItem.localScale;
            LossyScaleOriginal = transformItem.lossyScale;
            TargetLocalScaleOriginal = item.GetTargetLocalScale();
            GrabEnabled = item.enabled;

            Rigidbody = item.GetComponent<Rigidbody>();
            TinhaRigidbody = Rigidbody != null;
            RigidbodyKinematic = Rigidbody != null && Rigidbody.isKinematic;
            RigidbodyUseGravity = Rigidbody != null && Rigidbody.useGravity;
            RigidbodyDetectCollisions = Rigidbody == null || Rigidbody.detectCollisions;
            ThrowOnDetachOriginal = item.throwOnDetach;
            ForcarFisicaDinamicaAoSair = TinhaRigidbody && (!RigidbodyKinematic || RigidbodyUseGravity || item.isSelected);
            ConstraintsOriginal = Rigidbody != null ? Rigidbody.constraints : RigidbodyConstraints.None;
            CollisionDetectionModeOriginal = Rigidbody != null ? Rigidbody.collisionDetectionMode : CollisionDetectionMode.Discrete;
            InterpolationOriginal = Rigidbody != null ? Rigidbody.interpolation : RigidbodyInterpolation.None;
            LinearDampingOriginal = Rigidbody != null ? Rigidbody.linearDamping : 0f;
            AngularDampingOriginal = Rigidbody != null ? Rigidbody.angularDamping : 0.05f;

            Renderer[] renderers = item.GetComponentsInChildren<Renderer>(true);
            Renderers = new EstadoRenderer[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
                Renderers[i] = new EstadoRenderer(renderers[i]);

            Collider[] colliders = item.GetComponentsInChildren<Collider>(true);
            Colliders = new EstadoCollider[colliders.Length];
            for (int i = 0; i < colliders.Length; i++)
                Colliders[i] = new EstadoCollider(colliders[i]);

            Canvas[] canvases = item.GetComponentsInChildren<Canvas>(true);
            Canvases = new EstadoCanvas[canvases.Length];
            for (int i = 0; i < canvases.Length; i++)
                Canvases[i] = new EstadoCanvas(canvases[i]);

            Graphic[] graphics = item.GetComponentsInChildren<Graphic>(true);
            Graphics = new EstadoGraphic[graphics.Length];
            for (int i = 0; i < graphics.Length; i++)
                Graphics[i] = new EstadoGraphic(graphics[i]);
        }
    }
}
