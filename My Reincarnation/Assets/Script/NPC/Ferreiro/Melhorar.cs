using System;
using System.Collections;
using System.Globalization;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Painel "Melhorar" do Ferreiro: fortifica uma arma/escudo com um material.
/// - Slot (objeto): aceita apenas equipamentos melhoraveis (Espada, Equipamento arma, Machado, Picareta, Escudo).
/// - Slot (1) (item): aceita apenas os materiais da lista "materiaisAceitos".
/// - O valor so e debitado quando a melhoria da certo. O material e consumido no sucesso.
/// - O nivel fica guardado em MelhoriaItem (arquivo proprio, por instancia do item).
/// O script encontra os filhos do painel pelo nome, sem exigir configuracao no Inspector.
/// </summary>
public class Melhorar : MonoBehaviour
{
    [Header("Referencias (opcional: se vazio, busca pelo nome dos filhos)")]
    [SerializeField] private XRSocketInteractor socketObjeto;
    [SerializeField] private XRSocketInteractor socketItem;
    [SerializeField] private Button botaoAtualizar;
    [SerializeField] private TextMeshProUGUI textoValor;
    [SerializeField] private GameObject mensagemSemDinheiro;
    [SerializeField] private GameObject mensagemSucesso;
    [SerializeField] private GameObject mensagemFalhou;
    [SerializeField] private GameObject mensagemItemInvalido;

    [Header("Regras")]
    [Tooltip("Nomes dos itens aceitos como material de melhoria.")]
    [SerializeField] private string[] materiaisAceitos = { "Metallic Rock" };
    [Min(1)] [SerializeField] private int nivelMaximo = 5;
    [Tooltip("Custo em REIN multiplicado pelo nivel de destino (nivel 1 = 1x, nivel 2 = 2x...).")]
    [Min(0f)] [SerializeField] private float custoBaseRein = 0.5f;
    [Range(0f, 1f)] [SerializeField] private float chanceSucesso = 1f;
    [Min(0.5f)] [SerializeField] private float tempoMensagem = 2.5f;

    private const long UnidadesPorRein = 100000L;

    private StatusPlayer statusPlayer;
    private FiltroSocket filtroObjeto;
    private FiltroSocket filtroMaterial;
    private bool resolvido;
    private bool emAndamento;
    private float ultimoClique = -10f;
    private bool botaoLigado;
    private Coroutine rotinaMensagem;

    private sealed class FiltroSocket : IXRSelectFilter, IXRHoverFilter
    {
        private readonly Func<Transform, bool> aceita;
        public FiltroSocket(Func<Transform, bool> aceita) { this.aceita = aceita; }
        public bool canProcess => true;
        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            return interactable != null && interactable.transform != null && aceita(interactable.transform);
        }
        public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable interactable)
        {
            return interactable != null && interactable.transform != null && aceita(interactable.transform);
        }
    }

    private void Awake()
    {
        Resolver();
    }

    private void OnEnable()
    {
        Resolver();
        filtroObjeto = filtroObjeto ?? new FiltroSocket(AceitaObjeto);
        filtroMaterial = filtroMaterial ?? new FiltroSocket(AceitaMaterial);
        RegistrarSocket(socketObjeto, filtroObjeto);
        RegistrarSocket(socketItem, filtroMaterial);
        LigarBotao();
        EsconderMensagens();
        AtualizarPreco();
    }

    private void OnDisable()
    {
        DesregistrarSocket(socketObjeto, filtroObjeto);
        DesregistrarSocket(socketItem, filtroMaterial);
        EsconderMensagens();
        emAndamento = false;
    }

    // ===================== Montagem =====================

    private void Resolver()
    {
        if (resolvido) return;
        resolvido = true;

        Transform[] filhos = GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < filhos.Length; i++)
        {
            Transform t = filhos[i];
            if (t == transform) continue;
            string n = Normalizar(t.name);

            if (socketObjeto == null && n == "slot") socketObjeto = t.GetComponent<XRSocketInteractor>();
            else if (socketItem == null && n == "slot (1)") socketItem = t.GetComponent<XRSocketInteractor>();

            if (botaoAtualizar == null && n == "button atualizar") botaoAtualizar = t.GetComponent<Button>();
            if (textoValor == null && n == "valor a pagar texto") textoValor = t.GetComponent<TextMeshProUGUI>();

            if (t.GetComponent<TMP_Text>() == null) continue;
            if (mensagemSemDinheiro == null && n.Contains("dinheiro")) mensagemSemDinheiro = t.gameObject;
            else if (mensagemSucesso == null && n.Contains("sucesso")) mensagemSucesso = t.gameObject;
            else if (mensagemFalhou == null && n == "falhou") mensagemFalhou = t.gameObject;
            else if (mensagemItemInvalido == null && n.Contains("valido")) mensagemItemInvalido = t.gameObject;
        }

        if (socketObjeto == null || socketItem == null)
        {
            // Fallback: o socket mais a esquerda e o objeto, o outro e o item.
            XRSocketInteractor[] sockets = GetComponentsInChildren<XRSocketInteractor>(true);
            if (sockets.Length >= 2)
            {
                XRSocketInteractor a = sockets[0], b = sockets[1];
                if (b.transform.localPosition.x < a.transform.localPosition.x) { var tmp = a; a = b; b = tmp; }
                if (socketObjeto == null) socketObjeto = a;
                if (socketItem == null) socketItem = b;
            }
        }

        if (socketObjeto == null || socketItem == null)
            Debug.LogWarning("[Melhorar] Sockets do painel nao encontrados (esperado: filhos 'Slot' e 'Slot (1)').", this);
    }

    private void LigarBotao()
    {
        if (botaoAtualizar == null || botaoLigado) return;
        botaoLigado = true;

        botaoAtualizar.interactable = true;
        botaoAtualizar.onClick.AddListener(TentarAtualizar);

        // Botao fisico VR (hover + botao do controle), igual aos outros botoes do Ferreiro.
        XRSimpleInteractable interagivel = botaoAtualizar.GetComponent<XRSimpleInteractable>();
        BotaoMissao botaoMissao = botaoAtualizar.GetComponent<BotaoMissao>();
        if (interagivel != null && botaoMissao != null)
        {
            FieldInfo campo = typeof(BotaoMissao).GetField("aoConfirmar", BindingFlags.Instance | BindingFlags.NonPublic);
            UnityEvent evento = campo != null ? campo.GetValue(botaoMissao) as UnityEvent : null;
            if (evento != null)
            {
                evento.RemoveListener(TentarAtualizar);
                evento.AddListener(TentarAtualizar);
            }
            interagivel.enabled = true;
            botaoMissao.enabled = true;
        }
    }

    private void RegistrarSocket(XRSocketInteractor socket, FiltroSocket filtro)
    {
        if (socket == null || filtro == null) return;
        DesregistrarSocket(socket, filtro);
        socket.selectFilters.Add(filtro);
        socket.hoverFilters.Add(filtro);
        socket.selectEntered.AddListener(AoMudarSocket);
        socket.selectExited.AddListener(AoMudarSocket);
    }

    private void DesregistrarSocket(XRSocketInteractor socket, FiltroSocket filtro)
    {
        if (socket == null) return;
        if (filtro != null)
        {
            socket.selectFilters.Remove(filtro);
            socket.hoverFilters.Remove(filtro);
        }
        socket.selectEntered.RemoveListener(AoMudarSocket);
        socket.selectExited.RemoveListener(AoMudarSocket);
    }

    private void AoMudarSocket(BaseInteractionEventArgs args)
    {
        AtualizarPreco();
    }

    // ===================== Validacao =====================

    private static Component ObterEquipamento(Transform raiz)
    {
        if (raiz == null) return null;
        Component c = raiz.GetComponentInChildren<Espada>(true);
        if (c != null) return c;
        c = raiz.GetComponentInChildren<Machado>(true);
        if (c != null) return c;
        c = raiz.GetComponentInChildren<Picareta>(true);
        if (c != null) return c;
        c = raiz.GetComponentInChildren<Escudo>(true);
        if (c != null) return c;
        Equipamento eq = raiz.GetComponentInChildren<Equipamento>(true);
        // Equipamento so e melhoravel quando e arma (o escudo generico nao usa o bonus).
        if (eq != null && eq.ObterDano() > 0f) return eq;
        return null;
    }

    private static bool PodeMelhorar(Transform raiz)
    {
        Component equip = ObterEquipamento(raiz);
        return equip != null && equip.GetComponentInParent<ItemPersistente>(true) != null;
    }

    private bool AceitaObjeto(Transform t) { return PodeMelhorar(t); }

    private bool AceitaMaterial(Transform t) { return MaterialValido(t); }

    private bool MaterialValido(Transform t)
    {
        if (t == null || materiaisAceitos == null) return false;
        string nome = NormalizarNomeItem(NomeDoItem(t));
        if (string.IsNullOrEmpty(nome)) return false;
        for (int i = 0; i < materiaisAceitos.Length; i++)
            if (NormalizarNomeItem(materiaisAceitos[i]) == nome) return true;
        return false;
    }

    private static string NomeDoItem(Transform t)
    {
        ItemInventarioDados dados = t.GetComponent<ItemInventarioDados>() ?? t.GetComponentInChildren<ItemInventarioDados>(true);
        if (dados != null && !string.IsNullOrWhiteSpace(dados.NomeItem)) return dados.NomeItem;
        ItemPersistente pers = t.GetComponent<ItemPersistente>() ?? t.GetComponentInChildren<ItemPersistente>(true);
        if (pers != null && !string.IsNullOrWhiteSpace(pers.ObterNomeItem())) return pers.ObterNomeItem();
        return t.name;
    }

    private static string NormalizarNomeItem(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome)) return string.Empty;
        string n = SlotInventario.LimparNomeItem(nome);
        int p = n.LastIndexOf(" (", StringComparison.Ordinal);
        if (p > 0 && n.EndsWith(")", StringComparison.Ordinal))
        {
            string meio = n.Substring(p + 2, n.Length - p - 3);
            if (int.TryParse(meio, NumberStyles.None, CultureInfo.InvariantCulture, out _)) n = n.Substring(0, p);
        }
        return n.Trim().ToLowerInvariant();
    }

    private static string Normalizar(string s)
    {
        if (string.IsNullOrEmpty(s)) return string.Empty;
        string d = s.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(d.Length);
        for (int i = 0; i < d.Length; i++)
            if (CharUnicodeInfo.GetUnicodeCategory(d[i]) != UnicodeCategory.NonSpacingMark) sb.Append(d[i]);
        return sb.ToString();
    }

    // ===================== Preco =====================

    private long CalcularCusto(int nivelDestino)
    {
        double rein = Math.Max(0d, custoBaseRein) * Math.Max(1, nivelDestino);
        double unidades = Math.Round(rein * UnidadesPorRein);
        if (double.IsNaN(unidades) || double.IsInfinity(unidades) || unidades > long.MaxValue) return long.MaxValue;
        return (long)unidades;
    }

    private void AtualizarPreco()
    {
        if (textoValor == null) return;
        long custo = 0;
        var obj = socketObjeto != null ? socketObjeto.firstInteractableSelected : null;
        if (obj != null)
        {
            Component equip = ObterEquipamento(obj.transform);
            ItemPersistente pers = equip != null ? equip.GetComponentInParent<ItemPersistente>(true) : null;
            if (pers != null)
            {
                int nivel = MelhoriaItem.ObterNivel(pers.ObterInstanciaIdSemGerar());
                if (nivel < nivelMaximo) custo = CalcularCusto(nivel + 1);
            }
        }
        textoValor.text = (custo / (double)UnidadesPorRein).ToString("F2");
    }

    // ===================== Acao =====================

    public void TentarAtualizar()
    {
        if (emAndamento || !isActiveAndEnabled) return;
        if (Time.unscaledTime - ultimoClique < 0.4f) return;
        ultimoClique = Time.unscaledTime;
        emAndamento = true;

        SaveManager save = SaveManager.Instancia;
        save?.IniciarOperacaoCritica();
        CarteiraReinPlayer carteira = null;
        long pago = 0;
        string idItem = null;
        int nivelAnterior = 0;
        bool nivelAlterado = false;
        bool concluido = false;
        bool erro = false;

        try
        {
            EsconderMensagens();

            var selObjeto = socketObjeto != null ? socketObjeto.firstInteractableSelected : null;
            var selMaterial = socketItem != null ? socketItem.firstInteractableSelected : null;
            if (selObjeto == null || selMaterial == null) { Mostrar(mensagemItemInvalido); return; }

            Component equip = ObterEquipamento(selObjeto.transform);
            ItemPersistente pers = equip != null ? equip.GetComponentInParent<ItemPersistente>(true) : null;
            if (pers == null || !MaterialValido(selMaterial.transform)) { Mostrar(mensagemItemInvalido); return; }

            idItem = pers.ObterInstanciaId();
            if (string.IsNullOrEmpty(idItem)) { Mostrar(mensagemItemInvalido); return; }
            nivelAnterior = MelhoriaItem.ObterNivel(idItem);
            if (nivelAnterior >= nivelMaximo) { Mostrar(mensagemItemInvalido); return; }

            if (statusPlayer == null) statusPlayer = FindFirstObjectByType<StatusPlayer>();
            carteira = statusPlayer != null ? statusPlayer.ObterCarteiraRein() : null;
            if (carteira == null) { erro = true; return; }

            long custo = CalcularCusto(nivelAnterior + 1);
            if (carteira.ReinUnidades < custo) { Mostrar(mensagemSemDinheiro); return; }

            // Sorteio da chance: falha nao cobra e nao consome nada.
            if (UnityEngine.Random.value > chanceSucesso) { Mostrar(mensagemFalhou); return; }

            if (custo > 0 && !carteira.TentarRemoverReinUnidades(custo)) { Mostrar(mensagemSemDinheiro); return; }
            pago = custo;

            if (!MelhoriaItem.DefinirNivel(idItem, nivelAnterior + 1))
                throw new InvalidOperationException("Nao foi possivel gravar o nivel de melhoria.");
            nivelAlterado = true;

            ConsumirMaterial(selMaterial);

            concluido = true;
            Mostrar(mensagemSucesso);
        }
        catch (Exception e)
        {
            erro = true;
            Debug.LogError("[Melhorar] " + e, this);
        }
        finally
        {
            try
            {
                if (!concluido)
                {
                    try { if (nivelAlterado) MelhoriaItem.DefinirNivel(idItem, nivelAnterior); }
                    finally { if (pago > 0 && carteira != null) carteira.AdicionarReinUnidades(pago); }
                    if (erro) Mostrar(mensagemFalhou);
                }
            }
            finally
            {
                save?.FinalizarOperacaoCritica();
                emAndamento = false;
                AtualizarPreco();
            }
        }
    }

    private void ConsumirMaterial(IXRSelectInteractable material)
    {
        GameObject go = material.transform.gameObject;
        if (socketItem != null && socketItem.interactionManager != null)
            socketItem.interactionManager.SelectExit(socketItem, material);

        ItemPersistente pers = go.GetComponent<ItemPersistente>() ?? go.GetComponentInChildren<ItemPersistente>(true);
        if (pers != null) pers.RegistrarConsumoPermanente();
        go.SetActive(false);
        Destroy(go);
    }

    // ===================== Mensagens =====================

    private void EsconderMensagens()
    {
        if (rotinaMensagem != null) { StopCoroutine(rotinaMensagem); rotinaMensagem = null; }
        if (mensagemSemDinheiro != null) mensagemSemDinheiro.SetActive(false);
        if (mensagemSucesso != null) mensagemSucesso.SetActive(false);
        if (mensagemFalhou != null) mensagemFalhou.SetActive(false);
        if (mensagemItemInvalido != null) mensagemItemInvalido.SetActive(false);
    }

    private void Mostrar(GameObject mensagem)
    {
        if (mensagem == null) return;
        mensagem.SetActive(true);
        if (rotinaMensagem != null) StopCoroutine(rotinaMensagem);
        rotinaMensagem = StartCoroutine(EsconderDepois(mensagem));
    }

    private IEnumerator EsconderDepois(GameObject mensagem)
    {
        yield return new WaitForSecondsRealtime(tempoMensagem);
        if (mensagem != null) mensagem.SetActive(false);
        rotinaMensagem = null;
    }
}
