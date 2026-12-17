using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public class SaveManager : MonoBehaviour
{
    public static SaveManager Instancia { get; private set; }
    private const string TipoObjetoItemPersistente = "ItemPersistente";
    private const string PrefixoObjetoItemPersistente = "ITEM_";
    private const string IdPlayerNormal = "28c25074cd1643a88d63978ecae02b91";
    private const string IdPlayerCorpoInteiro = "e8faaf686b9d47c4abf36a49161aed61";
    private readonly List<KeyValuePair<ItemPersistente, string>> equipamentosParaRestaurar = new List<KeyValuePair<ItemPersistente, string>>();
    private readonly Dictionary<string, SceneObjectSaveData> registrosCenaIsolados = new Dictionary<string, SceneObjectSaveData>();

    [Header("Configuracao")]
    [SerializeField] private bool autoCarregar = true;
    [SerializeField] private bool salvarAoSair = true;
    [SerializeField] private bool debugSave = false;
    [SerializeField] private string nomeArquivoSave = "save_teste.json";
    [Tooltip("Nao e seguranca real. Apenas dificulta leitura casual do JSON.")]
    [SerializeField] private bool usarBase64 = false;

    [Header("Player")]
    [SerializeField] private Transform player;
    [SerializeField] private bool salvarPosicaoPlayer = true;
    [SerializeField] private bool salvarRotacaoPlayer = true;
    private Pose? spawnPlayer;
    private Pose? ultimaPoseValidaPlayer;
    private Transform jogadorMonitorado;
    private float proximaAmostraPose;

    [Header("Inventario")]
    [SerializeField] private bool salvarInventario = true;
    [SerializeField, HideInInspector] private ConfiguracaoReposicaoCena[] originaisComReposicao;
    [SerializeField, HideInInspector] private ConfiguracaoReposicaoCena[] reposicaoDeCenaFallback;

    private readonly Dictionary<string, ItemComReposicao> itensComReposicao = new Dictionary<string, ItemComReposicao>();
    private float proximaVerificacaoReposicao;

    [Serializable]
    private sealed class ConfiguracaoReposicaoCena
    {
        public ItemPersistente original;
        public string origem;
        public GameObject prefab;
    }

    private sealed class ItemComReposicao
    {
        public ItemPersistente atual;
        public GameObject prefab;
        public string instanciaId;
        public string nome;
        public Vector3 posicao;
        public Quaternion rotacao;
        public Vector3 escalaMundo;
    }

    private readonly HashSet<string> removidosPermanentemente = new HashSet<string>();
    private readonly Dictionary<string, ItemPersistente> originaisCena = new Dictionary<string, ItemPersistente>();
    private Scene cenaDosOriginais;
    private bool originaisRegistrados;
    public void RegistrarRemocaoPermanente(string id)
    {
        if (EstadoCarregamento != EstadoCarga.EmAndamento && ItemPersistente.InstanciaIdEhGuidValido(id) &&
            !itensComReposicao.ContainsKey(id))
            removidosPermanentemente.Add(id);
    }
    private void RegistrarOriginaisCena()
    {
        if (originaisRegistrados) return;
        originaisRegistrados = true;
        cenaDosOriginais = gameObject.scene;
        foreach (var item in FindObjectsByType<ItemPersistente>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (item.gameObject.scene != cenaDosOriginais) continue;
            string chave = item.gameObject.scene.path;
            for (Transform t = item.transform; t != null; t = t.parent)
                chave += "/" + t.name + "[" + t.GetSiblingIndex() + "]";
            string id = item.OrigemCenaId;
            if (ItemPersistente.InstanciaIdEhGuidValido(id))
            { if (!item.PossuiRespawnIntencional()) originaisCena[id] = item; continue; }
            id = item.ObterInstanciaIdSemGerar();
            if (item.InstanciaIdFoiGeradoEmRuntime() || string.IsNullOrEmpty(id))
                id = Hash128.Compute("OrigemCena:" + chave).ToString();
            item.DefinirOrigemCena(id);
            if (!item.PossuiRespawnIntencional()) originaisCena[id] = item;
        }
        RegistrarItensComReposicao();
    }

    private void RegistrarItensComReposicao()
    {
        RegistrarItensComReposicao(originaisComReposicao);
        RegistrarItensComReposicao(reposicaoDeCenaFallback);
        if (debugSave && itensComReposicao.Count > 0)
            Debug.Log("[SaveManager] Originais da cena com reposicao: " + itensComReposicao.Count, this);
    }

    private void RegistrarItensComReposicao(ConfiguracaoReposicaoCena[] configuracoes)
    {
        if (configuracoes == null) return;
        foreach (ConfiguracaoReposicaoCena configuracao in configuracoes)
        {
            ItemPersistente original = configuracao?.original;
            if (original == null && !string.IsNullOrEmpty(configuracao?.origem))
                originaisCena.TryGetValue(configuracao.origem, out original);
            if (original == null || original.PossuiRespawnIntencional()) continue;
            string id = original.OrigemCenaId;
            if (string.IsNullOrEmpty(id) || itensComReposicao.ContainsKey(id)) continue;

            GameObject prefab = configuracao.prefab;
            if (prefab == null || prefab.scene.IsValid() ||
                !prefab.TryGetComponent(out ItemPersistente modelo) ||
                !modelo.CorrespondeAoItemId(original.ObterTipoItemId()))
            {
                Debug.LogWarning("[SaveManager] Prefab de reposicao indisponivel: " + original.name, original);
                continue;
            }

            Transform origem = original.transform;
            itensComReposicao.Add(id, new ItemComReposicao
            {
                atual = original,
                prefab = prefab,
                instanciaId = original.ObterInstanciaId(),
                nome = original.name,
                posicao = origem.position,
                rotacao = origem.rotation,
                escalaMundo = origem.lossyScale
            });
        }
    }

    private void ReporOriginaisDestruidos()
    {
        if (itensComReposicao.Count == 0 || operacoesCriticas > 0 || !cenaDosOriginais.isLoaded ||
            Time.unscaledTime < proximaVerificacaoReposicao ||
            (EstadoCarregamento != EstadoCarga.Concluido && EstadoCarregamento != EstadoCarga.SessaoNova))
            return;

        proximaVerificacaoReposicao = Time.unscaledTime + 0.5f;
        foreach (var par in itensComReposicao)
        {
            ItemComReposicao item = par.Value;
            if (item.atual != null) continue;

            GameObject reposicao = Instantiate(item.prefab, item.posicao, item.rotacao);
            if (reposicao.scene != cenaDosOriginais)
                SceneManager.MoveGameObjectToScene(reposicao, cenaDosOriginais);
            reposicao.name = item.nome;
            item.atual = reposicao.GetComponent<ItemPersistente>();
            item.atual.DefinirInstanciaId(item.instanciaId);
            item.atual.DefinirOrigemCena(par.Key);
            EscalaVisualEquipamento.AplicarNoMundo(reposicao.transform, item.escalaMundo);
            originaisCena[par.Key] = item.atual;
            SolicitarSalvamentoInventario();
        }
    }
    private List<string> CapturarRemocoesPermanentes()
    {
        if (cenaDosOriginais.isLoaded)
            foreach (var par in originaisCena)
                if (par.Value == null && !itensComReposicao.ContainsKey(par.Key))
                    removidosPermanentemente.Add(par.Key);
        return new List<string>(removidosPermanentemente);
    }
    private void AplicarRemocoesPermanentes(SaveData data)
    {
        foreach (var item in FindObjectsByType<ItemPersistente>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (!item.PossuiRespawnIntencional() && !string.IsNullOrEmpty(item.OrigemCenaId) &&
                data.itensRemovidosPermanentemente != null && data.itensRemovidosPermanentemente.Contains(item.OrigemCenaId))
            { item.gameObject.SetActive(false); remocoesDuranteCarga.Add(item.gameObject); }
    }
    private InventarioSaveAdapter adapterEmConfirmacao;
    private void ConfirmarRemocoesPermanentes(SaveData data)
    {
        removidosPermanentemente.Clear();
        if (data.itensRemovidosPermanentemente != null) removidosPermanentemente.UnionWith(data.itensRemovidosPermanentemente);
        // Originais substituidos pela carga nao significam consumo. Reassocia as copias pelo ID de origem.
        var vivos = FindObjectsByType<ItemPersistente>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var id in new List<string>(originaisCena.Keys))
        {
            originaisCena[id] = null;
            foreach (var item in vivos)
                if (item.OrigemCenaId == id && !(adapterEmConfirmacao != null && adapterEmConfirmacao.SeraDescartadoNaConfirmacao(item.gameObject)) && (remocoesDuranteCarga == null || !remocoesDuranteCarga.Contains(item.gameObject)))
                { originaisCena[id] = item; break; }
            if (originaisCena[id] == null && !removidosPermanentemente.Contains(id)) originaisCena.Remove(id);
        }
    }
    private int operacoesCriticas;
    internal void IniciarOperacaoCritica() { operacoesCriticas++; }
    internal void FinalizarOperacaoCritica() { operacoesCriticas = Math.Max(0, operacoesCriticas - 1); }
    private List<GameObject> remocoesDuranteCarga;
    private readonly List<ISalvavel> objetosRegistrados = new List<ISalvavel>();

    public enum EstadoCarga { NaoIniciado, EmAndamento, Concluido, Falhou, RecuperacaoNecessaria, SessaoNova }
    public EstadoCarga EstadoCarregamento { get; private set; } = EstadoCarga.NaoIniciado;
    public string UltimoDiagnosticoCarga { get; private set; }
    public string ArquivoCarregado { get; private set; }

    public void NotificarFalhaRestauracao(string motivo)
    {
        EstadoCarregamento = EstadoCarga.RecuperacaoNecessaria;
        UltimoDiagnosticoCarga = motivo;
        Debug.LogError("[SaveManager] Salvamento bloqueado: " + motivo);
    }

    [Serializable]
    private class EnvelopeValidacao
    {
        public string versaoSave;
        public string dataSave;
        public PlayerSaveData player;
        public List<InventorySaveData> inventario;
        public List<SceneObjectSaveData> objetosCena;
        public List<string> itensRemovidosPermanentemente;
    }

    private string CaminhoSave
    {
        get
        {
            string arquivo = string.IsNullOrWhiteSpace(nomeArquivoSave)
                ? "save_teste.json"
                : nomeArquivoSave.Trim();

            return Path.Combine(Application.persistentDataPath, arquivo);
        }
    }

    private void Awake()
    {
        if (Instancia != null && Instancia != this)
        {
            { }
            Destroy(gameObject);
            return;
        }

        Instancia = this;
    }

    private void Start()
    {
        RegistrarOriginaisCena();
        RegistrarObjetosSalvaveisNaCena();
        Transform playerNaCena = ResolverTransformPlayer(ResolverStatusPlayer());
        jogadorMonitorado = playerNaCena;
        if (playerNaCena != null)
            spawnPlayer = new Pose(playerNaCena.position, playerNaCena.rotation);

        if (EstadoCarregamento != EstadoCarga.NaoIniciado) return;
        if (!ArquivoSaveSeguro.ExisteAlgumaGeracao(CaminhoSave))
            EstadoCarregamento = EstadoCarga.SessaoNova;
        else if (autoCarregar)
            CarregarJogo();
    }

    private bool salvamentoInventarioPendente;
    private float instanteSalvarInventario;

    public void SolicitarSalvamentoInventario()
    {
        if (EstadoCarregamento != EstadoCarga.Concluido && EstadoCarregamento != EstadoCarga.SessaoNova)
            return;
        salvamentoInventarioPendente = true;
        instanteSalvarInventario = Time.unscaledTime + 1f;
    }

    private void Update()
    {
        ReporOriginaisDestruidos();
        if (jogadorMonitorado != null && Time.unscaledTime >= proximaAmostraPose &&
            (EstadoCarregamento == EstadoCarga.Concluido || EstadoCarregamento == EstadoCarga.SessaoNova))
        {
            proximaAmostraPose = Time.unscaledTime + 0.5f;
            ultimaPoseValidaPlayer = ObterPoseComChao(jogadorMonitorado) ?? ultimaPoseValidaPlayer;
        }

        if (!salvamentoInventarioPendente || Time.unscaledTime < instanteSalvarInventario || operacoesCriticas > 0)
            return;
        salvamentoInventarioPendente = false;
        // Usa o mesmo bloqueio e a escrita segura dos saves manuais/Pause/Quit.
        SalvarJogo();
    }

    private void OnApplicationQuit()
    {
        if (salvarAoSair)
            SalvarJogo();
    }

    private void OnApplicationPause(bool pausado)
    {
        if (pausado && salvarAoSair)
            SalvarJogo();
    }

    private void OnDestroy()
    {
        if (Instancia == this)
            Instancia = null;
    }

    [ContextMenu("Salvar Jogo")]
    public void SalvarJogo()
    {
        // Inclui chamadas automaticas de missoes e chamadas manuais: nenhuma pode contornar uma falha.
        if (operacoesCriticas > 0 || Instancia != this || (EstadoCarregamento != EstadoCarga.Concluido && EstadoCarregamento != EstadoCarga.SessaoNova))
        {
            Debug.LogWarning("[SaveManager] Save nao gravado. Estado: " + EstadoCarregamento);
            return;
        }
        try
        {
            RegistrarObjetosSalvaveisNaCena();
            SaveData data = new SaveData
            {
                versaoSave = SaveData.VersaoAtual,
                itensRemovidosPermanentemente = CapturarRemocoesPermanentes(),
                dataSave = DateTime.Now.ToString("O"),
                player = CriarPlayerSaveData(validarPosicao: true),
                inventario = salvarInventario ? CapturarInventarioAtual() : new List<InventorySaveData>(),
                objetosCena = CapturarObjetosCena(),
                cogumelosPendentes = new List<RespawnNatureza.EstadoPontoCogumelo>(),
                missoes = CapturarMissoes()
            };
            string json = JsonUtility.ToJson(data, true);
            string conteudo = usarBase64 ? Convert.ToBase64String(Encoding.UTF8.GetBytes(json)) : json;
            EscreverArquivoSaveSeguro(CaminhoSave, conteudo);
        }
        catch (Exception erro)
        {
            Debug.LogError($"[SaveManager] Save nao confirmado; geracoes existentes preservadas: {erro}");
        }
    }

    [ContextMenu("Carregar Jogo")]
    public void CarregarJogo()
    {
        if (Instancia != this || EstadoCarregamento == EstadoCarga.EmAndamento) return;
        // Ausencia de arquivo apos uma falha nao autoriza sobrescrita/novo jogo implicitamente.
        if (!ArquivoSaveSeguro.ExisteAlgumaGeracao(CaminhoSave))
        {
            if (EstadoCarregamento == EstadoCarga.NaoIniciado) EstadoCarregamento = EstadoCarga.SessaoNova;
            return;
        }
        RegistrarOriginaisCena();
        EstadoCarregamento = EstadoCarga.EmAndamento;
        ArquivoCarregado = null;
        InventarioSaveAdapter adapterCarga = null;
        var recuperacoes = new List<RecuperacaoItemCarga>();
        var recuperarMundo = new List<Action>();
        var existentes = new HashSet<ItemPersistente>(FindObjectsByType<ItemPersistente>(FindObjectsInactive.Include, FindObjectsSortMode.None));
        PlayerSaveData playerAnterior = null;
        bool iniciouAplicacao = false;
        GerenciadorEquipamentosPlayer gerenciadorEquipamentos = null;
        Action recuperarEquipamentos = null;
        equipamentosParaRestaurar.Clear();
        var isolamentoAnterior = new Dictionary<string, SceneObjectSaveData>(registrosCenaIsolados);
        var remocoesAnteriores = new HashSet<string>(removidosPermanentemente);
        var originaisAnteriores = new Dictionary<string, ItemPersistente>(originaisCena);
        remocoesDuranteCarga = new List<GameObject>();
        try
        {
            gerenciadorEquipamentos = ResolverGerenciadorEquipamentos();
            recuperarEquipamentos = gerenciadorEquipamentos != null ? gerenciadorEquipamentos.CapturarRecuperacaoEquipamentos() : null;
            foreach (var item in existentes) recuperacoes.Add(new RecuperacaoItemCarga(item));
            playerAnterior = CriarPlayerSaveData();
            RegistrarObjetosSalvaveisNaCena();
            foreach (var objeto in objetosRegistrados)
            {
                if (ObjetoEhNulo(objeto) || ObjetoPossuiItemPersistente(objeto)) continue;
                // Os implementadores atuais sao componentes de cena com snapshot reversivel.
                if (!(objeto is MonoBehaviour componente))
                    throw new InvalidOperationException("Objeto salvavel sem recuperacao de componente: " + objeto.ObterId());
                var snapshot = new RecuperacaoItemCarga(componente);
                recuperarMundo.Add(snapshot.Restaurar);
            }
            foreach (var gerenciador in FindObjectsByType<GerenciadorMissoes>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                recuperarMundo.Add(gerenciador.CapturarRecuperacaoSave());
            var respawnAntes = RespawnNatureza.Instancia;
            if (respawnAntes != null)
            {
                var pendentesAntes = respawnAntes.CapturarPontosPendentes();
                recuperarMundo.Add(() => respawnAntes.RestaurarPontosPendentes(pendentesAntes));
            }
            SaveData escolhido = null;
            var falhas = new List<string>();
            foreach (string caminho in ArquivoSaveSeguro.Candidatos(CaminhoSave))
            {
                if (!File.Exists(caminho)) continue;
                try
                {
                    SaveData candidato = InterpretarEValidarSave(File.ReadAllText(caminho, Encoding.UTF8));
                    ValidarAplicacao(candidato);
                    escolhido = candidato;
                    ArquivoCarregado = caminho;
                    break;
                }
                catch (Exception ex) { falhas.Add(caminho + ": " + ex.Message); }
            }
            if (escolhido == null)
                throw new InvalidDataException("Nenhuma geracao pode ser carregada. " + string.Join(" | ", falhas));

            // Nao tenta outro backup depois de iniciar mutacoes na cena.
            iniciouAplicacao = true;
            registrosCenaIsolados.Clear();
            gerenciadorEquipamentos?.PrepararRestauracaoEquipamentos();
            if (salvarInventario)
            {
                adapterCarga = EncontrarInventarioSalvavel() as InventarioSaveAdapter;
                string erroCarga = "Adapter indisponivel.";
                if (adapterCarga == null || !adapterCarga.TentarCarregarInventario(escolhido.inventario, out erroCarga, true))
                    throw new InvalidOperationException(adapterCarga == null ? "Adapter indisponivel." : erroCarga);
            }
            RestaurarObjetosCena(escolhido.objetosCena, ExtrairInstanciaIdsInventario(escolhido.inventario));
            RestaurarPosicaoDaSessao(escolhido);
            foreach (var equipamento in equipamentosParaRestaurar)
                gerenciadorEquipamentos.RestaurarEquipamentoVestido(equipamento.Key, equipamento.Value);
            // HP/MP so sao sincronizados depois de recuperar os bonus vestidos.
            var statusRestaurado = ResolverStatusPlayer();
            if (statusRestaurado != null) RestaurarStatusPlayer(statusRestaurado, escolhido.player);
            RestaurarMissoes(escolhido.missoes);
            RespawnNatureza.Instancia?.RestaurarPontosPendentes(new List<RespawnNatureza.EstadoPontoCogumelo>());
            if (EstadoCarregamento != EstadoCarga.EmAndamento)
                throw new InvalidOperationException("Um componente informou falha durante a aplicacao.");
            AplicarRemocoesPermanentes(escolhido);
            adapterEmConfirmacao = adapterCarga;
            ConfirmarRemocoesPermanentes(escolhido);
            adapterEmConfirmacao = null;
            adapterCarga?.ConfirmarCargaGlobal();
            foreach (var objeto in remocoesDuranteCarga)
                if (objeto != null) { objeto.SetActive(false); Destroy(objeto); }
            // So a carga confirmada pode substituir a instancia original pelo item restaurado.
            foreach (var par in itensComReposicao)
                if (originaisCena.TryGetValue(par.Key, out ItemPersistente restaurado))
                    par.Value.atual = restaurado;
            Transform playerCarregado = ResolverTransformPlayer(ResolverStatusPlayer());
            if (playerCarregado != null)
                ultimaPoseValidaPlayer = ObterPoseComChao(playerCarregado);
            EstadoCarregamento = EstadoCarga.Concluido;
            if (registrosCenaIsolados.Count > 0)
                Debug.LogWarning("[SaveManager] " + registrosCenaIsolados.Count + " registros antigos de cena foram isolados. Dados preservados no save; nenhuma copia recriada.", this);
            UltimoDiagnosticoCarga = "Carga concluida: " + ArquivoCarregado;
            Debug.Log("[SaveManager] " + UltimoDiagnosticoCarga +
                (falhas.Count > 0 ? ". Recuperacao; originais preservados. " + string.Join(" | ", falhas) : ""));
        }
        catch (Exception erro)
        {
            registrosCenaIsolados.Clear(); foreach (var par in isolamentoAnterior) registrosCenaIsolados.Add(par.Key, par.Value);
            removidosPermanentemente.Clear(); removidosPermanentemente.UnionWith(remocoesAnteriores);
            originaisCena.Clear(); foreach (var par in originaisAnteriores) originaisCena.Add(par.Key, par.Value);
            if (iniciouAplicacao)
            {
                try { LiberarEquipamentosDaCarga(); }
                catch (Exception rollback) { Debug.LogError("Limpeza de equipamento parcial incompleta: " + rollback); }
                try { gerenciadorEquipamentos?.PrepararRestauracaoEquipamentos(); }
                catch (Exception rollback) { Debug.LogError("Recuperacao de equipamentos incompleta: " + rollback); }
                try { adapterCarga?.RecuperarCargaGlobal(); }
                catch (Exception rollback) { Debug.LogError("Recuperacao do inventario incompleta: " + rollback); }
                for (int i = recuperarMundo.Count - 1; i >= 0; i--)
                    try { recuperarMundo[i](); }
                    catch (Exception rollback) { Debug.LogError("Recuperacao do mundo incompleta: " + rollback); }
                foreach (var estado in recuperacoes)
                    try { estado.Restaurar(); }
                    catch (Exception rollback) { Debug.LogError("Recuperacao de item incompleta: " + rollback); }
                foreach (var item in FindObjectsByType<ItemPersistente>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (!existentes.Contains(item)) { item.gameObject.SetActive(false); Destroy(item.gameObject); }
                try { recuperarEquipamentos?.Invoke(); }
                catch (Exception rollback) { Debug.LogError("Recuperacao de equipamentos incompleta: " + rollback); }
                try { if (playerAnterior != null) RestaurarPlayer(playerAnterior); }
                catch (Exception rollback) { Debug.LogError("Recuperacao do player incompleta: " + rollback); }
            }
            EstadoCarregamento = EstadoCarga.Falhou;
            NotificarFalhaRestauracao(erro.Message);
        }
        finally { remocoesDuranteCarga = null; adapterEmConfirmacao = null; equipamentosParaRestaurar.Clear(); }
    }

    // Ao substituir um objeto persistente na cena, mantenha seu GUID. Se o GUID
    // ja mudou em uma versao distribuida, registre a equivalencia comprovada aqui.
    private static string MigrarIdDeCena(string id)
    {
        // Espada Velha: a instancia original foi substituida na Cena Principal.
        const string antigo = "f8ee83d9ac5d4bd69cb971888e30026a";
        const string atual = "f09185d4714d45f2af607752e4e3c160";
        if (id == antigo) return atual;
        if (id == PrefixoObjetoItemPersistente + antigo) return PrefixoObjetoItemPersistente + atual;
        // Picareta Velha: mesmo prefab, com novo GUID de instancia na Cena Principal.
        const string picaretaAntiga = "49cb6bab3398496282f3f396234f2cd5";
        const string picaretaAtual = "b9afb90146184630a64ce9f0b8fb9144";
        if (id == picaretaAntiga) return picaretaAtual;
        if (id == PrefixoObjetoItemPersistente + picaretaAntiga) return PrefixoObjetoItemPersistente + picaretaAtual;
        // Cajado de Ferro: a origem dos saves antigos corresponde ao unico exemplar
        // do mesmo prefab na Cena Principal. O ID individual do item continua separado.
        const string cajadoAntigo = "1e67eb9f32f09d1e68e6eb735180dee1";
        const string cajadoIntermediario = "fdb340162b074a9abe7e0790079a2f45";
        const string cajadoAtual = "ad7ec6d83fbd44a48d941e2229129aa5";
        if (id == cajadoAntigo || id == cajadoIntermediario) return cajadoAtual;
        if (id == PrefixoObjetoItemPersistente + cajadoAntigo ||
            id == PrefixoObjetoItemPersistente + cajadoIntermediario) return PrefixoObjetoItemPersistente + cajadoAtual;
        return id;
    }

    private void MigrarIdentidadesDeCena(SaveData data)
    {
        foreach (var item in data.inventario)
        {
            if (item == null) continue;
            item.instanciaId = MigrarIdDeCena(item.instanciaId);
            item.origemCenaId = MigrarIdDeCena(item.origemCenaId);
            if (item.instanciaIds != null)
                for (int i = 0; i < item.instanciaIds.Count; i++)
                    item.instanciaIds[i] = MigrarIdDeCena(item.instanciaIds[i]);
            if (item.estadosIndividuais == null) continue;
            foreach (var unidade in item.estadosIndividuais)
            {
                if (unidade == null) continue;
                unidade.instanciaId = MigrarIdDeCena(unidade.instanciaId);
                unidade.origemCenaId = MigrarIdDeCena(unidade.origemCenaId);
            }
        }

        foreach (var objeto in data.objetosCena)
        {
            if (!EhDadoItemPersistente(objeto)) continue;
            objeto.objectId = MigrarIdDeCena(objeto.objectId);
            objeto.instanciaId = MigrarIdDeCena(objeto.instanciaId);
            var estado = ItemPersistente.LerEstadoCenaJson(objeto.estadoJson);
            if (estado == null) continue;
            string instancia = MigrarIdDeCena(estado.instanciaId);
            string origem = MigrarIdDeCena(estado.origemCenaId);
            if (instancia == estado.instanciaId && origem == estado.origemCenaId) continue;
            estado.instanciaId = instancia;
            estado.origemCenaId = origem;
            objeto.estadoJson = JsonUtility.ToJson(estado);
        }

        if (data.itensRemovidosPermanentemente != null)
            for (int i = 0; i < data.itensRemovidosPermanentemente.Count; i++)
                data.itensRemovidosPermanentemente[i] = MigrarIdDeCena(data.itensRemovidosPermanentemente[i]);

        MigrarReposicaoLegadaDeMadeira(data);
    }

    private void MigrarReposicaoLegadaDeMadeira(SaveData data)
    {
        const string idReposicao = "2ddbb81fb9d845feaba4d786cef56b38";
        const string idOriginal = "5cad61707bcf4fccaa2017500fd7b14e";
        const string tipoMadeira = "640e2e58c89e3714881006bd0c5eeabf";

        foreach (var objeto in data.objetosCena)
        {
            if (!EhDadoItemPersistente(objeto) || objeto.instanciaId != idReposicao || objeto.prefabItemId != tipoMadeira)
                continue;

            var estado = LerEstadoItemCena(objeto);
            if (estado == null || estado.instanciaId != idReposicao || estado.itemId != tipoMadeira ||
                !string.IsNullOrEmpty(estado.origemCenaId)) continue;

            // Nos backups, o original esta no inventario e a reposicao e independente.
            var idsInventario = ExtrairInstanciaIdsInventario(data.inventario);
            foreach (var pilha in data.inventario)
            {
                if (pilha == null) continue;
                AdicionarInstanciaIdSeValido(idsInventario, pilha.origemCenaId);
                if (pilha.estadosIndividuais == null) continue;
                foreach (var unidade in pilha.estadosIndividuais)
                    if (unidade != null) AdicionarInstanciaIdSeValido(idsInventario, unidade.origemCenaId);
            }
            var idsReservados = ObterIdsReservadosParaCargaCena(data.objetosCena, idsInventario);
            if (idsReservados.Contains(idOriginal) || data.itensRemovidosPermanentemente?.Contains(idOriginal) == true)
                return;

            estado.origemCenaId = idOriginal;
            objeto.estadoJson = JsonUtility.ToJson(estado);
        }
    }

    private SaveData InterpretarEValidarSave(string conteudo)
    {
        if (string.IsNullOrWhiteSpace(conteudo)) throw new InvalidDataException("Arquivo vazio.");
        string json = conteudo.Trim().TrimStart('\uFEFF');
        if (!json.StartsWith("{", StringComparison.Ordinal))
            json = Encoding.UTF8.GetString(Convert.FromBase64String(json)).Trim().TrimStart('\uFEFF');
        if (!json.StartsWith("{", StringComparison.Ordinal) || !json.EndsWith("}", StringComparison.Ordinal))
            throw new InvalidDataException("Documento JSON incompleto.");
        EnvelopeValidacao envelope = JsonUtility.FromJson<EnvelopeValidacao>(json);
        if (envelope == null || string.IsNullOrWhiteSpace(envelope.versaoSave) ||
            string.IsNullOrWhiteSpace(envelope.dataSave) || envelope.player == null ||
            envelope.inventario == null || envelope.objetosCena == null)
            throw new InvalidDataException("Estrutura obrigatoria do save ausente.");
        string numero = envelope.versaoSave.Split('-')[0];
        if (!Version.TryParse(numero, out Version versao) || versao.Major != 0 || versao.Minor > 8)
            throw new InvalidDataException("Versao de save nao suportada: " + envelope.versaoSave);
        if (versao.Minor >= 5 && envelope.itensRemovidosPermanentemente == null)
            throw new InvalidDataException("Save novo sem registro de remocoes permanentes.");
        SaveData data = JsonUtility.FromJson<SaveData>(json);
        MigrarIdentidadesDeCena(data);
        RemoverCogumelosDoMundoSalvo(data);
        var removidos = new HashSet<string>();
        if (data.itensRemovidosPermanentemente != null)
            foreach (string id in data.itensRemovidosPermanentemente)
                if (!ItemPersistente.InstanciaIdEhGuidValido(id) || !removidos.Add(id))
                    throw new InvalidDataException("ID de remocao permanente invalido ou repetido.");
        if (itensComReposicao.Count > 0 && data.itensRemovidosPermanentemente != null)
        {
            // Conserva as remocoes de itens que nao possuem um ponto original de reposicao.
            data.itensRemovidosPermanentemente.RemoveAll(itensComReposicao.ContainsKey);
            removidos.ExceptWith(itensComReposicao.Keys);
        }
        var slots = new HashSet<int>();
        var ids = new HashSet<string>();
        foreach (InventorySaveData item in data.inventario)
        {
            if (item == null || item.slot < 0 || !slots.Add(item.slot) || item.quantidade < 1 || item.quantidade > 99 ||
                (string.IsNullOrWhiteSpace(item.itemId) && string.IsNullOrWhiteSpace(item.nomeItem)) ||
                float.IsNaN(item.durabilidade) || float.IsInfinity(item.durabilidade))
                throw new InvalidDataException("Entrada de inventario invalida.");
            item.ValidarEstadosIndividuais();
            if (item.estadosIndividuais != null)
                foreach (var unidade in item.estadosIndividuais)
                    if (!string.IsNullOrEmpty(unidade.origemCenaId) && removidos.Contains(unidade.origemCenaId))
                        throw new InvalidDataException("Item vivo tambem consta como removido.");
            if (versao.Minor >= 4 && item.versaoEstadosIndividuais != 1)
                throw new InvalidDataException("Save novo sem estados individuais.");
            var locais = new HashSet<string>();
            if (!string.IsNullOrWhiteSpace(item.instanciaId)) locais.Add(item.instanciaId.Trim());
            var lista = new HashSet<string>();
            if (item.instanciaIds != null)
                foreach (string id in item.instanciaIds)
                {
                    if (string.IsNullOrWhiteSpace(id) || !lista.Add(id.Trim()))
                        throw new InvalidDataException("Lista de identidades invalida.");
                    locais.Add(id.Trim());
                }
            if (locais.Count > item.quantidade) throw new InvalidDataException("IDs excedem quantidade.");
            foreach (string id in locais)
                if (!InstanciaIdValido(id) || !ids.Add(id)) throw new InvalidDataException("ID invalido ou duplicado: " + id);
        }
        var objetos = new HashSet<string>();
        var posicoesVestidas = new HashSet<string>();
        foreach (SceneObjectSaveData objeto in data.objetosCena)
        {
            if (objeto == null || string.IsNullOrWhiteSpace(objeto.objectId) || !objetos.Add(objeto.objectId) ||
                !VetorFinito(new Vector3(objeto.posX, objeto.posY, objeto.posZ)) ||
                !VetorFinito(new Vector3(objeto.rotX, objeto.rotY, objeto.rotZ)) ||
                !VetorFinito(new Vector3(objeto.scaleX, objeto.scaleY, objeto.scaleZ)))
                throw new InvalidDataException("Objeto de cena invalido.");
            if (EhDadoItemPersistente(objeto))
            {
                if (!string.IsNullOrWhiteSpace(objeto.estadoJson) && ItemPersistente.LerEstadoCenaJson(objeto.estadoJson) == null)
                    throw new InvalidDataException("Estado de item invalido: " + objeto.objectId);
                var estado = LerEstadoItemCena(objeto);
                ValidarPosicaoEquipamentoSalva(objeto, estado, posicoesVestidas);
                ItemPersistente.ValidarPontoCogumelo(estado);
                if (!string.IsNullOrEmpty(estado.origemCenaId) && removidos.Contains(estado.origemCenaId))
                    throw new InvalidDataException("Item de cena vivo tambem consta como removido.");
                if (string.IsNullOrWhiteSpace(estado.itemId)) throw new InvalidDataException("Tipo de item ausente.");
                if (!string.IsNullOrWhiteSpace(estado.instanciaId) &&
                    (!InstanciaIdValido(estado.instanciaId) || !ids.Add(estado.instanciaId)))
                    throw new InvalidDataException("Identidade de cena invalida ou repetida.");
            }
        }
        if (!VetorFinito(new Vector3(data.player.posX, data.player.posY, data.player.posZ)) ||
            !VetorFinito(new Vector3(data.player.rotX, data.player.rotY, data.player.rotZ)))
            throw new InvalidDataException("Transform do player nao finito.");
        if (data.missoes != null)
            foreach (MissionSaveData missao in data.missoes)
                if (missao == null || string.IsNullOrWhiteSpace(missao.gerenciadorId) || string.IsNullOrWhiteSpace(missao.idMissao) || missao.estado < 0 || missao.estado > 3)
                    throw new InvalidDataException("Estado de missao invalido.");
        return data;
    }

    // Cogumelos do mundo pertencem ao layout atual da cena, nunca ao save.
    // O inventario possui seu proprio caminho e nao e filtrado aqui.
    private void RemoverCogumelosDoMundoSalvo(SaveData data)
    {
        data.cogumelosPendentes = new List<RespawnNatureza.EstadoPontoCogumelo>();
        var cogumelos = FindObjectsByType<Cocumelo>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var database = ItemDatabaseLocal.Instancia;
        data.objetosCena.RemoveAll(objeto =>
        {
            if (objeto == null || !EhDadoItemPersistente(objeto)) return false;
            var estado = LerEstadoItemCena(objeto);
            if (estado == null) return false;
            if (estado.possuiPontoCogumelo || objeto.quarentenaCogumelo) return true;
            foreach (var cogumelo in cogumelos)
            {
                var item = cogumelo.GetComponent<ItemPersistente>();
                if (item != null && item.CorrespondeAoItemId(estado.itemId)) return true;
            }
            var prefab = database != null ? database.ObterPrefab(estado.itemId) : null;
            return prefab != null && prefab.GetComponent<Cocumelo>() != null;
        });
    }

    private bool ConteudoSaveValido(string conteudo)
    {
        try { InterpretarEValidarSave(conteudo); return true; }
        catch (Exception) { return false; }
    }

    // A cena antiga tinha dois exemplares por tipo. Usamos um como suporte
    // para o primeiro registro e recriamos o outro a partir do prefab salvo.
    // As luvas mantem ambos os IDs individuais. Apenas a couraca precisa trocar
    // de ID, pois o ID antigo agora identifica a saia na Cena Principal.
    private void MigrarParArmadura(SaveData data, List<ItemPersistente> existentes,
        string tipo, string antigo, string segundo, string atual, bool colisao = false)
    {
        var registros = data.objetosCena.FindAll(o => o != null && o.prefabItemId == tipo);
        if (registros.Count != 2 || !registros.Exists(o => o.instanciaId == segundo)) return;
        var registro = registros.Find(o => o.instanciaId == antigo);
        if (registro == null || registro.objectId != PrefixoObjetoItemPersistente + antigo) return;
        var estado = LerEstadoItemCena(registro);
        if (estado == null || estado.itemId != tipo || estado.instanciaId != antigo ||
            estado.origemCenaId != antigo) return;

        var alvos = existentes.FindAll(i => i != null && i.CorrespondeAoItemId(tipo));
        if (alvos.Count != 1 || alvos[0].OrigemCenaId != atual ||
            alvos[0].ObterInstanciaIdSemGerar() != atual) return;
        var reservados = ObterIdsReservadosParaCargaCena(data.objetosCena,
            ExtrairInstanciaIdsInventario(data.inventario));
        if (reservados.Contains(atual) || data.itensRemovidosPermanentemente?.Contains(atual) == true)
            throw new InvalidDataException("Origem de armadura ja reservada: " + atual);

        estado.origemCenaId = atual;
        if (colisao)
        {
            registro.objectId = PrefixoObjetoItemPersistente + atual;
            registro.instanciaId = estado.instanciaId = atual;
        }
        registro.estadoJson = JsonUtility.ToJson(estado);
    }

    private void ValidarAplicacao(SaveData data)
    {
        if (data.cogumelosPendentes != null && data.cogumelosPendentes.Count > 0)
        {
            if (RespawnNatureza.Instancia == null) throw new InvalidDataException("Gerenciador de respawn ausente.");
            RespawnNatureza.Instancia.ValidarPontosPendentes(data.cogumelosPendentes);
        }
        if (salvarInventario)
        {
            var adapter = EncontrarInventarioSalvavel() as InventarioSaveAdapter;
            if (adapter == null) throw new InvalidOperationException("Adapter com confirmacao de carga indisponivel.");
            if (!adapter.ValidarRestauracao(data.inventario, out string erro)) throw new InvalidDataException(erro);
        }
        if (data.missoes != null && data.missoes.Count > 0)
        {
            var disponiveis = new HashSet<string>();
            foreach (var gerenciador in FindObjectsByType<GerenciadorMissoes>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                foreach (var missao in gerenciador.CapturarEstadoParaSave())
                    disponiveis.Add(missao.gerenciadorId + "\n" + missao.idMissao);
            foreach (var missao in data.missoes)
                if (!disponiveis.Contains(missao.gerenciadorId + "\n" + missao.idMissao))
                    throw new InvalidDataException("Missao salva indisponivel: " + missao.idMissao);
        }
        var registrados = CriarMapaObjetosRegistrados();
        MigrarIdPlayerDaCena(data.objetosCena, registrados);
        var existentes = ObterItensPersistentesSoltosCena();
        MigrarParArmadura(data, existentes, "b74e16d647737674f9a5d1af2ed32072",
            "ef8e70b60ef646d2ab654c96251cc918", "50a3a8a98a024631903b47c0b696088e", "bc65dbebf45d46eb9f4a5f28c10719ca", true);
        MigrarParArmadura(data, existentes, "a3c15a5214d630d4988e68341631da91",
            "6f424fef537c4f8ea77a7f5725fa1d5b", "c07153c975084ae59981a25d286e9263", "aae018deb42b436db3a51c4146c82d06");
        MigrarParArmadura(data, existentes, "90ca11429a613e54ea0d16c6c5e6ddb3",
            "3f1a6a077cf84bfa8b0ac5d26b793ee4", "42516f8aaf1c48e98c8de94be53766c8", "0460ceb5a1a84e3aa9cad6d0f6ca5e3e");
        var idsReservados = ObterIdsReservadosParaCargaCena(data.objetosCena, ExtrairInstanciaIdsInventario(data.inventario));
        var usados = new HashSet<ItemPersistente>();
        var database = ItemDatabaseLocal.Instancia != null ? ItemDatabaseLocal.Instancia : FindFirstObjectByType<ItemDatabaseLocal>();
        foreach (SceneObjectSaveData objeto in data.objetosCena)
        {
            if (!EhDadoItemPersistente(objeto))
            {
                if (!registrados.ContainsKey(objeto.objectId))
                    throw new InvalidDataException("Objeto persistente ausente: " + objeto.objectId);
                continue;
            }
            var estado = LerEstadoItemCena(objeto);
            if (DeveIsolarCogumelo(objeto, estado)) continue;
            var item = ResolverItemCena(objeto, estado, existentes, usados, idsReservados,
                data.objetosCena, database, out bool preservar);
            if (preservar) continue;
            if (item != null) usados.Add(item);
            else if (database == null || database.ObterPrefab(estado.itemId) == null)
                throw new InvalidDataException("Prefab de cena indisponivel: " + estado.itemId);
            GameObject prefabValidacao = item != null ? item.gameObject : database.ObterPrefab(estado.itemId);
            if (ItemPersistente.MigrarDurabilidadeArcoLegado(prefabValidacao, estado))
                objeto.estadoJson = JsonUtility.ToJson(estado);
            ItemPersistente.ValidarExtrasNoPrefab(prefabValidacao, estado.dadosExtrasJson);
            ItemPersistente.ValidarDurabilidadeManoplaCena(prefabValidacao, estado);
            ItemPersistente.ValidarPontoCogumelo(estado);
            if (estado.possuiPontoCogumelo && prefabValidacao.GetComponent<Cocumelo>() == null)
                throw new InvalidDataException("Prefab sem controlador do ponto de cogumelo: " + estado.itemId);
            if (!string.IsNullOrEmpty(estado.posicaoEquipamento))
            {
                var gerenciador = ResolverGerenciadorEquipamentos();
                if (gerenciador == null) throw new InvalidDataException("Gerenciador de equipamentos do player ausente.");
                gerenciador.ValidarEquipamentoParaCarga(prefabValidacao, estado.posicaoEquipamento);
            }
        }
    }

    internal static bool RegistroCogumeloDeveSerIsolado(SceneObjectSaveData data,
        ItemPersistente.EstadoCenaItem estado, bool prefabCogumelo, bool pontoConhecido)
    {
        if (!prefabCogumelo || !string.IsNullOrEmpty(estado.posicaoEquipamento)) return false;
        if (data.quarentenaCogumelo) return true;
        // Assinatura exata das copias antigas restauradas em Instantiate(0,0,0).
        return estado.possuiPontoCogumelo && estado.cogumeloReposicao && estado.cogumeloColetado &&
            !estado.coletaJogadorConfirmada && string.IsNullOrEmpty(estado.origemCenaId) &&
            estado.pontoCogumelo.x == 0f && estado.pontoCogumelo.y == 0f && estado.pontoCogumelo.z == 0f && !pontoConhecido;
    }

    private ItemPersistente ResolverItemCena(SceneObjectSaveData registro, ItemPersistente.EstadoCenaItem estado,
        List<ItemPersistente> existentes, HashSet<ItemPersistente> usados, HashSet<string> idsReservados,
        List<SceneObjectSaveData> registros, ItemDatabaseLocal database, out bool preservar)
    {
        preservar = false;
        var item = EncontrarItemSoltoPorOrigem(existentes, estado.origemCenaId, estado.itemId, usados) ??
            EncontrarItemSoltoPorInstancia(existentes, estado.instanciaId, usados);
        if (item != null && !item.CorrespondeAoItemId(estado.itemId))
            throw new InvalidDataException("ID de cena pertence a outro tipo: " + registro.objectId);
        if (item != null) return item;

        bool semOrigem = string.IsNullOrEmpty(estado.origemCenaId);
        item = EncontrarItemSoltoComIdRuntimeParaMigrar(existentes, estado.itemId, usados,
            out int candidatos, idsReservados, semOrigem,
            InstanciaIdValido(estado.origemCenaId) && TipoUnicoNoSaveCena(registros, estado.itemId));
        bool ambiguo = candidatos > 1 || EncontrarItemSoltoMesmoTipoParaBloquearDuplicacao(
            existentes, estado.itemId, usados, idsReservados, semOrigem) != null;
        if (!registro.registroLegadoPreservado && (item != null || !ambiguo)) return item;

        var prefab = database != null ? database.ObterPrefab(estado.itemId) : null;
        if (!semOrigem || estado.possuiPontoCogumelo || !string.IsNullOrEmpty(estado.posicaoEquipamento) ||
            prefab == null || prefab.GetComponent<Respawnitem>() == null)
            throw new InvalidDataException("Restauracao de cena ambigua: " + registro.objectId);

        ItemPersistente.ValidarExtrasNoPrefab(prefab, estado.dadosExtrasJson);
        preservar = true;
        return null;
    }

    private bool DeveIsolarCogumelo(SceneObjectSaveData data, ItemPersistente.EstadoCenaItem estado)
    {
        bool suspeito = data.quarentenaCogumelo || (estado.possuiPontoCogumelo && estado.cogumeloReposicao &&
            estado.cogumeloColetado && !estado.coletaJogadorConfirmada && string.IsNullOrEmpty(estado.origemCenaId) &&
            estado.pontoCogumelo.x == 0f && estado.pontoCogumelo.y == 0f && estado.pontoCogumelo.z == 0f);
        if (!suspeito) return false;
        // Os marcadores comprovam o registro legado sem resolver/instanciar
        // um prefab que pode nem existir mais no projeto.
        var respawn = RespawnNatureza.Instancia;
        if (!data.quarentenaCogumelo && (respawn == null || !respawn.PodeClassificarLegados)) return false;
        bool isolar = RegistroCogumeloDeveSerIsolado(data, estado, estado.possuiPontoCogumelo,
            respawn != null && respawn.PossuiPontoOriginalNaPosicao(estado.pontoCogumelo));
        if (data.quarentenaCogumelo && !isolar) throw new InvalidDataException("Registro isolado nao corresponde a cogumelo.");
        return isolar;
    }

    private List<MissionSaveData> CapturarMissoes()
    {
        List<MissionSaveData> resultado = new List<MissionSaveData>();
        GerenciadorMissoes[] gerenciadores = FindObjectsByType<GerenciadorMissoes>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        for (int i = 0; i < gerenciadores.Length; i++)
        {
            GerenciadorMissoes gerenciador = gerenciadores[i];
            if (gerenciador == null) continue;

            List<MissionSaveData> estados = gerenciador.CapturarEstadoParaSave();
            if (estados != null)
                resultado.AddRange(estados);
        }

        return resultado;
    }

    private void RestaurarMissoes(List<MissionSaveData> missoesSalvas)
    {
        if (missoesSalvas == null || missoesSalvas.Count == 0)
            return;

        GerenciadorMissoes[] gerenciadores = FindObjectsByType<GerenciadorMissoes>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        for (int i = 0; i < gerenciadores.Length; i++)
        {
            if (gerenciadores[i] != null)
                gerenciadores[i].RestaurarEstadoDoSave(missoesSalvas);
        }
    }

    [ContextMenu("Apagar Save")]
    public void ApagarSave()
    {
        if (EstadoCarregamento == EstadoCarga.EmAndamento) return;
        try
        {
            string sufixo = ".novoJogo." + Guid.NewGuid().ToString("N");
            foreach (string caminho in ArquivoSaveSeguro.Candidatos(CaminhoSave))
                if (File.Exists(caminho)) File.Move(caminho, caminho + sufixo);
            EstadoCarregamento = EstadoCarga.SessaoNova;
            ultimaPoseValidaPlayer = null;
            ArquivoCarregado = null;
            UltimoDiagnosticoCarga = "Save desvinculado explicitamente; arquivos anteriores preservados.";
        }
        catch (Exception ex) { NotificarFalhaRestauracao("Nao foi possivel iniciar novo save: " + ex.Message); }
    }

    [ContextMenu("Mostrar Caminho Do Save")]
    public void MostrarCaminhoDoSave()
    {
    }

    public bool ExisteSave()
    {
        return File.Exists(CaminhoSave);
    }

    private void EscreverArquivoSaveSeguro(string caminhoFinal, string conteudo)
    {
        bool recuperadoDeOutraGeracao = ArquivoCarregado != null && !string.Equals(ArquivoCarregado, caminhoFinal, StringComparison.Ordinal);
        ArquivoSaveSeguro.Gravar(caminhoFinal, conteudo, ConteudoSaveValido, preservarPrincipal: recuperadoDeOutraGeracao);
        ArquivoCarregado = caminhoFinal;
    }

    public void RegistrarObjeto(ISalvavel objeto)
    {
        if (ObjetoEhNulo(objeto) || objetosRegistrados.Contains(objeto))
            return;
        if (objeto is ObjetoPersistente persistente && persistente.CompareTag("Player") &&
            !persistente.gameObject.activeInHierarchy)
            return;

        objetosRegistrados.Add(objeto);
    }

    public void RemoverObjeto(ISalvavel objeto)
    {
        if (objeto == null)
            return;

        objetosRegistrados.Remove(objeto);
    }

    private PlayerSaveData CriarPlayerSaveData(bool validarPosicao = false)
    {
        PlayerSaveData data = new PlayerSaveData
        {
            sceneName = SceneManager.GetActiveScene().name
        };

        StatusPlayer status = ResolverStatusPlayer();
        Transform playerResolvido = ResolverTransformPlayer(status);

        Pose? pose = null;
        if (playerResolvido != null)
        {
            if (validarPosicao)
            {
                ultimaPoseValidaPlayer = ObterPoseComChao(playerResolvido) ?? ultimaPoseValidaPlayer;
                pose = ultimaPoseValidaPlayer;
            }
            else
                pose = new Pose(playerResolvido.position, playerResolvido.rotation);
        }

        if (pose.HasValue)
        {
            Vector3 posicao = pose.Value.position;
            Vector3 rotacao = pose.Value.rotation.eulerAngles;
            data.playerTransformSalvo = true;
            data.poseSalvaNoXR = true;
            data.posX = posicao.x;
            data.posY = posicao.y;
            data.posZ = posicao.z;
            data.rotX = rotacao.x;
            data.rotY = rotacao.y;
            data.rotZ = rotacao.z;
        }

        if (status != null)
            CapturarStatusPlayer(status, data);

        return data;
    }

    private Pose? ObterPoseComChao(Transform jogador)
    {
        return PosicaoComChao(jogador, jogador.position)
            ? new Pose(jogador.position, jogador.rotation)
            : (Pose?)null;
    }

    private static bool PosicaoComChao(Transform jogador, Vector3 posicao)
    {
        if (!VetorFinito(posicao)) return false;

        // Uma queda no vazio pode gerar coordenadas finitas, mas sem chao proximo.
        Vector3 origem = posicao + Vector3.up * 0.25f;
        foreach (RaycastHit hit in Physics.RaycastAll(origem, Vector3.down, 12.25f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (hit.collider.transform.IsChildOf(jogador) ||
                Physics.GetIgnoreLayerCollision(jogador.gameObject.layer, hit.collider.gameObject.layer))
                continue;

            if (hit.normal.y >= 0.35f) return true;
        }
        return false;
    }

    private void RestaurarPosicaoDaSessao(SaveData save)
    {
        Transform jogador = ResolverTransformPlayer(ResolverStatusPlayer());
        if (jogador == null) return;

        PlayerSaveData dados = save.player;
        Pose? destino = null;
        bool mesmaCena = string.IsNullOrEmpty(dados.sceneName) ||
            dados.sceneName == SceneManager.GetActiveScene().name;
        Physics.SyncTransforms();
        if (mesmaCena && dados.poseSalvaNoXR && dados.playerTransformSalvo)
        {
            Vector3 posicao = new Vector3(dados.posX, dados.posY, dados.posZ);
            if (PosicaoComChao(jogador, posicao))
                destino = new Pose(posicao, Quaternion.Euler(dados.rotX, dados.rotY, dados.rotZ));
        }
        else if (mesmaCena && !dados.poseSalvaNoXR &&
                 jogador.TryGetComponent(out ObjetoPersistente persistente))
        {
            // O save antigo podia guardar a pose do pai ---XR--- no bloco Player.
            SceneObjectSaveData legado = save.objetosCena.Find(registro =>
                registro.objectId == persistente.ObterId() && registro.tipoObjeto == "Player");
            if (legado != null)
            {
                Vector3 posicao = new Vector3(legado.posX, legado.posY, legado.posZ);
                if (PosicaoComChao(jogador, posicao))
                    destino = new Pose(posicao, Quaternion.Euler(legado.rotX, legado.rotY, legado.rotZ));
            }
        }

        if (!destino.HasValue)
        {
            destino = spawnPlayer;
            if (destino.HasValue && salvarPosicaoPlayer)
                Debug.LogWarning("[SaveManager] Posicao salva indisponivel ou sem chao. Usando o spawn da cena.", this);
        }
        if (!destino.HasValue) return;

        AplicarPosePlayer(jogador, destino.Value);
    }

    private void AplicarPosePlayer(Transform jogador, Pose pose)
    {
        if (!salvarPosicaoPlayer && !salvarRotacaoPlayer) return;

        CharacterController controle = jogador.GetComponent<CharacterController>();
        bool reativarControle = controle != null && controle.enabled;
        if (reativarControle) controle.enabled = false;
        try
        {
            jogador.SetPositionAndRotation(
                salvarPosicaoPlayer ? pose.position : jogador.position,
                salvarRotacaoPlayer ? pose.rotation : jogador.rotation);
        }
        finally
        {
            if (reativarControle) controle.enabled = true;
        }
    }

    private void RestaurarPlayer(PlayerSaveData data)
    {
        if (data == null)
            return;

        StatusPlayer status = ResolverStatusPlayer();
        Transform playerResolvido = ResolverTransformPlayer(status);

        if (data.playerTransformSalvo && playerResolvido != null)
        {
            Vector3 posicao = new Vector3(data.posX, data.posY, data.posZ);
            Vector3 rotacao = new Vector3(data.rotX, data.rotY, data.rotZ);
            if (VetorFinito(posicao) && VetorFinito(rotacao))
                AplicarPosePlayer(playerResolvido, new Pose(posicao, Quaternion.Euler(rotacao)));
        }

        if (status != null)
            RestaurarStatusPlayer(status, data);
    }

    private StatusPlayer ResolverStatusPlayer()
    {
        if (player != null)
        {
            StatusPlayer statusNoPlayer = player.GetComponentInChildren<StatusPlayer>(true);
            if (statusNoPlayer != null)
                return statusNoPlayer;
        }

        StatusPlayer[] statusEncontrados = FindObjectsByType<StatusPlayer>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < statusEncontrados.Length; i++)
        {
            StatusPlayer status = statusEncontrados[i];
            if (status != null && status.gameObject.activeInHierarchy)
                return status;
        }

        return statusEncontrados.Length > 0 ? statusEncontrados[0] : null;
    }

    private Transform ResolverTransformPlayer(StatusPlayer status)
    {
        CharacterController controle = status != null
            ? status.GetComponentInParent<CharacterController>(true)
            : null;
        if (controle != null) return controle.transform;
        if (player != null) return player;
        return status != null ? status.transform : null;
    }

    private List<SceneObjectSaveData> CapturarObjetosCena()
    {
        List<SceneObjectSaveData> dados = new List<SceneObjectSaveData>();
        HashSet<string> idsUsados = new HashSet<string>();

        for (int i = objetosRegistrados.Count - 1; i >= 0; i--)
        {
            ISalvavel objeto = objetosRegistrados[i];
            if (ObjetoEhNulo(objeto))
            {
                objetosRegistrados.RemoveAt(i);
                continue;
            }

            if (ObjetoEstaNoInventario(objeto))
                continue;

            if (ObjetoPossuiItemPersistente(objeto))
                continue;

            string id = objeto.ObterId();
            if (string.IsNullOrWhiteSpace(id))
                continue;

            if (!idsUsados.Add(id))
                throw new InvalidDataException("ID de objeto persistente duplicado: " + id);

            SceneObjectSaveData estado = objeto.SalvarEstado();
            if (estado != null)
                dados.Add(estado);
        }

        CapturarItensSoltosCena(dados, idsUsados);
        foreach (var registro in registrosCenaIsolados.Values)
        {
            if (!registro.registroLegadoPreservado) continue;
            if (!idsUsados.Add(registro.objectId))
                throw new InvalidDataException("ID de registro preservado duplicado: " + registro.objectId);
            dados.Add(registro);
        }
        return dados;
    }

    private void RestaurarObjetosCena(List<SceneObjectSaveData> objetosCena, HashSet<string> instanciaIdsInventario)
    {
        if (objetosCena == null)
            return;

        Dictionary<string, ISalvavel> porId = CriarMapaObjetosRegistrados();
        Transform jogador = ResolverTransformPlayer(ResolverStatusPlayer());

        for (int i = 0; i < objetosCena.Count; i++)
        {
            SceneObjectSaveData data = objetosCena[i];
            if (data == null || string.IsNullOrWhiteSpace(data.objectId))
                continue;

            if (EhDadoItemPersistente(data))
                continue;

            if (porId.TryGetValue(data.objectId, out ISalvavel objeto) && !ObjetoEhNulo(objeto))
            {
                if (objeto is ObjetoPersistente persistente && persistente.transform == jogador)
                    persistente.CarregarEstado(data, restaurarTransformacao: false);
                else
                    objeto.CarregarEstado(data);
                continue;
            }

            throw new InvalidOperationException("Objeto nao restaurado: " + data.objectId);
        }

        RestaurarItensSoltosCena(objetosCena, instanciaIdsInventario);
    }

    private void CapturarItensSoltosCena(List<SceneObjectSaveData> dados, HashSet<string> idsUsados)
    {
        ItemPersistente[] itens = FindObjectsByType<ItemPersistente>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < itens.Length; i++)
        {
            ItemPersistente item = itens[i];
            if (!ItemDeveSerSalvoComoCena(item))
                continue;

            ItemPersistente.EstadoCenaItem estadoItem = item.CriarEstadoCena();
            if (estadoItem != null) estadoItem.posicaoEquipamento = GerenciadorEquipamentosPlayer.IdentificarPosicaoVestida(item.gameObject);
            if (estadoItem == null ||
                string.IsNullOrWhiteSpace(estadoItem.itemId) ||
                string.IsNullOrWhiteSpace(estadoItem.instanciaId))
            {
                { }
                continue;
            }

            string objectId = PrefixoObjetoItemPersistente + estadoItem.instanciaId;
            if (!idsUsados.Add(objectId))
            {
                { }
                continue;
            }

            SceneObjectSaveData data = CriarSceneObjectDataDoItem(item, estadoItem, objectId);
            dados.Add(data);
        }
    }

    private SceneObjectSaveData CriarSceneObjectDataDoItem(
        ItemPersistente item,
        ItemPersistente.EstadoCenaItem estadoItem,
        string objectId)
    {
        Transform itemTransform = item.transform;
        Vector3 posicao = itemTransform.position;
        Vector3 rotacao = itemTransform.eulerAngles;
        Vector3 escala = string.IsNullOrEmpty(estadoItem.posicaoEquipamento)
            ? itemTransform.localScale
            : itemTransform.lossyScale;

        return new SceneObjectSaveData
        {
            objectId = objectId,
            tipoObjeto = TipoObjetoItemPersistente,
            prefabItemId = estadoItem.itemId,
            instanciaId = estadoItem.instanciaId,
            ativo = item.gameObject.activeSelf,
            posX = posicao.x,
            posY = posicao.y,
            posZ = posicao.z,
            rotX = rotacao.x,
            rotY = rotacao.y,
            rotZ = rotacao.z,
            scaleX = escala.x,
            scaleY = escala.y,
            scaleZ = escala.z,
            estadoJson = JsonUtility.ToJson(estadoItem)
        };
    }

    private void RestaurarItensSoltosCena(List<SceneObjectSaveData> objetosCena, HashSet<string> instanciaIdsInventario)
    {
        if (objetosCena == null)
            return;

        List<SceneObjectSaveData> itensSalvos = FiltrarDadosItensPersistentes(objetosCena);
        if (itensSalvos.Count == 0)
            return;

        ItemDatabaseLocal database = ItemDatabaseLocal.Instancia != null
            ? ItemDatabaseLocal.Instancia
            : FindFirstObjectByType<ItemDatabaseLocal>();

        List<ItemPersistente> existentesAntes = ObterItensPersistentesSoltosCena();
        var idsReservados = ObterIdsReservadosParaCargaCena(objetosCena, instanciaIdsInventario);
        HashSet<ItemPersistente> itensUsados = new HashSet<ItemPersistente>();
        HashSet<string> instanciaIdsSalvos = new HashSet<string>();
        HashSet<string> instanciaIdsCarregados = new HashSet<string>();

        for (int i = 0; i < itensSalvos.Count; i++)
        {
            SceneObjectSaveData data = itensSalvos[i];
            ItemPersistente.EstadoCenaItem estadoItem = LerEstadoItemCena(data);
            if (estadoItem == null || string.IsNullOrWhiteSpace(estadoItem.itemId))
            {
                throw new InvalidOperationException("Item de cena nao restaurado: " + data.objectId);
            }

            if (DeveIsolarCogumelo(data, estadoItem))
            {
                data.quarentenaCogumelo = true;
                registrosCenaIsolados[data.objectId] = data;
                var legado = EncontrarItemSoltoPorInstancia(existentesAntes, estadoItem.instanciaId, itensUsados);
                if (legado != null)
                {
                    itensUsados.Add(legado);
                    if (remocoesDuranteCarga != null) remocoesDuranteCarga.Add(legado.gameObject);
                }
                continue;
            }

            string instanciaId = NormalizarInstanciaId(estadoItem.instanciaId);
            if (!InstanciaIdValido(instanciaId))
            {
                instanciaId = Guid.NewGuid().ToString("N");
            }

            estadoItem.instanciaId = instanciaId;
            if (instanciaIdsInventario != null && instanciaIdsInventario.Contains(instanciaId))
                continue;

            if (!instanciaIdsCarregados.Add(instanciaId))
            {
                throw new InvalidOperationException("Item de cena nao restaurado: " + data.objectId);
            }

            instanciaIdsSalvos.Add(instanciaId);

            ItemPersistente item = ResolverItemCena(data, estadoItem, existentesAntes, itensUsados,
                idsReservados, objetosCena, database, out bool preservar);
            if (preservar)
            {
                data.registroLegadoPreservado = true;
                registrosCenaIsolados[data.objectId] = data;
                continue;
            }

            if (item == null)
            {
                if (database == null)
                {
                    throw new InvalidOperationException("Item de cena nao restaurado: " + data.objectId);
                }

                GameObject prefab = database.ObterPrefab(estadoItem.itemId);
                if (prefab == null)
                {
                    throw new InvalidOperationException("Item de cena nao restaurado: " + data.objectId);
                }

                GameObject instancia = Instantiate(prefab);
                instancia.name = SlotInventario.LimparNomeItem(prefab.name);
                item = instancia.GetComponent<ItemPersistente>();
                if (item == null)
                    item = instancia.AddComponent<ItemPersistente>();
            }

            RestaurarItemSoltoCena(item, data, estadoItem);
            itensUsados.Add(item);
        }

        RemoverDuplicatasItensSoltos(existentesAntes, itensUsados, instanciaIdsSalvos);
    }

    private HashSet<string> ObterIdsReservadosParaCargaCena(
        List<SceneObjectSaveData> objetos, HashSet<string> idsInventario)
    {
        var ids = idsInventario != null ? new HashSet<string>(idsInventario) : new HashSet<string>();
        if (objetos == null) return ids;
        foreach (var objeto in objetos)
        {
            if (objeto == null || !EhDadoItemPersistente(objeto)) continue;
            var estado = LerEstadoItemCena(objeto);
            if (estado != null)
            {
                AdicionarInstanciaIdSeValido(ids, estado.instanciaId);
                AdicionarInstanciaIdSeValido(ids, estado.origemCenaId);
            }
        }
        return ids;
    }

    private HashSet<string> ExtrairInstanciaIdsInventario(List<InventorySaveData> itens)
    {
        HashSet<string> resultado = new HashSet<string>();
        if (itens == null)
            return resultado;

        for (int i = 0; i < itens.Count; i++)
        {
            InventorySaveData item = itens[i];
            if (item == null)
                continue;

            AdicionarInstanciaIdSeValido(resultado, item.instanciaId);

            if (item.instanciaIds == null)
                continue;

            for (int j = 0; j < item.instanciaIds.Count; j++)
                AdicionarInstanciaIdSeValido(resultado, item.instanciaIds[j]);
        }

        return resultado;
    }

    private void AdicionarInstanciaIdSeValido(HashSet<string> destino, string instanciaId)
    {
        if (destino == null || !ItemPersistente.InstanciaIdEhGuidValido(instanciaId))
            return;

        destino.Add(instanciaId.Trim());
    }

    private List<SceneObjectSaveData> FiltrarDadosItensPersistentes(List<SceneObjectSaveData> objetosCena)
    {
        List<SceneObjectSaveData> resultado = new List<SceneObjectSaveData>();

        for (int i = 0; i < objetosCena.Count; i++)
        {
            SceneObjectSaveData data = objetosCena[i];
            if (data != null && EhDadoItemPersistente(data))
                resultado.Add(data);
        }

        return resultado;
    }

    private ItemPersistente.EstadoCenaItem LerEstadoItemCena(SceneObjectSaveData data)
    {
        if (data == null)
            return null;

        ItemPersistente.EstadoCenaItem estadoItem = ItemPersistente.LerEstadoCenaJson(data.estadoJson);
        if (estadoItem == null)
            estadoItem = new ItemPersistente.EstadoCenaItem();

        if (string.IsNullOrWhiteSpace(estadoItem.itemId))
            estadoItem.itemId = data.prefabItemId;

        if (string.IsNullOrWhiteSpace(estadoItem.instanciaId))
            estadoItem.instanciaId = !string.IsNullOrWhiteSpace(data.instanciaId)
                ? NormalizarInstanciaId(data.instanciaId)
                : ObterInstanciaIdPeloObjectId(data.objectId);
        else
            estadoItem.instanciaId = NormalizarInstanciaId(estadoItem.instanciaId);

        return estadoItem;
    }

    private string ObterInstanciaIdPeloObjectId(string objectId)
    {
        if (string.IsNullOrWhiteSpace(objectId))
            return string.Empty;

        if (!objectId.StartsWith(PrefixoObjetoItemPersistente, StringComparison.Ordinal))
            return string.Empty;

        return NormalizarInstanciaId(objectId.Substring(PrefixoObjetoItemPersistente.Length));
    }

    private bool InstanciaIdValido(string instanciaId)
    {
        return ItemPersistente.InstanciaIdEhGuidValido(instanciaId);
    }

    private string NormalizarInstanciaId(string instanciaId)
    {
        return string.IsNullOrWhiteSpace(instanciaId) ? string.Empty : instanciaId.Trim();
    }

    private static void ValidarPosicaoEquipamentoSalva(SceneObjectSaveData objeto,
        ItemPersistente.EstadoCenaItem estado, HashSet<string> posicoes)
    {
        if (!GerenciadorEquipamentosPlayer.PosicaoSaveValida(estado.posicaoEquipamento) ||
            (!string.IsNullOrEmpty(estado.posicaoEquipamento) &&
            (!posicoes.Add(estado.posicaoEquipamento) || !objeto.ativo || estado.durabilidade == 0f ||
            float.IsNaN(estado.durabilidade) || float.IsInfinity(estado.durabilidade) ||
            (estado.durabilidade < 0f && estado.durabilidade != -1f))))
            throw new InvalidDataException("Posicao de equipamento invalida, repetida ou item quebrado: " + objeto.objectId);
    }

    private void LiberarEquipamentosDaCarga()
    {
        // Inclui um encaixe que falhou antes de o gerenciador registrar a referencia.
        foreach (var entrada in equipamentosParaRestaurar)
        {
            var item = entrada.Key;
            if (item == null) continue;
            item.GetComponent<EquiparManoplas>()?.Desequipar();
            item.GetComponent<EquiparElmo>()?.Desequipar();
            item.GetComponent<EquiparPeitoral>()?.Desequipar();
        }
    }

    private GerenciadorEquipamentosPlayer ResolverGerenciadorEquipamentos()
    {
        var status = ResolverStatusPlayer();
        var raiz = ResolverTransformPlayer(status);
        return raiz != null ? raiz.GetComponentInChildren<GerenciadorEquipamentosPlayer>(true) : GerenciadorEquipamentosPlayer.Instancia;
    }

    private void RestaurarItemSoltoCena(
        ItemPersistente item,
        SceneObjectSaveData data,
        ItemPersistente.EstadoCenaItem estadoItem)
    {
        bool vestido = !string.IsNullOrEmpty(estadoItem.posicaoEquipamento);
        bool equipamentoDaCena = !string.IsNullOrEmpty(estadoItem.origemCenaId) &&
            originaisCena.TryGetValue(estadoItem.origemCenaId, out ItemPersistente original) &&
            original == item &&
            item.TryGetComponent(out ItemInventarioDados dadosItem) &&
            dadosItem.TipoNoInventario == TipoItemInventario.Equipamento;
        // Inicializa encaixes e medidas do prefab antes de restaurar equipamento vestido.
        if (vestido && !item.gameObject.activeSelf)
            item.gameObject.SetActive(true);
        Vector3 escalaVisual = item.transform.lossyScale;
        item.AplicarEstadoCena(estadoItem);
        item.MarcarComoSoltoNaCena();
        if (vestido)
            equipamentosParaRestaurar.Add(new KeyValuePair<ItemPersistente, string>(item, estadoItem.posicaoEquipamento));

        Transform itemTransform = item.transform;
        // Recursos originais conservam a pasta da cena durante a restauracao.
        if (item.GetComponent<Respawnitem>() == null) itemTransform.SetParent(null, true);

        Vector3 posicao = new Vector3(data.posX, data.posY, data.posZ);
        if (VetorFinito(posicao))
            itemTransform.position = posicao;

        Vector3 rotacao = new Vector3(data.rotX, data.rotY, data.rotZ);
        if (VetorFinito(rotacao))
            itemTransform.rotation = Quaternion.Euler(rotacao);

        Vector3 escala = new Vector3(data.scaleX, data.scaleY, data.scaleZ);
        if (vestido || equipamentoDaCena)
            EscalaVisualEquipamento.AplicarNoMundo(itemTransform, escalaVisual);
        else if (EscalaValida(escala))
            itemTransform.localScale = escala;

        if (item.gameObject.activeSelf != data.ativo)
            item.gameObject.SetActive(data.ativo);

        Rigidbody rb = item.GetComponent<Rigidbody>();
        if (rb != null)
        {
            // Sincroniza tambem a pose fisica, inclusive com interpolacao habilitada.
            rb.position = itemTransform.position;
            rb.rotation = itemTransform.rotation;
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.detectCollisions = true;
            rb.WakeUp();
        }
        item.GetComponent<Cocumelo>()?.OrganizarClone();
        RespawnNatureza.Instancia?.OrganizarRecursoRestaurado(item);
    }

    private ItemPersistente EncontrarItemSoltoPorOrigem(
        List<ItemPersistente> itens, string origemId, string tipoId, HashSet<ItemPersistente> usados)
    {
        if (!ItemPersistente.InstanciaIdEhGuidValido(origemId)) return null;
        ItemPersistente encontrado = null;
        foreach (var item in itens)
        {
            if (item == null || usados.Contains(item) || ItemEstaNoInventarioOuSlot(item) ||
                item.OrigemCenaId != origemId || !item.CorrespondeAoItemId(tipoId)) continue;
            if (encontrado != null) throw new InvalidDataException("Origem de cena duplicada: " + origemId);
            encontrado = item;
        }
        return encontrado;
    }

    private ItemPersistente EncontrarItemSoltoPorInstancia(
        List<ItemPersistente> itens,
        string instanciaId,
        HashSet<ItemPersistente> itensUsados)
    {
        if (string.IsNullOrWhiteSpace(instanciaId))
            return null;

        for (int i = 0; i < itens.Count; i++)
        {
            ItemPersistente item = itens[i];
            if (item == null || itensUsados.Contains(item))
                continue;

            if (ItemEstaNoInventarioOuSlot(item))
                continue;

            if (string.Equals(item.ObterInstanciaId(), instanciaId.Trim(), StringComparison.Ordinal))
                return item;
        }

        return null;
    }

    private bool TipoUnicoNoSaveCena(List<SceneObjectSaveData> objetos, string tipo)
    {
        int quantidade = 0;
        foreach (var objeto in objetos)
        {
            if (objeto == null || !EhDadoItemPersistente(objeto)) continue;
            var estado = LerEstadoItemCena(objeto);
            if (estado != null && string.Equals(estado.itemId, tipo, StringComparison.Ordinal) && ++quantidade > 1)
                return false;
        }
        return quantidade == 1;
    }

    private ItemPersistente EncontrarItemSoltoMesmoTipoParaBloquearDuplicacao(
        List<ItemPersistente> itens,
        string itemId,
        HashSet<ItemPersistente> itensUsados,
        HashSet<string> idsReservados = null, bool ignorarOriginaisComOrigem = false)
    {
        if (string.IsNullOrWhiteSpace(itemId))
            return null;

        string itemIdNormalizado = itemId.Trim();

        for (int i = 0; i < itens.Count; i++)
        {
            ItemPersistente item = itens[i];
            if (item == null || itensUsados.Contains(item))
                continue;

            if (ItemEstaNoInventarioOuSlot(item))
                continue;

            // Uma instancia sem origem pode ser um clone legitimo ao lado de
            // originais da cena. Nao adotar nem bloquear esses originais por tipo.
            // Objetos sem origem continuam sujeitos a ambiguidade e bloqueio.
            if (ignorarOriginaisComOrigem && idsReservados != null &&
                ItemPersistente.InstanciaIdEhGuidValido(item.OrigemCenaId) && idsReservados.Contains(item.OrigemCenaId))
                continue;

            // Este objeto pertence a outro registro do mesmo save, mesmo que seja processado depois.
            if (idsReservados != null && idsReservados.Contains(item.ObterInstanciaIdSemGerar()))
                continue;

            if (item.CorrespondeAoItemId(itemIdNormalizado))
                return item;
        }

        return null;
    }

    private ItemPersistente EncontrarItemSoltoComIdRuntimeParaMigrar(
        List<ItemPersistente> itens,
        string itemId,
        HashSet<ItemPersistente> itensUsados,
        out int candidatos,
        HashSet<string> idsReservados = null, bool ignorarOriginaisComOrigem = false, bool permitirOriginalPersistente = false)
    {
        candidatos = 0;

        if (string.IsNullOrWhiteSpace(itemId))
            return null;

        string itemIdNormalizado = itemId.Trim();
        ItemPersistente encontrado = null;

        for (int i = 0; i < itens.Count; i++)
        {
            ItemPersistente item = itens[i];
            if (item == null || itensUsados.Contains(item))
                continue;

            if (ItemEstaNoInventarioOuSlot(item))
                continue;

            // Uma instancia sem origem pode ser um clone legitimo ao lado de
            // originais da cena. Nao adotar nem bloquear esses originais por tipo.
            // Objetos sem origem continuam sujeitos a ambiguidade e bloqueio.
            if ((ignorarOriginaisComOrigem || permitirOriginalPersistente) && idsReservados != null &&
                ItemPersistente.InstanciaIdEhGuidValido(item.OrigemCenaId) && idsReservados.Contains(item.OrigemCenaId))
                continue;

            // Este objeto pertence a outro registro do mesmo save, mesmo que seja processado depois.
            if (idsReservados != null && idsReservados.Contains(item.ObterInstanciaIdSemGerar()))
                continue;

            // IDs de cena podem ter sido regenerados no Editor. Somente saves com
            // origem explicita podem migrar um original persistente unico do mesmo tipo.
            // Nunca roubar originais reservados para outros registros ou itens do inventario.
            if (!item.InstanciaIdFoiGeradoEmRuntime() &&
                !(permitirOriginalPersistente && ItemPersistente.InstanciaIdEhGuidValido(item.OrigemCenaId)))
                continue;

            if (!item.CorrespondeAoItemId(itemIdNormalizado))
                continue;

            candidatos++;
            encontrado = item;
        }

        return candidatos == 1 ? encontrado : null;
    }

    private List<ItemPersistente> ObterItensPersistentesSoltosCena()
    {
        ItemPersistente[] itens = FindObjectsByType<ItemPersistente>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        List<ItemPersistente> resultado = new List<ItemPersistente>();
        for (int i = 0; i < itens.Length; i++)
        {
            if (itens[i] != null && !ItemEstaNoInventarioOuSlot(itens[i]))
                resultado.Add(itens[i]);
        }

        return resultado;
    }

    private void RemoverDuplicatasItensSoltos(
        List<ItemPersistente> existentesAntes,
        HashSet<ItemPersistente> itensUsados,
        HashSet<string> instanciaIdsSalvos)
    {
        for (int i = 0; i < existentesAntes.Count; i++)
        {
            ItemPersistente item = existentesAntes[i];
            if (item == null || itensUsados.Contains(item))
                continue;

            if (ItemEstaNoInventarioOuSlot(item))
                continue;

            string instanciaId = item.ObterInstanciaId();
            if (string.IsNullOrWhiteSpace(instanciaId) || !instanciaIdsSalvos.Contains(instanciaId.Trim()))
                continue;

            if (remocoesDuranteCarga != null) remocoesDuranteCarga.Add(item.gameObject);
            else Destroy(item.gameObject);
        }
    }

    private bool ItemDeveSerSalvoComoCena(ItemPersistente item)
    {
        return item != null && item.GetComponent<Cocumelo>() == null &&
               (item.DeveSalvarComoCena() || !string.IsNullOrEmpty(GerenciadorEquipamentosPlayer.IdentificarPosicaoVestida(item.gameObject))) &&
               !ItemEstaNoInventarioOuSlot(item);
    }

    private bool ItemEstaNoInventarioOuSlot(ItemPersistente item)
    {
        return item != null &&
               (item.EstaNoInventario() || item.GetComponentInParent<SlotInventario>(true) != null);
    }

    private bool EhDadoItemPersistente(SceneObjectSaveData data)
    {
        if (data == null)
            return false;

        if (string.Equals(data.tipoObjeto, TipoObjetoItemPersistente, StringComparison.Ordinal))
            return true;

        return !string.IsNullOrWhiteSpace(data.objectId) &&
               data.objectId.StartsWith(PrefixoObjetoItemPersistente, StringComparison.Ordinal);
    }

    private static void MigrarIdPlayerDaCena(
        List<SceneObjectSaveData> objetosCena, Dictionary<string, ISalvavel> registrados)
    {
        foreach (SceneObjectSaveData registro in objetosCena)
        {
            if (!string.Equals(registro.tipoObjeto, "Player", StringComparison.Ordinal) ||
                registrados.ContainsKey(registro.objectId))
                continue;

            string idAtual;
            if (registro.objectId == IdPlayerCorpoInteiro)
                idAtual = IdPlayerNormal;
            else if (registro.objectId == IdPlayerNormal)
                idAtual = IdPlayerCorpoInteiro;
            else
                continue;

            if (!registrados.TryGetValue(idAtual, out ISalvavel objeto) ||
                !(objeto is ObjetoPersistente destino) || !destino.gameObject.activeInHierarchy ||
                !destino.CompareTag("Player"))
                continue;

            if (objetosCena.Exists(outro => outro.objectId == idAtual))
                throw new InvalidDataException("Save contem dois registros para o mesmo Player.");

            registro.objectId = idAtual;
            // A escala local pertence ao rig da cena atual.
            Vector3 escalaAtual = destino.transform.localScale;
            registro.scaleX = escalaAtual.x;
            registro.scaleY = escalaAtual.y;
            registro.scaleZ = escalaAtual.z;
        }
    }

    private Dictionary<string, ISalvavel> CriarMapaObjetosRegistrados()
    {
        Dictionary<string, ISalvavel> mapa = new Dictionary<string, ISalvavel>();
        for (int i = 0; i < objetosRegistrados.Count; i++)
        {
            ISalvavel objeto = objetosRegistrados[i];
            if (ObjetoEhNulo(objeto))
                continue;

            string id = objeto.ObterId();
            if (string.IsNullOrWhiteSpace(id))
                throw new InvalidDataException("Objeto persistente sem ID.");
            if (mapa.ContainsKey(id))
                throw new InvalidDataException("ID de objeto persistente duplicado: " + id);

            mapa.Add(id, objeto);
        }

        return mapa;
    }

    private void RegistrarObjetosSalvaveisNaCena()
    {
        MonoBehaviour[] componentes = FindObjectsByType<MonoBehaviour>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < componentes.Length; i++)
        {
            if (componentes[i] is ISalvavel salvavel)
                RegistrarObjeto(salvavel);
        }
    }

    private List<InventorySaveData> CapturarInventarioAtual()
    {
        IInventarioSalvavel inventarioSalvavel = EncontrarInventarioSalvavel();
        if (inventarioSalvavel == null)
        {
            throw new InvalidOperationException("Inventario indisponivel para salvar.");
        }

        return inventarioSalvavel.SalvarInventario() ?? new List<InventorySaveData>();
    }

    private void RestaurarInventario(List<InventorySaveData> itens)
    {
        var adapter = EncontrarInventarioSalvavel() as InventarioSaveAdapter;
        if (adapter == null) throw new InvalidOperationException("Adapter do inventario indisponivel.");
        if (!adapter.TentarCarregarInventario(itens, out string erro))
            throw new InvalidOperationException(erro);
    }

    private IInventarioSalvavel EncontrarInventarioSalvavel()
    {
        InventarioSaveAdapter adapter = FindFirstObjectByType<InventarioSaveAdapter>();
        if (adapter != null)
            return adapter;

        MonoBehaviour[] componentes = FindObjectsByType<MonoBehaviour>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < componentes.Length; i++)
        {
            if (componentes[i] is IInventarioSalvavel inventarioSalvavel)
                return inventarioSalvavel;
        }

        return null;
    }

    private void CapturarStatusPlayer(StatusPlayer status, PlayerSaveData data)
    {
        data.level = ObterInteiroStatus(status, "GetNivel", "nivel");
        data.xp = ObterInteiroStatus(status, "GetExperienciaAtual", "experienciaAtual");
        data.experienciaParaProximoNivel = ObterInteiroStatus(
            status,
            "GetExperienciaParaProximoNivel",
            "experienciaParaProximoNivel");
        data.vidaAtual = ObterInteiroStatus(status, "GetVidaAtual", "vidaAtual");
        data.vidaMaxima = ObterInteiroStatus(status, "GetVidaMaximaBase", "vidaMaxima");
        data.manaAtual = ObterInteiroStatus(status, "GetManaAtual", "manaAtual");
        data.manaMaxima = ObterInteiroStatus(status, "GetManaMaximaBase", "manaMaxima");
        data.reinUnidades = ObterReinUnidadesStatus(status);
        data.statusDetalhadoSalvo = true;
        data.pontosStatusDisponiveis = ObterInteiroStatus(status, "GetPontosStatusDisponiveis", "pontosStatusDisponiveis");
        data.forca = ObterInteiroStatus(status, "GetForca", "forca");
        data.constituicao = ObterInteiroStatus(status, "GetConstituicao", "constituicao");
        data.agilidade = ObterInteiroStatus(status, "GetAgilidade", "agilidade");
        data.velocidade = ObterInteiroStatus(status, "GetVelocidade", "velocidade");
        data.inteligencia = ObterInteiroStatus(status, "GetInteligencia", "inteligencia");
        data.espirito = ObterInteiroStatus(status, "GetEspirito", "espirito");
        data.sorte = ObterInteiroStatus(status, "GetSorte", "sorte");
        data.destreza = ObterInteiroStatus(status, "GetDestreza", "destreza");
        data.vigor = ObterInteiroStatus(status, "GetVigor", "vigor");
        data.percepcao = ObterInteiroStatus(status, "GetPercepcao", "percepcao");
        data.resistencia = ObterInteiroStatus(status, "GetResistencia", "resistencia");
        data.mana = ObterInteiroStatus(status, "GetMana", "mana");
        data.carisma = ObterInteiroStatus(status, "GetCarisma", "carisma");
        data.critico = ObterInteiroStatus(status, "GetCritico", "critico");
        data.defesa = ObterInteiroStatus(status, "GetDefesa", "defesa");
    }

    private void RestaurarStatusPlayer(StatusPlayer status, PlayerSaveData data)
    {
        if (!StatusSalvoEhValido(data))
            return;

        // O StatusPlayer atual nao possui setters publicos para todos os campos.
        // Para teste local, usamos reflexao nos campos serializados existentes.
        DefinirInteiroStatus(status, "nivel", data.level);
        DefinirInteiroStatus(status, "experienciaAtual", data.xp);
        if (data.experienciaParaProximoNivel > 0)
        {
            DefinirInteiroStatus(
                status,
                "experienciaParaProximoNivel",
                data.experienciaParaProximoNivel);
        }
        DefinirInteiroStatus(status, "vidaAtual", data.vidaAtual);
        DefinirInteiroStatus(status, "vidaMaxima", data.vidaMaxima);
        DefinirInteiroStatus(status, "manaAtual", data.manaAtual);
        DefinirInteiroStatus(status, "manaMaxima", data.manaMaxima);
        DefinirReinUnidadesStatus(status, data.reinUnidades);
        DefinirInteiroStatus(status, "forca", data.forca);
        DefinirInteiroStatus(status, "constituicao", data.constituicao);
        DefinirInteiroStatus(status, "agilidade", data.agilidade);
        DefinirInteiroStatus(status, "velocidade", data.velocidade);
        DefinirInteiroStatus(status, "inteligencia", data.inteligencia);
        DefinirInteiroStatus(status, "espirito", data.espirito);
        DefinirInteiroStatus(status, "sorte", data.sorte);

        if (data.statusDetalhadoSalvo)
        {
            DefinirInteiroStatus(status, "pontosStatusDisponiveis", data.pontosStatusDisponiveis);
            DefinirInteiroStatus(status, "destreza", data.destreza);
            DefinirInteiroStatus(status, "vigor", data.vigor);
            DefinirInteiroStatus(status, "percepcao", data.percepcao);
            DefinirInteiroStatus(status, "resistencia", data.resistencia);
            DefinirInteiroStatus(status, "mana", data.mana);
            DefinirInteiroStatus(status, "carisma", data.carisma);
            DefinirInteiroStatus(status, "critico", data.critico);
            DefinirInteiroStatus(status, "defesa", data.defesa);
        }

        NotificarStatusAlterado(status);
    }

    private bool StatusSalvoEhValido(PlayerSaveData data)
    {
        if (data == null)
            return false;

        if (data.statusDetalhadoSalvo)
            return true;

        // Compatibilidade com saves anteriores ao marcador. Um status realmente
        // capturado sempre possuia limites positivos de vida e mana. O arquivo
        // gerado sem Player referenciado deixa todos esses campos em zero.
        return data.vidaMaxima > 0 && data.manaMaxima > 0;
    }

    private int ObterInteiroStatus(StatusPlayer status, string nomeGetter, string nomeCampo)
    {
        if (status == null)
            return 0;

        Type tipo = status.GetType();
        MethodInfo metodo = tipo.GetMethod(nomeGetter, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (metodo != null && metodo.ReturnType == typeof(int))
            return (int)metodo.Invoke(status, null);

        FieldInfo campo = tipo.GetField(nomeCampo, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (campo != null && campo.FieldType == typeof(int))
            return (int)campo.GetValue(status);

        return 0;
    }

    private long ObterReinUnidadesStatus(StatusPlayer status)
    {
        if (status == null)
            return 0L;

        CarteiraReinPlayer carteira = status.ObterCarteiraRein();
        return carteira != null ? carteira.ReinUnidades : 0L;
    }

    private void DefinirReinUnidadesStatus(StatusPlayer status, long reinUnidades)
    {
        if (status == null)
            return;

        CarteiraReinPlayer carteira = status.ObterCarteiraRein();
        if (carteira != null)
            carteira.DefinirSaldoPorUnidades(reinUnidades);
    }

    private void DefinirInteiroStatus(StatusPlayer status, string nomeCampo, int valor)
    {
        if (status == null)
            return;

        FieldInfo campo = status.GetType().GetField(
            nomeCampo,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (campo != null && campo.FieldType == typeof(int))
            campo.SetValue(status, valor);
    }

    private void NotificarStatusAlterado(StatusPlayer status)
    {
        MethodInfo metodo = status.GetType().GetMethod(
            "NotificarStatusAlterado",
            BindingFlags.Instance | BindingFlags.NonPublic);

        metodo?.Invoke(status, null);
    }

    private string DecodificarConteudoSave(string conteudo)
    {
        if (!usarBase64)
            return conteudo;

        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(conteudo));
        }
        catch (Exception)
        {
            { }
            return conteudo;
        }
    }

    private bool ObjetoEhNulo(ISalvavel objeto)
    {
        if (objeto == null)
            return true;

        return objeto is UnityEngine.Object unityObject && unityObject == null;
    }

    private bool ObjetoEstaNoInventario(ISalvavel objeto)
    {
        if (!(objeto is Component componente))
            return false;

        ItemPersistente itemPersistente = componente.GetComponent<ItemPersistente>();
        if (itemPersistente != null && ItemEstaNoInventarioOuSlot(itemPersistente))
            return true;

        EstadoItemInventario estado = componente.GetComponent<EstadoItemInventario>();
        if (estado != null && estado.estaNoInventario)
            return true;

        return componente.GetComponentInParent<SlotInventario>(true) != null;
    }

    private bool ObjetoPossuiItemPersistente(ISalvavel objeto)
    {
        if (!(objeto is Component componente))
            return false;

        return componente.GetComponent<ItemPersistente>() != null;
    }

    private static bool EscalaValida(Vector3 escala)
    {
        const float minimo = 0.0001f;
        return VetorFinito(escala) &&
               Mathf.Abs(escala.x) > minimo &&
               Mathf.Abs(escala.y) > minimo &&
               Mathf.Abs(escala.z) > minimo;
    }

    private static bool VetorFinito(Vector3 valor)
    {
        return ValorFinito(valor.x) && ValorFinito(valor.y) && ValorFinito(valor.z);
    }

    private static bool ValorFinito(float valor)
    {
        return !float.IsNaN(valor) && !float.IsInfinity(valor);
    }

}
