using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[DisallowMultipleComponent]
public class GerenciadorEquipamentosPlayer : MonoBehaviour
{
    public static GerenciadorEquipamentosPlayer Instancia { get; private set; }

    [Header("Mãos do avatar")]
    [SerializeField] private Transform maoDireita;
    [SerializeField] private Transform maoEsquerda;
    [SerializeField] private AvatarBody avatar;
    [SerializeField] private SkinnedMeshRenderer rendererMaoDireita;
    [SerializeField] private SkinnedMeshRenderer rendererMaoEsquerda;

    [Header("Cabeça do avatar")]
    [SerializeField] private Transform cabecaAvatar;

    [Header("Corpo do avatar")]
    [SerializeField] private Transform corpoAvatar;

    [Header("Inventário")]
    [SerializeField] private InventarioVR inventario;

    [Header("Luvas atuais")]
    [SerializeField] private EquiparManoplas luvaDireita;
    [SerializeField] private EquiparManoplas luvaEsquerda;
    [SerializeField] private EquiparAntebraco antebracoDireito;
    [SerializeField] private EquiparAntebraco antebracoEsquerdo;
    [SerializeField] private EquiparOmbreiras ombreiraDireita;
    [SerializeField] private EquiparOmbreiras ombreiraEsquerda;
    [SerializeField] private EquiparPernas pernaDireita;
    [SerializeField] private EquiparPernas pernaEsquerda;
    public EquiparPernas PernaDireita => pernaDireita;
    public EquiparPernas PernaEsquerda => pernaEsquerda;
    public EquiparOmbreiras OmbreiraDireita => ombreiraDireita;
    public EquiparOmbreiras OmbreiraEsquerda => ombreiraEsquerda;

    [Header("Elmo atual")]
    [SerializeField] private EquiparElmo elmoAtual;

    [Header("Peitoral atual")]
    [SerializeField] private EquiparPeitoral peitoralAtual;
    [SerializeField] private EquiparPeitoral saiaAtual;
    private bool trocandoPeitoral;
    public EquiparPeitoral PeitoralAtual => peitoralAtual;
    public EquiparPeitoral SaiaAtual => saiaAtual;

    internal EquiparPeitoral ObterPeitoralCorrespondente(EquiparPeitoral item) =>
        item is EquiparSaia ? saiaAtual : peitoralAtual;

    private Transform ObterDestinoPeitoral(EquiparPeitoral item)
    {
        if (item is EquiparSaia)
        {
            var ik = GetComponentInChildren<AvatarVRIKController>();
            return ik != null && ik.Quadril != null ? ik.Quadril : item.CorpoConfigurado;
        }
        return corpoAvatar != null ? corpoAvatar : item.CorpoConfigurado;
    }

    public EquiparManoplas LuvaDireita => luvaDireita;
    public EquiparManoplas LuvaEsquerda => luvaEsquerda;
    public EquiparElmo ElmoAtual => elmoAtual;
    public EquiparAntebraco AntebracoDireito => antebracoDireito;
    public EquiparAntebraco AntebracoEsquerdo => antebracoEsquerdo;

    internal EquiparManoplas ObterEquipamentoCorrespondente(EquiparManoplas item)
    {
        bool direita = item.LadoMao == LadoMaoEquipamento.Direita;
        if (item is EquiparPernas) return direita ? pernaDireita : pernaEsquerda;
        if (item is EquiparOmbreiras) return direita ? ombreiraDireita : ombreiraEsquerda;
        return item is EquiparAntebraco
            ? (direita ? antebracoDireito : antebracoEsquerdo)
            : (direita ? luvaDireita : luvaEsquerda);
    }

    private static string PosicaoAntebraco(EquiparManoplas item) =>
        item.LadoMao == LadoMaoEquipamento.Direita ? "antebraco-direito" : "antebraco-esquerdo";

    private static string PosicaoPerna(EquiparManoplas item) =>
        item.LadoMao == LadoMaoEquipamento.Direita ? "perna-direita" : "perna-esquerda";

    private Transform ObterDestinoPerna(EquiparManoplas item)
    {
        var ik = GetComponentInChildren<AvatarVRIKController>();
        Transform canela = ik == null ? null : item.LadoMao == LadoMaoEquipamento.Direita
            ? ik.CanelaDireita : ik.CanelaEsquerda;
        return canela != null ? canela : item.TransformMaoConfigurada;
    }

    private static string PosicaoOmbreira(EquiparManoplas item) =>
        item.LadoMao == LadoMaoEquipamento.Direita ? "ombro-direito" : "ombro-esquerdo";

    private Transform ObterDestinoOmbreira(EquiparManoplas item)
    {
        var ik = GetComponentInChildren<AvatarVRIKController>();
        Transform destino = ik == null ? null : item.LadoMao == LadoMaoEquipamento.Direita
            ? ik.ombroDireitoAvatar : ik.ombroEsquerdoAvatar;
        return destino != null ? destino : item.TransformMaoConfigurada;
    }

    private Transform ObterDestinoAntebraco(EquiparManoplas item)
    {
        var ik = GetComponentInChildren<AvatarVRIKController>();
        Transform destino = ik == null ? null : item.LadoMao == LadoMaoEquipamento.Direita
            ? ik.antebracoDireitoAvatar : ik.antebracoEsquerdoAvatar;
        return destino != null ? destino : item.TransformMaoConfigurada;
    }

    private static string NormalizarPosicao(EquiparManoplas item, string posicao)
    {
        if (posicao != "mao-direita" && posicao != "mao-esquerda") return posicao;
        if (item is EquiparPernas) return PosicaoPerna(item);
        if (item is EquiparOmbreiras) return PosicaoOmbreira(item);
        return item is EquiparAntebraco ? PosicaoAntebraco(item) : posicao;
    }

    // Identificadores persistentes; nao dependem do nome/traducao do prefab.
    internal static string IdentificarPosicaoVestida(GameObject item)
    {
        var luva = item.GetComponent<EquiparManoplas>();
        if (luva != null && luva.JaEquipado)
            return luva is EquiparPernas ? PosicaoPerna(luva) :
                luva is EquiparOmbreiras ? PosicaoOmbreira(luva) :
                luva is EquiparAntebraco ? PosicaoAntebraco(luva) :
                luva.LadoMao == LadoMaoEquipamento.Direita ? "mao-direita" : "mao-esquerda";
        var elmo = item.GetComponent<EquiparElmo>();
        if (elmo != null && elmo.JaEquipado) return "cabeca";
        var peitoral = item.GetComponent<EquiparPeitoral>();
        return peitoral != null && peitoral.JaEquipado
            ? peitoral is EquiparSaia ? "cintura" : "peitoral"
            : string.Empty;
    }

    internal static bool PosicaoSaveValida(string posicao) => string.IsNullOrEmpty(posicao) ||
        posicao == "mao-direita" || posicao == "mao-esquerda" || posicao == "cabeca" || posicao == "peitoral" ||
        posicao == "antebraco-direito" || posicao == "antebraco-esquerdo" ||
        posicao == "ombro-direito" || posicao == "ombro-esquerdo" ||
        posicao == "perna-direita" || posicao == "perna-esquerda" || posicao == "cintura";

    private static string NormalizarPosicaoSaia(EquiparPeitoral item, string posicao) =>
        posicao == "peitoral" && item is EquiparSaia ? "cintura" : posicao;

    internal void ValidarEquipamentoParaCarga(GameObject item, string posicao)
    {
        ResolverReferencias();
        bool valido = false;
        var luva = item.GetComponent<EquiparManoplas>();
        int tipos = (luva != null ? 1 : 0) + (item.GetComponent<EquiparElmo>() != null ? 1 : 0) +
            (item.GetComponent<EquiparPeitoral>() != null ? 1 : 0);
        if (tipos != 1) throw new System.IO.InvalidDataException("Item sem controlador unico de equipamento.");
        posicao = NormalizarPosicao(luva, posicao);
        var peitoral = item.GetComponent<EquiparPeitoral>();
        posicao = NormalizarPosicaoSaia(peitoral, posicao);
        switch (posicao)
        {
            case "perna-direita":
            case "perna-esquerda":
                valido = luva is EquiparPernas && PosicaoPerna(luva) == posicao && ObterDestinoPerna(luva) != null;
                break;
            case "ombro-direito":
            case "ombro-esquerdo":
                valido = luva is EquiparOmbreiras && PosicaoOmbreira(luva) == posicao && ObterDestinoOmbreira(luva) != null;
                break;
            case "antebraco-direito":
            case "antebraco-esquerdo":
                valido = luva is EquiparAntebraco && PosicaoAntebraco(luva) == posicao && ObterDestinoAntebraco(luva) != null;
                break;
            case "mao-direita": valido = luva != null && luva.LadoMao == LadoMaoEquipamento.Direita && maoDireita != null; break;
            case "mao-esquerda": valido = luva != null && luva.LadoMao == LadoMaoEquipamento.Esquerda && maoEsquerda != null; break;
            case "cabeca": valido = item.GetComponent<EquiparElmo>() != null && cabecaAvatar != null; break;
            case "cintura": valido = peitoral is EquiparSaia && ObterDestinoPeitoral(peitoral) != null; break;
            case "peitoral": valido = peitoral != null && !(peitoral is EquiparSaia) && corpoAvatar != null; break;
        }
        if (!valido) throw new System.IO.InvalidDataException("Equipamento ou destino indisponivel: " + posicao);
    }

    internal void RestaurarEquipamentoVestido(ItemPersistente item, string posicao)
    {
        ValidarEquipamentoParaCarga(item.gameObject, posicao);
        var manopla = item.GetComponent<EquiparManoplas>();
        posicao = NormalizarPosicao(manopla, posicao);
        posicao = NormalizarPosicaoSaia(item.GetComponent<EquiparPeitoral>(), posicao);
        bool sucesso;
        switch (posicao)
        {
            case "mao-direita":
            case "mao-esquerda":
            case "antebraco-direito":
            case "antebraco-esquerdo":
            case "ombro-direito":
            case "ombro-esquerdo":
            case "perna-direita":
            case "perna-esquerda": sucesso = TentarEquiparLuva(manopla, restaurandoSave: true); break;
            case "cabeca": sucesso = TentarEquiparElmo(item.GetComponent<EquiparElmo>(), restaurandoSave: true); break;
            default: sucesso = TentarEquiparPeitoral(item.GetComponent<EquiparPeitoral>(), restaurandoSave: true); break;
        }
        if (!sucesso || IdentificarPosicaoVestida(item.gameObject) != posicao)
            throw new System.InvalidOperationException("Nao foi possivel restaurar equipamento: " + posicao);
    }

    // Nao devolve itens ao inventario durante a carga: o save ja define seus destinos.
    internal void PrepararRestauracaoEquipamentos()
    {
        if (luvaDireita != null) luvaDireita.Desequipar();
        if (luvaEsquerda != null) luvaEsquerda.Desequipar();
        if (antebracoDireito != null) antebracoDireito.Desequipar();
        if (antebracoEsquerdo != null) antebracoEsquerdo.Desequipar();
        if (ombreiraDireita != null) ombreiraDireita.Desequipar();
        if (ombreiraEsquerda != null) ombreiraEsquerda.Desequipar();
        if (pernaDireita != null) pernaDireita.Desequipar();
        if (pernaEsquerda != null) pernaEsquerda.Desequipar();
        if (elmoAtual != null) elmoAtual.Desequipar();
        if (peitoralAtual != null) peitoralAtual.Desequipar();
        if (saiaAtual != null) saiaAtual.Desequipar();
        saiaAtual = null;
        luvaDireita = null; luvaEsquerda = null; elmoAtual = null; peitoralAtual = null;
        antebracoDireito = null; antebracoEsquerdo = null;
        ombreiraDireita = null; ombreiraEsquerda = null;
        pernaDireita = null; pernaEsquerda = null;
    }

    internal System.Action CapturarRecuperacaoEquipamentos()
    {
        var direita = luvaDireita; var esquerda = luvaEsquerda;
        var pernaD = pernaDireita; var pernaE = pernaEsquerda;
        var recuperarPernaD = pernaD != null ? pernaD.CapturarEstadoEquipadoParaCarga() : null;
        var recuperarPernaE = pernaE != null ? pernaE.CapturarEstadoEquipadoParaCarga() : null;
        var ombroD = ombreiraDireita; var ombroE = ombreiraEsquerda;
        var recuperarOmbroD = ombroD != null ? ombroD.CapturarEstadoEquipadoParaCarga() : null;
        var recuperarOmbroE = ombroE != null ? ombroE.CapturarEstadoEquipadoParaCarga() : null;
        var bracadeiraDireita = antebracoDireito; var bracadeiraEsquerda = antebracoEsquerdo;
        var recuperarBracadeiraDireita = bracadeiraDireita != null ? bracadeiraDireita.CapturarEstadoEquipadoParaCarga() : null;
        var recuperarBracadeiraEsquerda = bracadeiraEsquerda != null ? bracadeiraEsquerda.CapturarEstadoEquipadoParaCarga() : null;
        var elmo = elmoAtual; var peitoral = peitoralAtual;
        var saia = saiaAtual;
        var recuperarSaia = saia != null ? saia.CapturarEstadoEquipadoParaCarga() : null;
        var recuperarDireita = direita != null ? direita.CapturarEstadoEquipadoParaCarga() : null;
        var recuperarEsquerda = esquerda != null ? esquerda.CapturarEstadoEquipadoParaCarga() : null;
        var recuperarElmo = elmo != null ? elmo.CapturarEstadoEquipadoParaCarga() : null;
        var recuperarPeitoral = peitoral != null ? peitoral.CapturarEstadoEquipadoParaCarga() : null;
        var partes = new System.Collections.Generic.List<System.Action>();
        foreach (var renderer in GetComponentsInChildren<Renderer>(true))
        {
            var alvo = renderer; bool visivel = alvo.enabled;
            partes.Add(() => { if (alvo != null) alvo.enabled = visivel; });
        }
        return () =>
        {
            luvaDireita = direita; luvaEsquerda = esquerda; elmoAtual = elmo; peitoralAtual = peitoral;
            saiaAtual = saia;
            antebracoDireito = bracadeiraDireita; antebracoEsquerdo = bracadeiraEsquerda;
            ombreiraDireita = ombroD; ombreiraEsquerda = ombroE;
            pernaDireita = pernaD; pernaEsquerda = pernaE;
            foreach (var restaurar in partes) restaurar();
            recuperarDireita?.Invoke(); recuperarEsquerda?.Invoke();
            recuperarBracadeiraDireita?.Invoke(); recuperarBracadeiraEsquerda?.Invoke();
            recuperarOmbroD?.Invoke(); recuperarOmbroE?.Invoke();
            recuperarPernaD?.Invoke(); recuperarPernaE?.Invoke();
            recuperarElmo?.Invoke(); recuperarPeitoral?.Invoke();
            recuperarSaia?.Invoke();
        };
    }

    private void Awake()
    {
        if (Instancia != null && Instancia != this)
        {
            enabled = false;
            return;
        }

        Instancia = this;
        // Os pontos de encaixe do AvatarBody são configurados pelo IK em Awake.
        // Resolve-os ao equipar ou carregar, após a inicialização do avatar.
    }

    private void OnDestroy()
    {
        if (Instancia == this)
            Instancia = null;
    }

    public bool TentarEquipar(EquiparManoplas novaLuva) => TentarEquiparLuva(novaLuva, restaurandoSave: false);

    private bool TentarEquiparLuva(EquiparManoplas novaLuva, bool restaurandoSave)
    {
        if (novaLuva == null)
            return false;

        ResolverReferencias();

        bool direita = novaLuva.LadoMao == LadoMaoEquipamento.Direita;
        var antebraco = novaLuva as EquiparAntebraco;
        var ombreira = novaLuva as EquiparOmbreiras;
        var perna = novaLuva as EquiparPernas;
        Transform maoDestino = perna != null ? ObterDestinoPerna(perna) :
            ombreira != null ? ObterDestinoOmbreira(ombreira) :
            antebraco != null ? ObterDestinoAntebraco(antebraco) :
            direita ? maoDireita : maoEsquerda;
        SkinnedMeshRenderer rendererDestino = direita ? rendererMaoDireita : rendererMaoEsquerda;
        EquiparManoplas luvaAtual = ObterEquipamentoCorrespondente(novaLuva);

        if (maoDestino == null)
            maoDestino = novaLuva.TransformMaoConfigurada;

        if (rendererDestino == null)
            rendererDestino = novaLuva.RendererMao;

        if (rendererDestino == null && luvaAtual != null)
            rendererDestino = luvaAtual.RendererMao;

        if (rendererDestino == null)
            rendererDestino = EncontrarRendererConfigurado(novaLuva.LadoMao);

        if (!novaLuva.PodeEquiparNaMao(maoDestino))
            return false;

        if (luvaAtual == novaLuva)
            return true;

        if (!restaurandoSave && !novaLuva.AtendeRestricao(GetComponent<StatusPlayer>()))
            return false;

        XRGrabInteractable grabNova = novaLuva.GetComponent<XRGrabInteractable>();
        EstadoItemInventario estadoNovo = grabNova != null
            ? grabNova.GetComponent<EstadoItemInventario>()
            : null;
        SlotInventario slotOrigem = estadoNovo != null && estadoNovo.estaNoInventario
            ? estadoNovo.slotAtual
            : null;

        if (estadoNovo != null && estadoNovo.estaNoInventario &&
            (slotOrigem == null || !slotOrigem.PodeRetirarItemParaEquipamento(grabNova)))
        {
            Debug.LogWarning("[GerenciadorEquipamentosPlayer] A luva precisa estar no topo do slot para ser equipada.", novaLuva);
            return false;
        }

        var rendererAnterior = luvaAtual != null ? luvaAtual.RendererMao : null;
        if (!HaEspacoParaTroca(luvaAtual, slotOrigem, grabNova)) return false;

        if (slotOrigem != null && !slotOrigem.RetirarItemParaEquipamento(grabNova))
        {
            Debug.LogWarning("[GerenciadorEquipamentosPlayer] Não foi possível retirar a luva do inventário.", novaLuva);
            return false;
        }

        if (luvaAtual != null && !TentarGuardarLuvaAtual(luvaAtual, maoDestino))
        {
            if (slotOrigem != null && slotOrigem.RestaurarItemSalvoNoSlot(grabNova, false))
                slotOrigem.FinalizarRestauracaoDoSave();
            return false;
        }

        if (!novaLuva.EquiparNaMao(maoDestino, antebraco != null || ombreira != null || perna != null ? null : rendererDestino))
        {
            ReverterTroca(luvaAtual, slotOrigem, grabNova, () => luvaAtual.EquiparNaMao(maoDestino, rendererAnterior));
            return false;
        }

        if (perna != null)
        {
            if (direita) pernaDireita = perna;
            else pernaEsquerda = perna;
        }
        else if (ombreira != null)
        {
            if (direita) ombreiraDireita = ombreira;
            else ombreiraEsquerda = ombreira;
        }
        else if (antebraco != null)
        {
            if (direita) antebracoDireito = antebraco;
            else antebracoEsquerdo = antebraco;
        }
        else if (direita)
            luvaDireita = novaLuva;
        else
            luvaEsquerda = novaLuva;

        return true;
    }

    internal void NotificarElmoDestruido(EquiparElmo elmo)
    {
        if (elmoAtual == elmo) elmoAtual = null;
    }

    internal void NotificarPeitoralDestruido(EquiparPeitoral peitoral)
    {
        if (peitoralAtual == peitoral) peitoralAtual = null;
        if (saiaAtual == peitoral) saiaAtual = null;
    }

    internal void NotificarManoplaDestruida(EquiparManoplas luva)
    {
        if (luvaDireita == luva) luvaDireita = null;
        if (luvaEsquerda == luva) luvaEsquerda = null;
        if (antebracoDireito == luva) antebracoDireito = null;
        if (antebracoEsquerdo == luva) antebracoEsquerdo = null;
        if (ombreiraDireita == luva) ombreiraDireita = null;
        if (ombreiraEsquerda == luva) ombreiraEsquerda = null;
        if (pernaDireita == luva) pernaDireita = null;
        if (pernaEsquerda == luva) pernaEsquerda = null;
    }

    public bool Desequipar(LadoMaoEquipamento lado)
    {
        EquiparManoplas luva = lado == LadoMaoEquipamento.Direita ? luvaDireita : luvaEsquerda;
        Transform mao = lado == LadoMaoEquipamento.Direita ? maoDireita : maoEsquerda;
        if (luva == null)
            return true;

        if (!TentarGuardarLuvaAtual(luva, mao))
            return false;

        if (lado == LadoMaoEquipamento.Direita)
            luvaDireita = null;
        else
            luvaEsquerda = null;

        return true;
    }

    public bool TentarEquipar(EquiparElmo novoElmo) => TentarEquiparElmo(novoElmo, restaurandoSave: false);

    private bool TentarEquiparElmo(EquiparElmo novoElmo, bool restaurandoSave)
    {
        if (novoElmo == null)
            return false;

        ResolverReferencias();
        Transform cabecaDestino = cabecaAvatar != null ? cabecaAvatar : novoElmo.CabecaConfigurada;
        if (!novoElmo.PodeEquiparNaCabeca(cabecaDestino))
            return false;

        if (elmoAtual == novoElmo)
            return true;

        if (!restaurandoSave && !novoElmo.AtendeRestricao(GetComponent<StatusPlayer>()))
            return false;

        XRGrabInteractable grabNovo = novoElmo.GetComponent<XRGrabInteractable>();
        EstadoItemInventario estadoNovo = grabNovo != null
            ? grabNovo.GetComponent<EstadoItemInventario>()
            : null;
        SlotInventario slotOrigem = estadoNovo != null && estadoNovo.estaNoInventario
            ? estadoNovo.slotAtual
            : null;

        if (estadoNovo != null && estadoNovo.estaNoInventario &&
            (slotOrigem == null || !slotOrigem.PodeRetirarItemParaEquipamento(grabNovo)))
        {
            Debug.LogWarning("[GerenciadorEquipamentosPlayer] O elmo precisa estar no topo do slot para ser equipado.", novoElmo);
            return false;
        }

        if (!HaEspacoParaTroca(elmoAtual, slotOrigem, grabNovo)) return false;

        if (slotOrigem != null && !slotOrigem.RetirarItemParaEquipamento(grabNovo))
        {
            Debug.LogWarning("[GerenciadorEquipamentosPlayer] Não foi possível retirar o elmo do inventário.", novoElmo);
            return false;
        }

        if (elmoAtual != null && !TentarGuardarElmoAtual(elmoAtual, cabecaDestino))
        {
            if (slotOrigem != null && slotOrigem.RestaurarItemSalvoNoSlot(grabNovo, false))
                slotOrigem.FinalizarRestauracaoDoSave();
            return false;
        }

        if (!novoElmo.EquiparNaCabeca(cabecaDestino))
        {
            ReverterTroca(elmoAtual, slotOrigem, grabNovo, () => elmoAtual.EquiparNaCabeca(cabecaDestino));
            return false;
        }

        elmoAtual = novoElmo;
        return true;
    }

    public bool DesequiparElmo()
    {
        if (elmoAtual == null)
            return true;

        if (!TentarGuardarElmoAtual(elmoAtual, cabecaAvatar))
            return false;

        elmoAtual = null;
        return true;
    }

    private bool TentarGuardarElmoAtual(EquiparElmo elmo, Transform cabeca)
    {
        if (elmo == null)
            return true;

        XRGrabInteractable grab = elmo.GetComponent<XRGrabInteractable>();
        if (grab == null || inventario == null)
        {
            Debug.LogWarning("[GerenciadorEquipamentosPlayer] Não foi possível devolver o elmo: inventário ou XRGrabInteractable ausente.", elmo);
            return false;
        }

        elmo.Desequipar();
        SlotInventario[] slots = inventario.ObterSlotsParaSave();
        for (int i = 0; i < slots.Length; i++)
        {
            SlotInventario slot = slots[i];
            if (slot == null || !slot.RestaurarItemSalvoNoSlot(grab, false))
                continue;

            slot.FinalizarRestauracaoDoSave();
            return true;
        }

        Transform cabecaRestaurada = cabeca != null ? cabeca : elmo.CabecaConfigurada;
        if (cabecaRestaurada != null)
            elmo.EquiparNaCabeca(cabecaRestaurada);

        Debug.LogWarning("[GerenciadorEquipamentosPlayer] Inventário sem espaço para guardar o elmo.", elmo);
        return false;
    }

    public bool TentarEquipar(EquiparPeitoral novoPeitoral) => TentarEquiparPeitoral(novoPeitoral, restaurandoSave: false);

    private bool TentarEquiparPeitoral(EquiparPeitoral novoPeitoral, bool restaurandoSave)
    {
        if (trocandoPeitoral) return false;
        trocandoPeitoral = true;
        try { return TentarEquiparPeitoralInterno(novoPeitoral, restaurandoSave); }
        finally { trocandoPeitoral = false; }
    }

    private bool TentarEquiparPeitoralInterno(EquiparPeitoral novoPeitoral, bool restaurandoSave)
    {
        if (novoPeitoral == null)
            return false;

        ResolverReferencias();
        Transform corpoDestino = ObterDestinoPeitoral(novoPeitoral);
        ref EquiparPeitoral slot = ref (novoPeitoral is EquiparSaia ? ref saiaAtual : ref peitoralAtual);
        if (!novoPeitoral.PodeEquiparNoCorpo(corpoDestino))
            return false;

        if (slot == novoPeitoral)
        {
            if (novoPeitoral.JaEquipado) return true;
            slot = null;
        }

        if (!restaurandoSave && !novoPeitoral.AtendeRestricao(GetComponent<StatusPlayer>()))
            return false;

        XRGrabInteractable grabNovo = novoPeitoral.GetComponent<XRGrabInteractable>();
        EstadoItemInventario estadoNovo = grabNovo != null
            ? grabNovo.GetComponent<EstadoItemInventario>()
            : null;
        SlotInventario slotOrigem = estadoNovo != null && estadoNovo.estaNoInventario
            ? estadoNovo.slotAtual
            : null;

        if (estadoNovo != null && estadoNovo.estaNoInventario &&
            (slotOrigem == null || !slotOrigem.PodeRetirarItemParaEquipamento(grabNovo)))
        {
            Debug.LogWarning("[GerenciadorEquipamentosPlayer] O peitoral precisa estar no topo do slot para ser equipado.", novoPeitoral);
            return false;
        }

        var anterior = slot;
        if (!HaEspacoParaTroca(anterior, slotOrigem, grabNovo)) return false;

        if (slotOrigem != null && !slotOrigem.RetirarItemParaEquipamento(grabNovo))
        {
            Debug.LogWarning("[GerenciadorEquipamentosPlayer] Não foi possível retirar o peitoral do inventário.", novoPeitoral);
            return false;
        }

        if (slot != null && !TentarGuardarPeitoralAtual(slot, corpoDestino))
        {
            if (slotOrigem != null && slotOrigem.RestaurarItemSalvoNoSlot(grabNovo, false))
                slotOrigem.FinalizarRestauracaoDoSave();
            return false;
        }

        if (!novoPeitoral.EquiparNoCorpo(corpoDestino))
        {
            ReverterTroca(anterior, slotOrigem, grabNovo, () => anterior.EquiparNoCorpo(corpoDestino));
            return false;
        }

        slot = novoPeitoral;
        return true;
    }

    public bool DesequiparPeitoral()
        => DesequiparProtecaoCorpo(ref peitoralAtual);

    public bool DesequiparSaia()
        => DesequiparProtecaoCorpo(ref saiaAtual);

    private bool DesequiparProtecaoCorpo(ref EquiparPeitoral slot)
    {
        if (trocandoPeitoral) return false;
        trocandoPeitoral = true;
        try { ResolverReferencias(); return DesequiparProtecaoCorpoInterno(ref slot); }
        finally { trocandoPeitoral = false; }
    }

    private bool DesequiparProtecaoCorpoInterno(ref EquiparPeitoral slot)
    {
        if (slot == null)
            return true;

        if (!TentarGuardarPeitoralAtual(slot, ObterDestinoPeitoral(slot)))
            return false;

        slot = null;
        return true;
    }

    private bool TentarGuardarPeitoralAtual(EquiparPeitoral peitoral, Transform corpo)
    {
        if (peitoral == null)
            return true;

        XRGrabInteractable grab = peitoral.GetComponent<XRGrabInteractable>();
        if (grab == null || inventario == null)
        {
            Debug.LogWarning("[GerenciadorEquipamentosPlayer] Não foi possível devolver o peitoral: inventário ou XRGrabInteractable ausente.", peitoral);
            return false;
        }

        peitoral.Desequipar();
        SlotInventario[] slots = inventario.ObterSlotsParaSave();
        for (int i = 0; slots != null && i < slots.Length; i++)
        {
            SlotInventario slot = slots[i];
            if (slot == null || !slot.RestaurarItemSalvoNoSlot(grab, false))
                continue;

            slot.FinalizarRestauracaoDoSave();
            return true;
        }

        Transform corpoRestaurado = corpo != null ? corpo : peitoral.CorpoConfigurado;
        if (corpoRestaurado != null)
            peitoral.EquiparNoCorpo(corpoRestaurado);

        Debug.LogWarning("[GerenciadorEquipamentosPlayer] Inventário sem espaço para guardar o peitoral.", peitoral);
        return false;
    }

    private bool TentarGuardarLuvaAtual(EquiparManoplas luva, Transform mao)
    {
        if (luva == null)
            return true;

        XRGrabInteractable grab = luva.GetComponent<XRGrabInteractable>();
        if (grab == null || inventario == null)
        {
            Debug.LogWarning("[GerenciadorEquipamentosPlayer] Não foi possível devolver a luva: inventário ou XRGrabInteractable ausente.", luva);
            return false;
        }

        luva.Desequipar();
        SlotInventario[] slots = inventario.ObterSlotsParaSave();
        for (int i = 0; i < slots.Length; i++)
        {
            SlotInventario slot = slots[i];
            if (slot == null || !slot.RestaurarItemSalvoNoSlot(grab, false))
                continue;

            slot.FinalizarRestauracaoDoSave();
            return true;
        }

        // Mantém a luva equipada se o inventário não tiver espaço compatível.
        if (mao == null)
            mao = luva.TransformMaoConfigurada;

        if (mao != null)
            luva.EquiparNaMao(mao, EncontrarRendererConfigurado(luva.LadoMao));

        Debug.LogWarning("[GerenciadorEquipamentosPlayer] Inventário sem espaço para guardar a luva antiga.", luva);
        return false;
    }

    private bool HaEspacoParaTroca(Component anterior, SlotInventario origem, XRGrabInteractable novo)
    {
        if (anterior == null) return true;
        if (inventario == null) return false;
        var grab = anterior.GetComponent<XRGrabInteractable>();
        foreach (var destino in inventario.ObterSlotsParaSave())
            if (destino != null && destino.PodeReceberTroca(grab, destino == origem ? novo : null))
                return true;
        return false;
    }

    private static void ReverterTroca(Component anterior, SlotInventario origem,
        XRGrabInteractable novo, System.Func<bool> reequipar)
    {
        if (anterior != null)
        {
            var destino = anterior.GetComponent<EstadoItemInventario>()?.slotAtual;
            if (destino == null || !destino.RetirarItemParaEquipamento(anterior.GetComponent<XRGrabInteractable>()) ||
                !reequipar())
                Debug.LogError("Falha ao restaurar a armadura anterior.", anterior);
        }
        if (origem == null) return;
        if (origem.RestaurarItemSalvoNoSlot(novo, false)) origem.FinalizarRestauracaoDoSave();
        else Debug.LogError("Falha ao devolver a armadura ao slot original.", novo);
    }

    private void ResolverReferencias()
    {
        if (avatar == null)
            avatar = GetComponentInChildren<AvatarBody>(true);

        if (avatar == null)
            avatar = FindFirstObjectByType<AvatarBody>();

        if (corpoAvatar == null && avatar != null)
            corpoAvatar = avatar.corpoAvatar;

        if (cabecaAvatar == null && avatar != null)
            cabecaAvatar = avatar.cabecaAvatar;

        if (maoEsquerda == null && avatar != null)
            maoEsquerda = avatar.maoEsquerdaAvatar;

        if (maoDireita == null && avatar != null)
            maoDireita = avatar.maoDireitaAvatar;

        if (inventario == null)
            inventario = GetComponentInChildren<InventarioVR>(true);

        if (inventario == null)
            inventario = FindFirstObjectByType<InventarioVR>();
    }

    private static SkinnedMeshRenderer EncontrarRendererConfigurado(LadoMaoEquipamento lado)
    {
        EquiparManoplas[] luvas = FindObjectsByType<EquiparManoplas>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < luvas.Length; i++)
        {
            if (luvas[i] != null && luvas[i].LadoMao == lado && luvas[i].RendererMao != null)
                return luvas[i].RendererMao;
        }

        return null;
    }
}
