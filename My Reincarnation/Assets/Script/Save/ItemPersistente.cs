using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

[DisallowMultipleComponent]
public class ItemPersistente : MonoBehaviour
{
    [Header("Identificacao do Item")]
    [Tooltip("ID automatico e imutavel do TIPO do item. Objetos do mesmo prefab compartilham este valor.")]
    [SerializeField, HideInInspector] private string tipoItemId = "";
    [SerializeField] private string[] idsDeTipoAnteriores;
    [Tooltip("Nome/ID antigo mantido somente para migrar saves existentes.")]
    [SerializeField, HideInInspector] private string itemId = "";
    [SerializeField] private string nomeItem = "";
    [SerializeField] private GameObject prefabReferencia;

    [Header("Save")]
    [SerializeField] private bool salvarNoInventario = true;
    [SerializeField] private bool usarNomeDoObjetoSeIdVazio = true;
    [SerializeField] private bool destruirOriginalAoCarregarSeEstiverNoInventario = true;

    [Header("Estado Runtime")]
    [SerializeField] private bool estaNoInventario;
    [SerializeField] private bool salvarQuandoSoltoNaCena = true;
    [Tooltip("GUID exclusivo desta copia. Prefabs devem manter este campo vazio.")]
    [SerializeField, HideInInspector] private string instanciaId = "";

    [Header("Estado")]
    [SerializeField] private float durabilidadeAtual = -1f;
    [SerializeField] private string dadosExtrasJson;

    public bool SalvarNoInventario => salvarNoInventario;
    public bool DestruirOriginalAoCarregarSeEstiverNoInventario => destruirOriginalAoCarregarSeEstiverNoInventario;
    public GameObject PrefabReferencia => prefabReferencia;

    [SerializeField, HideInInspector] private string origemCenaId;
    public string OrigemCenaId => origemCenaId;
    internal Action CapturarIdentidadeRuntime()
    {
        bool gerado = instanciaIdGeradoEmRuntime;
        return () => instanciaIdGeradoEmRuntime = gerado;
    }
    internal void DefinirOrigemCena(string id) { origemCenaId = id; }
    internal bool PossuiRespawnIntencional() => GetComponent<Respawnitem>() != null || GetComponent<Cocumelo>() != null;
    public void RegistrarConsumoPermanente()
    {
        if (!PossuiRespawnIntencional() && SaveManager.Instancia != null)
            SaveManager.Instancia.RegistrarRemocaoPermanente(origemCenaId);
    }
    private bool avisoFallbackIdMostrado;
    private bool avisoItemIdVazioMostrado;
    private bool avisoInstanciaIdRuntimeMostrado;
    private bool instanciaIdGeradoEmRuntime;

    [Serializable]
    public class EstadoCenaItem
    {
        public bool possuiPontoCogumelo, cogumeloColetado, cogumeloReposicao;
        public bool coletaJogadorConfirmada;
        public Vector3 pontoCogumelo, rotacaoPontoCogumelo;
        public float distanciaPontoCogumelo, tempoPontoCogumelo, alturaPontoCogumelo;
        public string posicaoEquipamento; // Vazio nos saves antigos e em itens soltos.
        public string itemId;
        public string nomeItem;
        public string instanciaId;
        public string origemCenaId;
        public float durabilidade;
        public string dadosExtrasJson;
        public bool respawnItemDesarmado;
        public bool possuiDurabilidadeManopla;
        public float durabilidadeMaximaManopla;
        public bool possuiDurabilidadePeitoral;
        public float durabilidadeMaximaPeitoral;
        public bool possuiDurabilidadeElmo;
        public float durabilidadeMaximaElmo;
        public bool possuiDurabilidadeEspada;
        public float durabilidadeMaximaEspada;
    }

    private void Awake()
    {
        GarantirTipoItemId();
        GarantirInstanciaIdRuntime();
        ValidarIdentificacaoRuntime();
    }

    private bool poseMonitorada;
    private bool poseAlterada;
    private Vector3 ultimaPosicaoMonitorada;
    private Quaternion ultimaRotacaoMonitorada;
    private float instanteUltimaMudanca;

    private void Update()
    {
        var save = SaveManager.Instancia;
        if (save == null || (save.EstadoCarregamento != SaveManager.EstadoCarga.Concluido &&
            save.EstadoCarregamento != SaveManager.EstadoCarga.SessaoNova) ||
            !DeveSalvarComoCena() || PossuiRespawnIntencional())
        {
            poseMonitorada = false;
            poseAlterada = false;
            return;
        }
        if (!poseMonitorada)
        {
            ultimaPosicaoMonitorada = transform.position;
            ultimaRotacaoMonitorada = transform.rotation;
            poseMonitorada = true;
            return;
        }
        if ((transform.position - ultimaPosicaoMonitorada).sqrMagnitude > 0.000001f ||
            Quaternion.Angle(transform.rotation, ultimaRotacaoMonitorada) > 0.1f)
        {
            ultimaPosicaoMonitorada = transform.position;
            ultimaRotacaoMonitorada = transform.rotation;
            instanteUltimaMudanca = Time.unscaledTime;
            poseAlterada = true;
        }
        if (!poseAlterada || Time.unscaledTime - instanteUltimaMudanca < 0.5f) return;
        var pegavel = GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
        if (pegavel != null && pegavel.isSelected) return;
        poseAlterada = false;
        save.SolicitarSalvamentoInventario();
    }

    private void Reset()
    {
        PreencherReferenciaPrefab();
        GarantirTipoItemId();
    }

    private void OnValidate()
    {
        PreencherReferenciaPrefab();
        GarantirTipoItemId();
    }

    public string ObterItemId()
    {
        return ObterTipoItemId();
    }

    public string ObterTipoItemId()
    {
        GarantirTipoItemId();
        return string.IsNullOrWhiteSpace(tipoItemId) ? string.Empty : tipoItemId.Trim();
    }

    public string ObterItemIdLegado()
    {
        return string.IsNullOrWhiteSpace(itemId) ? string.Empty : itemId.Trim();
    }

    internal IReadOnlyList<string> IdsDeTipoAnteriores => idsDeTipoAnteriores;

    internal bool CorrespondeAIdDeTipoAnterior(string id)
    {
        if (idsDeTipoAnteriores == null || string.IsNullOrWhiteSpace(id))
            return false;

        string normalizado = id.Trim();
        foreach (string anterior in idsDeTipoAnteriores)
            if (string.Equals(anterior?.Trim(), normalizado, StringComparison.Ordinal))
                return true;

        return false;
    }

    public bool CorrespondeAoItemId(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return false;

        string normalizado = id.Trim();
        return string.Equals(ObterTipoItemId(), normalizado, StringComparison.Ordinal) ||
               CorrespondeAIdDeTipoAnterior(normalizado) ||
               string.Equals(ObterItemIdLegado(), normalizado, StringComparison.Ordinal) ||
               string.Equals(ObterNomeItem(), normalizado, StringComparison.Ordinal);
    }

    private string ObterFonteLegadaDoTipo()
    {
        if (!string.IsNullOrWhiteSpace(itemId))
            return itemId.Trim();

        if (!usarNomeDoObjetoSeIdVazio)
            return string.Empty;

        string idFallback = gameObject.name.Replace("(Clone)", string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(idFallback))
            return string.Empty;

        if (!avisoFallbackIdMostrado)
        {
            { }
            avisoFallbackIdMostrado = true;
        }

        return idFallback;
    }

    public string ObterItemIdSemFallback()
    {
        return ObterTipoItemId();
    }

    public string ObterInstanciaId()
    {
        GarantirInstanciaIdRuntime();
        return instanciaId;
    }

    public bool PossuiInstanciaIdValido()
    {
        return InstanciaIdEhGuidValido(instanciaId);
    }

    public bool InstanciaIdFoiGeradoEmRuntime()
    {
        return instanciaIdGeradoEmRuntime;
    }

    public string ObterInstanciaIdSemGerar()
    {
        return InstanciaIdEhGuidValido(instanciaId) ? instanciaId.Trim() : string.Empty;
    }

    public void DefinirInstanciaId(string novoId)
    {
        if (!InstanciaIdEhGuidValido(novoId))
        {
            instanciaId = Guid.NewGuid().ToString("N");
            instanciaIdGeradoEmRuntime = true;
            return;
        }

        instanciaId = novoId.Trim();
        instanciaIdGeradoEmRuntime = false;
    }

    public bool EstaNoInventario()
    {
        EstadoItemInventario estadoInventario = GetComponent<EstadoItemInventario>();
        return estaNoInventario || (estadoInventario != null && estadoInventario.estaNoInventario);
    }

    public void MarcarComoNoInventario()
    {
        estaNoInventario = true;
        GetComponent<Cocumelo>()?.NotificarEntradaInventario();
        GetComponent<Cocumelo>()?.DesarmarComoItemColetado();
        GarantirInstanciaIdRuntime();
    }

    public void MarcarComoSoltoNaCena()
    {
        estaNoInventario = false;
        GarantirInstanciaIdRuntime();
    }

    public bool DeveSalvarComoCena()
    {
        return salvarQuandoSoltoNaCena && !EstaNoInventario();
    }

    public InventorySaveData CriarSaveData(int slot, int quantidade, bool equipado)
    {
        GetComponent<Machado>()?.PrepararSorteioParaSalvar();
        GetComponent<Picareta>()?.PrepararSorteioParaSalvar();
        GetComponent<Escudo>()?.PrepararSorteioParaSalvar();
        float durabilidade = LerDurabilidade();
        float maxima = LerDurabilidadeMaxima();

        return new InventorySaveData
        {
            itemId = ObterItemId(),
            nomeItem = ObterNomeItem(),
            instanciaId = ObterInstanciaId(),
            origemCenaId = origemCenaId,
            instanciaIds = new System.Collections.Generic.List<string> { ObterInstanciaId() },
            instanciaCriadaEmRuntime = InstanciaIdFoiGeradoEmRuntime(),
            quantidade = Mathf.Max(1, quantidade),
            slot = slot,
            estaNoInventario = true,
            durabilidade = durabilidade,
            possuiDurabilidadeMaxima = durabilidade >= 0f && maxima > 0f,
            durabilidadeMaxima = maxima,
            equipado = equipado,
            dadosExtrasJson = CapturarExtrasManoplas()
        };
    }

    public void AplicarSaveData(InventorySaveData data)
    {
        if (data == null)
            return;

        AplicarItemIdLegadoSeNecessario(data.itemId);
        if (!string.IsNullOrEmpty(data.origemCenaId)) origemCenaId = data.origemCenaId;

        if (!string.IsNullOrWhiteSpace(data.nomeItem))
            nomeItem = data.nomeItem;

        if (!string.IsNullOrWhiteSpace(data.instanciaId))
            DefinirInstanciaId(data.instanciaId);

        if (data.possuiDurabilidadeMaxima)
        {
            Component componente = ObterComponenteDuravel();
            if (componente == null ||
                (!TentarEscreverNumero(componente, "vidaMaxima", data.durabilidadeMaxima) &&
                 !TentarEscreverNumero(componente, "durabilidadeMaxima", data.durabilidadeMaxima)))
                throw new InvalidOperationException("Componente de durabilidade incompativel: " + data.instanciaId);
        }
        maximaEspadaLegadaParaCarga = data.possuiDurabilidadeMaxima ? data.durabilidadeMaxima : 0f;
        durabilidadeAtual = data.durabilidade;
        dadosExtrasJson = data.dadosExtrasJson;
        RestaurarExtrasManoplas();
        // Uma copia restaurada pelo inventario ja foi coletada; nunca cria ponto.
        GetComponent<Cocumelo>()?.DesarmarComoItemColetado();

        if (durabilidadeAtual >= 0f)
        {
            EscreverDurabilidade(durabilidadeAtual);
            if (data.possuiDurabilidadeMaxima)
            {
                Component componente = ObterComponenteDuravel();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var campo = componente.GetType().GetField("quebrado", flags) ??
                            componente.GetType().GetField("quebrada", flags) ??
                            componente.GetType().GetField("arcoQuebrado", flags);
                if (campo != null && campo.FieldType == typeof(bool))
                    campo.SetValue(componente, durabilidadeAtual <= 0f);
            }
        }
    }

    public float LerDurabilidade()
    {
        float durabilidade = LerDurabilidadePorReflexao();
        durabilidadeAtual = durabilidade;
        return durabilidade;
    }

    public string ObterNomeItem()
    {
        if (!string.IsNullOrWhiteSpace(nomeItem))
            return nomeItem.Trim();

        return gameObject.name;
    }

    [Serializable]
    private class ExtrasManoplas
    {
        public string formato;
        public string anteriores;
        public string manoplas;
    }

    [Serializable]
    private class ExtrasPeitoral
    {
        public string formato;
        public string anteriores;
        public string peitoral;
    }

    private static ExtrasPeitoral LerExtrasPeitoral(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var extras = JsonUtility.FromJson<ExtrasPeitoral>(json);
            return extras != null && extras.formato == "my-reincarnation.peitoral.v1" ? extras : null;
        }
        catch (Exception) { return null; }
    }

    [Serializable]
    private class ExtrasElmo
    {
        public string formato;
        public string anteriores;
        public string elmo;
    }

    private static ExtrasElmo LerExtrasElmo(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var extras = JsonUtility.FromJson<ExtrasElmo>(json);
            return extras != null && extras.formato == "my-reincarnation.elmo.v1" ? extras : null;
        }
        catch (Exception) { return null; }
    }

    [Serializable]
    private class ExtrasEspada
    {
        public string formato;
        public string anteriores;
        public string espada;
    }
    private static ExtrasEspada LerExtrasEspada(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var extras = JsonUtility.FromJson<ExtrasEspada>(json);
            return extras != null && extras.formato == "my-reincarnation.espada.v1" ? extras : null;
        }
        catch (Exception) { return null; }
    }

    // Flecha que pertence a ESTE item. Ignora flechas de itens aninhados (ex.: flechas dentro de um arco).
    private Flecha ObterFlechaDoProprioItem()
    {
        if (GetComponent<Arco>() != null)
            return null;

        Flecha[] flechas = GetComponentsInChildren<Flecha>(true);
        for (int i = 0; i < flechas.Length; i++)
        {
            Flecha candidata = flechas[i];
            if (candidata != null && candidata.GetComponentInParent<ItemPersistente>(true) == this)
                return candidata;
        }

        return null;
    }

    private string CapturarExtrasManoplas()
    {
        var flecha = ObterFlechaDoProprioItem();
        if (flecha != null) return flecha.CapturarUsosJson() ?? dadosExtrasJson;
        // Arcos nao possuem estado extra proprio: as flechas guardadas/encaixadas nele sao itens a parte.
        if (GetComponent<Arco>() != null) return dadosExtrasJson;

        var machado = GetComponent<Machado>();
        if (machado != null) return machado.CapturarSorteioJson(dadosExtrasJson);
        var picareta = GetComponent<Picareta>();
        if (picareta != null) return picareta.CapturarSorteioJson(dadosExtrasJson);
        var escudo = GetComponent<Escudo>();
        if (escudo != null) return escudo.CapturarSorteioJson(dadosExtrasJson);

        var espada = GetComponent<Espada>();
        if (espada != null && GetComponent<EquiparManoplas>() == null &&
            GetComponent<EquiparPeitoral>() == null && GetComponent<EquiparElmo>() == null)
        {
            if (!espada.Gerado) return dadosExtrasJson;
            var extras = LerExtrasEspada(dadosExtrasJson) ??
                new ExtrasEspada { formato = "my-reincarnation.espada.v1", anteriores = dadosExtrasJson };
            extras.espada = espada.ExportarEstadoJson();
            return JsonUtility.ToJson(extras);
        }
        var elmo = GetComponent<EquiparElmo>();
        if (elmo != null)
        {
            if (!elmo.Gerado) return dadosExtrasJson;
            var extras = LerExtrasElmo(dadosExtrasJson) ??
                new ExtrasElmo { formato = "my-reincarnation.elmo.v1", anteriores = dadosExtrasJson };
            extras.elmo = elmo.ExportarEstadoJson();
            return JsonUtility.ToJson(extras);
        }
        var peitoral = GetComponent<EquiparPeitoral>();
        if (peitoral != null)
        {
            if (!peitoral.Gerado) return dadosExtrasJson;
            var extras = LerExtrasPeitoral(dadosExtrasJson) ??
                new ExtrasPeitoral { formato = "my-reincarnation.peitoral.v1", anteriores = dadosExtrasJson };
            extras.peitoral = peitoral.ExportarEstadoJson();
            return JsonUtility.ToJson(extras);
        }
        EquiparManoplas atributos = GetComponent<EquiparManoplas>();
        if (atributos == null || !atributos.Gerado) return dadosExtrasJson;
        ExtrasManoplas envelope = LerExtrasManoplas();
        if (envelope == null)
            envelope = new ExtrasManoplas { formato = "my-reincarnation.manoplas.v1", anteriores = dadosExtrasJson };
        envelope.manoplas = atributos.ExportarEstadoJson();
        return JsonUtility.ToJson(envelope);
    }

    private ExtrasManoplas LerExtrasManoplas() => LerExtrasManoplas(dadosExtrasJson);

    private static ExtrasManoplas LerExtrasManoplas(string dadosExtrasJson)
    {
        if (string.IsNullOrWhiteSpace(dadosExtrasJson)) return null;
        try
        {
            ExtrasManoplas extras = JsonUtility.FromJson<ExtrasManoplas>(dadosExtrasJson);
            return extras != null && extras.formato == "my-reincarnation.manoplas.v1" ? extras : null;
        }
        catch (Exception) { return null; }
    }

    public static void ValidarExtrasNoPrefab(GameObject prefab, string dadosExtrasJson)
    {
        if (Flecha.LerUsosJson(dadosExtrasJson) != null)
        {
            if (prefab == null || prefab.GetComponentInChildren<Flecha>(true) == null)
                throw new System.IO.InvalidDataException("Dados de usos sem componente de flecha.");
            return;
        }

        if (Machado.LerSorteioJson(dadosExtrasJson) != null)
        {
            if (prefab == null || prefab.GetComponent<Machado>() == null)
                throw new System.IO.InvalidDataException("Sorteio sem componente de machado.");
            return;
        }

        if (Picareta.LerSorteioJson(dadosExtrasJson) != null)
        {
            if (prefab == null || prefab.GetComponent<Picareta>() == null)
                throw new System.IO.InvalidDataException("Sorteio sem componente de picareta.");
            return;
        }

        if (Escudo.LerSorteioJson(dadosExtrasJson) != null)
        {
            if (prefab == null || prefab.GetComponent<Escudo>() == null)
                throw new System.IO.InvalidDataException("Sorteio sem componente de escudo.");
            return;
        }

        var espada = LerExtrasEspada(dadosExtrasJson);
        if (espada != null)
        {
            if (prefab == null || prefab.GetComponent<Espada>() == null || string.IsNullOrWhiteSpace(espada.espada))
                throw new System.IO.InvalidDataException("Dados de espada sem componente ou estado correspondente.");
            Espada.LerEValidarEstadoJson(espada.espada);
            return;
        }
        var elmo = LerExtrasElmo(dadosExtrasJson);
        if (elmo != null)
        {
            if (prefab == null || prefab.GetComponent<EquiparElmo>() == null || string.IsNullOrWhiteSpace(elmo.elmo))
                throw new System.IO.InvalidDataException("Dados de elmo sem componente ou estado correspondente.");
            EquiparElmo.LerEValidarEstadoJson(elmo.elmo);
            return;
        }
        var peitoral = LerExtrasPeitoral(dadosExtrasJson);
        if (peitoral != null)
        {
            if (prefab == null || prefab.GetComponent<EquiparPeitoral>() == null || string.IsNullOrWhiteSpace(peitoral.peitoral))
                throw new System.IO.InvalidDataException("Dados de peitoral sem componente ou estado correspondente.");
            EquiparPeitoral.LerEValidarEstadoJson(peitoral.peitoral);
            return;
        }
        ExtrasManoplas extras = LerExtrasManoplas(dadosExtrasJson);
        if (extras == null) return;
        if (prefab == null || prefab.GetComponent<EquiparManoplas>() == null || string.IsNullOrWhiteSpace(extras.manoplas))
            throw new System.IO.InvalidDataException("Dados de manopla sem componente ou estado correspondente.");
        EquiparManoplas.LerEValidarEstadoJson(extras.manoplas);
    }

    private float maximaEspadaLegadaParaCarga;

    private void RestaurarExtrasManoplas()
    {
        var flecha = ObterFlechaDoProprioItem();
        if (flecha != null)
        {
            flecha.RestaurarUsos(Flecha.LerUsosJson(dadosExtrasJson), dadosExtrasJson);
            return;
        }

        // Arcos nao possuem estado extra proprio. Extras de outro tipo gravados num arco (saves antigos) sao
        // mantidos como estao e ignorados, em vez de bloquear o carregamento do inventario.
        if (GetComponent<Arco>() != null)
        {
            if (!string.IsNullOrWhiteSpace(dadosExtrasJson) && LerExtrasEspada(dadosExtrasJson) != null)
                Debug.LogWarning("[ItemPersistente] Arco '" + name + "' tinha extras de espada no save; ignorados.");
            return;
        }

        var machado = GetComponent<Machado>();
        if (machado != null)
        {
            machado.RestaurarSorteio(dadosExtrasJson, durabilidadeAtual);
            return;
        }

        var picareta = GetComponent<Picareta>();
        if (picareta != null)
        {
            picareta.RestaurarSorteio(dadosExtrasJson, durabilidadeAtual);
            return;
        }

        var escudo = GetComponent<Escudo>();
        if (escudo != null)
        {
            escudo.RestaurarSorteio(dadosExtrasJson, durabilidadeAtual);
            return;
        }

        var extrasEspada = LerExtrasEspada(dadosExtrasJson);
        var espada = GetComponent<Espada>();
        if (extrasEspada != null)
        {
            if (espada == null || string.IsNullOrWhiteSpace(extrasEspada.espada))
                throw new System.IO.InvalidDataException("Dados de espada sem componente ou estado correspondente.");
            espada.RestaurarEstadoJson(extrasEspada.espada);
            return;
        }
        espada?.RestaurarEstadoLegado(durabilidadeAtual, maximaEspadaLegadaParaCarga > 0f ? maximaEspadaLegadaParaCarga : espada.VidaMaximaLegada);
        maximaEspadaLegadaParaCarga = 0f;
        var extrasElmo = LerExtrasElmo(dadosExtrasJson);
        var elmo = GetComponent<EquiparElmo>();
        if (extrasElmo != null)
        {
            if (elmo == null || string.IsNullOrWhiteSpace(extrasElmo.elmo))
                throw new System.IO.InvalidDataException("Dados de elmo sem componente ou estado correspondente.");
            elmo.RestaurarEstadoJson(extrasElmo.elmo);
            return;
        }
        elmo?.PrepararMigracaoSaveLegado();
        var extrasPeitoral = LerExtrasPeitoral(dadosExtrasJson);
        var peitoral = GetComponent<EquiparPeitoral>();
        if (extrasPeitoral != null)
        {
            if (peitoral == null || string.IsNullOrWhiteSpace(extrasPeitoral.peitoral))
                throw new System.IO.InvalidDataException("Dados de peitoral sem componente ou estado correspondente.");
            peitoral.RestaurarEstadoJson(extrasPeitoral.peitoral);
            return;
        }
        peitoral?.PrepararMigracaoSaveLegado();
        ExtrasManoplas extras = LerExtrasManoplas();
        EquiparManoplas atributos = GetComponent<EquiparManoplas>();
        if (extras == null)
        {
            atributos?.PrepararMigracaoSaveLegado();
            return; // Saves anteriores continuam aceitos e recebem atributos depois da verificacao.
        }
        if (atributos == null || string.IsNullOrWhiteSpace(extras.manoplas))
            throw new System.IO.InvalidDataException("Dados de manopla sem componente ou estado correspondente.");
        atributos.RestaurarEstadoJson(extras.manoplas);
    }

    public string CriarEstadoCenaJson()
    {
        EstadoCenaItem estado = CriarEstadoCena();
        return JsonUtility.ToJson(estado);
    }

    public EstadoCenaItem CriarEstadoCena()
    {
        GetComponent<Machado>()?.PrepararSorteioParaSalvar();
        GetComponent<Picareta>()?.PrepararSorteioParaSalvar();
        GetComponent<Escudo>()?.PrepararSorteioParaSalvar();
        var estado = new EstadoCenaItem
        {
            itemId = ObterItemId(),
            nomeItem = ObterNomeItem(),
            instanciaId = ObterInstanciaId(),
            origemCenaId = origemCenaId,
            durabilidade = LerDurabilidade(),
            dadosExtrasJson = CapturarExtrasManoplas(),
            respawnItemDesarmado = RespawnItemEstaDesarmado(),
            possuiDurabilidadeManopla = GetComponent<EquiparManoplas>() != null,
            durabilidadeMaximaManopla = GetComponent<EquiparManoplas>() != null ? GetComponent<EquiparManoplas>().VidaMaxima : 0f,
            possuiDurabilidadePeitoral = GetComponent<EquiparPeitoral>() != null,
            durabilidadeMaximaPeitoral = GetComponent<EquiparPeitoral>() != null ? GetComponent<EquiparPeitoral>().VidaMaxima : 0f,
            possuiDurabilidadeElmo = GetComponent<EquiparElmo>() != null,
            durabilidadeMaximaElmo = GetComponent<EquiparElmo>() != null ? GetComponent<EquiparElmo>().VidaMaxima : 0f,
            possuiDurabilidadeEspada = GetComponent<Espada>() != null,
            durabilidadeMaximaEspada = GetComponent<Espada>() != null ? GetComponent<Espada>().VidaMaxima : 0f
        };
        GetComponent<Cocumelo>()?.CapturarEstadoRespawn(estado);
        return estado;
    }

    public void AplicarEstadoCena(EstadoCenaItem estado)
    {
        if (estado == null) return;
        ValidarDurabilidadeManoplaCena(gameObject, estado);
        ValidarPontoCogumelo(estado);
        bool originalDeCena = !string.IsNullOrEmpty(origemCenaId);
        GetComponent<Cocumelo>()?.RestaurarEstadoRespawn(estado, originalDeCena);
        if (estado.possuiDurabilidadeManopla)
            TentarEscreverNumero(GetComponent<EquiparManoplas>(), "vidaMaxima", estado.durabilidadeMaximaManopla);
        if (estado.possuiDurabilidadePeitoral)
            TentarEscreverNumero(GetComponent<EquiparPeitoral>(), "vidaMaxima", estado.durabilidadeMaximaPeitoral);
        if (estado.possuiDurabilidadeElmo)
            TentarEscreverNumero(GetComponent<EquiparElmo>(), "vidaMaxima", estado.durabilidadeMaximaElmo);
        if (estado.possuiDurabilidadeEspada)
            TentarEscreverNumero(GetComponent<Espada>(), "vidaMaxima", estado.durabilidadeMaximaEspada);

        AplicarItemIdLegadoSeNecessario(estado.itemId);
        if (!string.IsNullOrEmpty(estado.origemCenaId)) origemCenaId = estado.origemCenaId;

        if (!string.IsNullOrWhiteSpace(estado.nomeItem))
            nomeItem = estado.nomeItem.Trim();

        if (!string.IsNullOrWhiteSpace(estado.instanciaId))
            DefinirInstanciaId(estado.instanciaId);

        maximaEspadaLegadaParaCarga = estado.possuiDurabilidadeEspada ? estado.durabilidadeMaximaEspada : 0f;
        durabilidadeAtual = estado.durabilidade;
        dadosExtrasJson = estado.dadosExtrasJson;
        RestaurarExtrasManoplas();

        if (durabilidadeAtual >= 0f)
            EscreverDurabilidade(durabilidadeAtual);

        if (estado.respawnItemDesarmado)
            AplicarRespawnItemDesarmado();
    }

    public void AplicarEstadoCenaJson(string estadoJsonCena)
    {
        AplicarEstadoCena(LerEstadoCenaJson(estadoJsonCena));
    }

    public static EstadoCenaItem LerEstadoCenaJson(string estadoJsonCena)
    {
        if (string.IsNullOrWhiteSpace(estadoJsonCena))
            return null;

        try
        {
            return JsonUtility.FromJson<EstadoCenaItem>(estadoJsonCena);
        }
        catch (Exception)
        {
            { }
            return null;
        }
    }

    [ContextMenu("Mostrar ID No Console")]
    private void MostrarIdNoConsole()
    {
    }

    [ContextMenu("Mostrar ID Da Instancia No Console")]
    private void MostrarInstanciaIdNoConsole()
    {
    }

    private void GarantirInstanciaIdRuntime()
    {
        if (!Application.isPlaying || InstanciaIdEhGuidValido(instanciaId))
            return;

        instanciaId = Guid.NewGuid().ToString("N");
        instanciaIdGeradoEmRuntime = true;

        if (!avisoInstanciaIdRuntimeMostrado)
        {
            { }
            avisoInstanciaIdRuntimeMostrado = true;
        }
    }

    public static bool InstanciaIdEhGuidValido(string id)
    {
        return !string.IsNullOrWhiteSpace(id) &&
               Guid.TryParseExact(id.Trim(), "N", out _);
    }

    private void GarantirTipoItemId()
    {
#if UNITY_EDITOR
        string guidPrefab = ObterGuidPrefabNoEditor();
        if (!string.IsNullOrWhiteSpace(guidPrefab))
        {
            tipoItemId = guidPrefab;
            return;
        }
#endif

        if (!string.IsNullOrWhiteSpace(tipoItemId))
            return;

        string fonte = ObterFonteLegadaDoTipo();
        if (!string.IsNullOrWhiteSpace(fonte))
            tipoItemId = Hash128.Compute("ItemTipo:" + fonte.Trim().ToLowerInvariant()).ToString();
    }

    private void AplicarItemIdLegadoSeNecessario(string idSalvo)
    {
        if (string.IsNullOrWhiteSpace(idSalvo) || CorrespondeAoItemId(idSalvo))
            return;

        if (string.IsNullOrWhiteSpace(itemId))
            itemId = idSalvo.Trim();

        GarantirTipoItemId();
    }

    private void ValidarIdentificacaoRuntime()
    {
        if (!Application.isPlaying)
            return;

        if (string.IsNullOrWhiteSpace(ObterTipoItemId()) && !avisoItemIdVazioMostrado)
        {
            { }
            avisoItemIdVazioMostrado = true;
        }
    }

    private void PreencherReferenciaPrefab()
    {
#if UNITY_EDITOR
        if (prefabReferencia == null)
        {
            GameObject prefab = PrefabUtility.GetCorrespondingObjectFromOriginalSource(gameObject);
            if (prefab != null)
                prefabReferencia = prefab;
        }
#endif
    }

#if UNITY_EDITOR
    private string ObterGuidPrefabNoEditor()
    {
        string caminho = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(gameObject);

        if (string.IsNullOrWhiteSpace(caminho) && EditorUtility.IsPersistent(gameObject))
            caminho = AssetDatabase.GetAssetPath(gameObject);

        if (string.IsNullOrWhiteSpace(caminho) && prefabReferencia != null)
            caminho = AssetDatabase.GetAssetPath(prefabReferencia);

        return string.IsNullOrWhiteSpace(caminho)
            ? string.Empty
            : AssetDatabase.AssetPathToGUID(caminho);
    }
#endif

    public static bool EhMigracaoDurabilidadeManopla(GameObject prefab, InventorySaveData data)
    {
        return data.durabilidade == -1f && !data.possuiDurabilidadeMaxima &&
            (ObterComponenteDuravel(prefab) is EquiparManoplas || ObterComponenteDuravel(prefab) is EquiparPeitoral || ObterComponenteDuravel(prefab) is EquiparElmo);
    }

    // Compatibilidade com arcos antigos: vida atual veio do Arco, maxima do popup legado.
    public static bool MigrarDurabilidadeArcoLegado(GameObject prefab, EstadoCenaItem estado)
    {
        if (prefab == null || estado == null || !estado.possuiDurabilidadeEspada ||
            prefab.GetComponent<Arcopopup>() == null || prefab.GetComponent<Arco>() == null ||
            float.IsNaN(estado.durabilidade) || float.IsInfinity(estado.durabilidade) ||
            estado.durabilidade <= estado.durabilidadeMaximaEspada) return false;
        var extras = LerExtrasEspada(estado.dadosExtrasJson);
        if (extras == null) return false;
        var snapshot = JsonUtility.FromJson<Espada.EstadoEspada>(extras.espada);
        if (snapshot == null || !snapshot.gerado || snapshot.vidaMaxima != estado.durabilidadeMaximaEspada ||
            snapshot.vidaMaxima != 20f || snapshot.dano != 1 || snapshot.classe != ClasseManopla.Comum ||
            (snapshot.atributos != null && snapshot.atributos.Count != 0)) return false;
        var campo = typeof(Arco).GetField("durabilidadeMaxima", BindingFlags.Instance | BindingFlags.NonPublic);
        if (campo == null) return false;
        float maximaLegada = (float)campo.GetValue(prefab.GetComponent<Arco>());
        if (float.IsNaN(maximaLegada) || float.IsInfinity(maximaLegada) || maximaLegada < estado.durabilidade) return false;
        snapshot.vidaMaxima = maximaLegada;
        estado.durabilidadeMaximaEspada = maximaLegada;
        extras.espada = JsonUtility.ToJson(snapshot);
        estado.dadosExtrasJson = JsonUtility.ToJson(extras);
        return true;
    }

    public static void ValidarDurabilidadeManoplaCena(GameObject prefab, EstadoCenaItem estado)
    {
        if (estado.possuiDurabilidadeEspada &&
            (prefab == null || prefab.GetComponent<Espada>() == null ||
             float.IsNaN(estado.durabilidadeMaximaEspada) || float.IsInfinity(estado.durabilidadeMaximaEspada) ||
             estado.durabilidadeMaximaEspada <= 0f || float.IsNaN(estado.durabilidade) || float.IsInfinity(estado.durabilidade) ||
             estado.durabilidade < 0f || estado.durabilidade > estado.durabilidadeMaximaEspada))
            throw new System.IO.InvalidDataException("Durabilidade de espada de cena invalida.");
        if (estado.possuiDurabilidadeElmo &&
            (prefab == null || prefab.GetComponent<EquiparElmo>() == null ||
             float.IsNaN(estado.durabilidadeMaximaElmo) || float.IsInfinity(estado.durabilidadeMaximaElmo) ||
             estado.durabilidadeMaximaElmo <= 0f || float.IsNaN(estado.durabilidade) || float.IsInfinity(estado.durabilidade) ||
             estado.durabilidade < 0f || estado.durabilidade > estado.durabilidadeMaximaElmo))
            throw new System.IO.InvalidDataException("Durabilidade de elmo de cena invalida.");
        if (estado.possuiDurabilidadePeitoral &&
            (prefab == null || prefab.GetComponent<EquiparPeitoral>() == null ||
             float.IsNaN(estado.durabilidadeMaximaPeitoral) || float.IsInfinity(estado.durabilidadeMaximaPeitoral) ||
             estado.durabilidadeMaximaPeitoral <= 0f || float.IsNaN(estado.durabilidade) || float.IsInfinity(estado.durabilidade) ||
             estado.durabilidade < 0f || estado.durabilidade > estado.durabilidadeMaximaPeitoral))
            throw new System.IO.InvalidDataException("Durabilidade de peitoral de cena invalida.");
        if (!estado.possuiDurabilidadeManopla) return;
        if (prefab == null || prefab.GetComponent<EquiparManoplas>() == null ||
            float.IsNaN(estado.durabilidadeMaximaManopla) || float.IsInfinity(estado.durabilidadeMaximaManopla) ||
            estado.durabilidadeMaximaManopla <= 0f || float.IsNaN(estado.durabilidade) || float.IsInfinity(estado.durabilidade) ||
            estado.durabilidade < 0f || estado.durabilidade > estado.durabilidadeMaximaManopla)
            throw new System.IO.InvalidDataException("Durabilidade de manopla de cena invalida.");
    }

    public static void ValidarEstadoIndividualNoPrefab(GameObject prefab, InventorySaveData data)
    {
        ValidarExtrasNoPrefab(prefab, data.dadosExtrasJson);
        Component duravel = ObterComponenteDuravel(prefab);
        if (EhMigracaoDurabilidadeManopla(prefab, data)) return;
        if (data.durabilidade == -1f && !data.possuiDurabilidadeMaxima && duravel == null) return;
        if (duravel == null || data.durabilidade < 0f)
            throw new InvalidOperationException("Estado de durabilidade incompativel: " + data.instanciaId);
        ValidarCampoDurabilidade(duravel, "vidaAtual", "durabilidadeAtual", data.durabilidade);
        if (data.possuiDurabilidadeMaxima)
            ValidarCampoDurabilidade(duravel, "vidaMaxima", "durabilidadeMaxima", data.durabilidadeMaxima);
    }

    private static void ValidarCampoDurabilidade(Component componente, string nome, string alternativo, float valor)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var campo = componente.GetType().GetField(nome, flags) ?? componente.GetType().GetField(alternativo, flags);
        if (campo == null || (campo.FieldType != typeof(float) && campo.FieldType != typeof(int)) ||
            (campo.FieldType == typeof(int) && (valor != Math.Truncate(valor) || (double)valor > int.MaxValue)))
            throw new InvalidOperationException("Campo de durabilidade incompativel: " + componente.GetType().Name);
    }

    private float LerDurabilidadeMaxima()
    {
        Component componente = ObterComponenteDuravel();
        if (componente == null) return -1f;
        if (TentarLerNumero(componente, "VidaMaxima", out float valor) ||
            TentarLerNumero(componente, "vidaMaxima", out valor) ||
            TentarLerNumero(componente, "DurabilidadeMaxima", out valor) ||
            TentarLerNumero(componente, "durabilidadeMaxima", out valor)) return valor;
        return -1f;
    }

    private float LerDurabilidadePorReflexao()
    {
        Component componenteDuravel = ObterComponenteDuravel();
        if (componenteDuravel == null)
            return -1f;

        if (TentarLerNumero(componenteDuravel, "VidaAtual", out float valor))
            return valor;

        if (TentarLerNumero(componenteDuravel, "vidaAtual", out valor))
            return valor;

        if (TentarLerNumero(componenteDuravel, "DurabilidadeAtual", out valor))
            return valor;

        if (TentarLerNumero(componenteDuravel, "durabilidadeAtual", out valor))
            return valor;

        if (TentarLerNumero(componenteDuravel, "durabilidade", out valor))
            return valor;

        return -1f;
    }

    internal static void ValidarPontoCogumelo(EstadoCenaItem estado)
    {
        if (!estado.possuiPontoCogumelo) return;
        var p = estado.pontoCogumelo; var r = estado.rotacaoPontoCogumelo;
        float[] valores = { p.x, p.y, p.z, r.x, r.y, r.z, estado.distanciaPontoCogumelo, estado.tempoPontoCogumelo, estado.alturaPontoCogumelo };
        foreach (float valor in valores)
            if (float.IsNaN(valor) || float.IsInfinity(valor)) throw new System.IO.InvalidDataException("Ponto de cogumelo nao finito.");
        if (estado.distanciaPontoCogumelo < 0.1f || estado.tempoPontoCogumelo < 0f || estado.alturaPontoCogumelo < 0f)
            throw new System.IO.InvalidDataException("Configuracao de ponto de cogumelo invalida.");
    }

    private bool RespawnItemEstaDesarmado()
    {
        Respawnitem respawnItem = GetComponent<Respawnitem>();
        return (respawnItem != null && respawnItem.EstaDesarmadoComoItemColetado()) ||
            (GetComponent<Cocumelo>() != null && GetComponent<Cocumelo>().EstaDesarmadoComoItemColetado());
    }

    private void AplicarRespawnItemDesarmado()
    {
        Respawnitem respawnItem = GetComponent<Respawnitem>();
        if (respawnItem != null)
            respawnItem.DesarmarComoItemColetado();
        GetComponent<Cocumelo>()?.DesarmarComoItemColetado();
    }

    private void EscreverDurabilidade(float valor)
    {
        Component componenteDuravel = ObterComponenteDuravel();
        if (componenteDuravel == null)
            return;

        if (!TentarEscreverNumero(componenteDuravel, "vidaAtual", valor) &&
            !TentarEscreverNumero(componenteDuravel, "VidaAtual", valor) &&
            !TentarEscreverNumero(componenteDuravel, "durabilidadeAtual", valor) &&
            !TentarEscreverNumero(componenteDuravel, "DurabilidadeAtual", valor) &&
            !TentarEscreverNumero(componenteDuravel, "durabilidade", valor))
        {
            return;
        }

        MethodInfo atualizarVisual = componenteDuravel.GetType().GetMethod(
            "AtualizarDurabilidadeVisual",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        atualizarVisual?.Invoke(componenteDuravel, null);
    }

    private Component ObterComponenteDuravel()
    {
        return ObterComponenteDuravel(gameObject);
    }

    private static Component ObterComponenteDuravel(GameObject objeto)
    {
        return objeto.GetComponent("Equipamento") ?? (Component)objeto.GetComponent<Espada>() ??
               objeto.GetComponent("Machado") ?? objeto.GetComponent("Picareta") ??
               objeto.GetComponent("Arco") ?? objeto.GetComponent("Escudo") ?? objeto.GetComponent<EquiparManoplas>() ?? (Component)objeto.GetComponent<EquiparPeitoral>() ?? objeto.GetComponent<EquiparElmo>();
    }

    private bool TentarLerNumero(Component componente, string nome, out float valor)
    {
        valor = -1f;
        Type tipo = componente.GetType();

        PropertyInfo propriedade = tipo.GetProperty(nome, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (propriedade != null && LerValorNumerico(propriedade.GetValue(componente), out valor))
            return true;

        FieldInfo campo = tipo.GetField(nome, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return campo != null && LerValorNumerico(campo.GetValue(componente), out valor);
    }

    private bool TentarEscreverNumero(Component componente, string nome, float valor)
    {
        Type tipo = componente.GetType();

        FieldInfo campo = tipo.GetField(nome, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (campo != null)
            return EscreverValorNumerico(campo, componente, valor);

        PropertyInfo propriedade = tipo.GetProperty(nome, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (propriedade != null && propriedade.CanWrite)
            return EscreverValorNumerico(propriedade, componente, valor);

        return false;
    }

    private bool LerValorNumerico(object origem, out float valor)
    {
        valor = -1f;

        if (origem is int inteiro)
        {
            valor = inteiro;
            return true;
        }

        if (origem is float flutuante)
        {
            valor = flutuante;
            return true;
        }

        return false;
    }

    private bool EscreverValorNumerico(FieldInfo campo, Component componente, float valor)
    {
        if (campo.FieldType == typeof(int))
        {
            campo.SetValue(componente, Mathf.RoundToInt(valor));
            return true;
        }

        if (campo.FieldType == typeof(float))
        {
            campo.SetValue(componente, valor);
            return true;
        }

        return false;
    }

    private bool EscreverValorNumerico(PropertyInfo propriedade, Component componente, float valor)
    {
        if (propriedade.PropertyType == typeof(int))
        {
            propriedade.SetValue(componente, Mathf.RoundToInt(valor));
            return true;
        }

        if (propriedade.PropertyType == typeof(float))
        {
            propriedade.SetValue(componente, valor);
            return true;
        }

        return false;
    }
}
