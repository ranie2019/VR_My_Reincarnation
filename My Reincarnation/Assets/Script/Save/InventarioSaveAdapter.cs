using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

#if UNITY_EDITOR
using UnityEditor;
#endif

[DisallowMultipleComponent]
public class InventarioSaveAdapter : MonoBehaviour, IInventarioSalvavel
{
    [Header("Referencias")]
    [SerializeField] private InventarioVR inventario;
    [SerializeField] private SlotInventario[] slots;
    [SerializeField] private Transform parentItensRestaurados;

    [Header("Carregamento")]
    [SerializeField] private bool limparInventarioAntesCarregar = true;
    [SerializeField] private bool destruirOriginaisSalvosNoInventario = true;

    [Header("Diagnostico Load Inventario")]
    [SerializeField] private string ultimoItemIdCarregado;
    [SerializeField] private bool ultimoPrefabEncontrado;
    [SerializeField] private int ultimaQuantidadeCarregada;
    [SerializeField] private bool ultimaFalhaPrefabAusente;
    [SerializeField] private bool ultimaFalhaItemIdVazio;
    [SerializeField] private bool ultimoLoadDiretoPorPrefab;

    private List<GameObject> destruicoesPendentesCarga;
    private readonly HashSet<GameObject> objetosSubstituidos = new HashSet<GameObject>();
    internal bool SeraDescartadoNaConfirmacao(GameObject objeto) => objetosSubstituidos.Contains(objeto);
    private System.Action confirmarCarga, recuperarCarga;
    internal void ConfirmarCargaGlobal() { var acao = confirmarCarga; confirmarCarga = null; recuperarCarga = null; acao?.Invoke(); }
    internal void RecuperarCargaGlobal() { var acao = recuperarCarga; confirmarCarga = null; recuperarCarga = null; acao?.Invoke(); }

    private void Awake()
    {
        AtualizarReferencias();
    }

    private void OnValidate()
    {
        if (inventario == null)
            inventario = GetComponent<InventarioVR>();

        if (inventario != null)
            slots = NormalizarSlots(inventario.ObterSlotsParaSave());
        else
            slots = NormalizarSlots(slots);
    }

    public List<InventorySaveData> SalvarInventario()
    {
        AtualizarReferencias();

        List<InventorySaveData> resultado = new List<InventorySaveData>();

        if (slots == null)
            return resultado;

        for (int indiceSlot = 0; indiceSlot < slots.Length; indiceSlot++)
        {
            SlotInventario slot = slots[indiceSlot];
            if (slot == null)
                continue;

            List<XRGrabInteractable> itens = slot.ObterItensParaSave();
            if (itens == null)
                itens = new List<XRGrabInteractable>();

            int quantidade = itens.Count;
            if (quantidade <= 0)
                continue;

            XRGrabInteractable itemRepresentante = slot.ObterItemRepresentanteParaSave();
            if (itemRepresentante == null)
                continue;

            GarantirPersistenciaDosItensDaPilha(itens);

            ItemPersistente persistenteRepresentante = GarantirItemPersistenteParaSave(itemRepresentante);
            if (persistenteRepresentante != null && !persistenteRepresentante.SalvarNoInventario)
                continue;

            if (persistenteRepresentante != null)
                persistenteRepresentante.MarcarComoNoInventario();

            InventorySaveData data = persistenteRepresentante != null
                ? CriarSaveComItemPersistente(persistenteRepresentante, indiceSlot, quantidade)
                : CriarSaveFallback(itemRepresentante, indiceSlot, quantidade);

            if (DataInventarioSemIdentificacao(data))
            {
                { }
                continue;
            }

            NormalizarNomeItemSalvo(data, itemRepresentante);
            MarcarOrigemRuntimeNoSave(data, itens);
            AplicarInstanciaIdsDaPilha(data, itens);

            for (int i = 0; i < itens.Count; i++)
            {
                XRGrabInteractable item = itens[i];
                if (item == null)
                    continue;

                ItemPersistente persistente = item.GetComponent<ItemPersistente>();
                if (persistente != null)
                    persistente.MarcarComoNoInventario();
            }

            resultado.Add(data);
        }

        return resultado;
    }

    public void CarregarInventario(List<InventorySaveData> itens)
    {
        if (!TentarCarregarInventario(itens, out string erro))
        {
            if (SaveManager.Instancia != null) SaveManager.Instancia.NotificarFalhaRestauracao(erro);
            Debug.LogError("[InventarioSaveAdapter] " + erro, this);
        }
    }

    public bool ValidarRestauracao(List<InventorySaveData> itens, out string erro)
    {
        erro = null;
        try
        {
            AtualizarReferencias();
            if (itens == null || slots == null || slots.Length == 0)
                throw new System.InvalidOperationException("Dados ou slots do inventario indisponiveis.");
            var ids = new HashSet<string>();
            var destinos = new HashSet<int>();
            var originais = ObterItensPersistentesSoltosCena();
            var usados = new HashSet<ItemPersistente>();
            foreach (InventorySaveData data in itens)
            {
                if (DataInventarioSemIdentificacao(data))
                    throw new System.InvalidOperationException("Item sem identificacao.");
                if (data.slot < 0 || data.slot >= slots.Length || slots[data.slot] == null || !destinos.Add(data.slot))
                    throw new System.InvalidOperationException("Slot invalido ou repetido: " + data.slot);
                data.ValidarEstadosIndividuais();
                GameObject prefab = ObterPrefabParaRestaurar(data);
                if (prefab == null || prefab.GetComponent<XRGrabInteractable>() == null)
                    throw new System.InvalidOperationException("Prefab ausente ou sem XRGrabInteractable: " + data.itemId);
                if (!slots[data.slot].ValidarEntradaSave(prefab.GetComponent<XRGrabInteractable>(), data.quantidade, limparInventarioAntesCarregar))
                    throw new System.InvalidOperationException("Quantidade ou tipo incompativel no slot " + data.slot);
                if (float.IsNaN(data.durabilidade) || float.IsInfinity(data.durabilidade))
                    throw new System.InvalidOperationException("Durabilidade nao finita: " + data.itemId);
                var idsEntrada = new HashSet<string>();
                if (!string.IsNullOrWhiteSpace(data.instanciaId)) idsEntrada.Add(data.instanciaId.Trim());
                if (data.instanciaIds != null)
                {
                    var lista = new HashSet<string>();
                    foreach (string id in data.instanciaIds)
                    {
                        if (string.IsNullOrWhiteSpace(id) || !lista.Add(id.Trim()))
                            throw new System.InvalidOperationException("Lista de IDs invalida: " + data.itemId);
                        idsEntrada.Add(id.Trim());
                    }
                }
                if (idsEntrada.Count > data.quantidade)
                    throw new System.InvalidOperationException("Mais IDs que unidades: " + data.itemId);
                foreach (string id in idsEntrada)
                    if (!ItemPersistente.InstanciaIdEhGuidValido(id) || !ids.Add(id))
                        throw new System.InvalidOperationException("ID invalido ou duplicado: " + id);

                // Simula as decisoes de migracao existentes, sem consumir nem destruir candidatos.
                foreach (string id in ObterInstanciaIdsParaRestaurar(data))
                {
                    var unidade = data.CriarDataParaInstancia(id);
                    GameObject prefabUnidade = ObterPrefabParaRestaurar(unidade);
                    if (prefabUnidade == null || prefabUnidade.GetComponent<XRGrabInteractable>() == null ||
                        !slots[data.slot].ValidarEntradaSave(prefabUnidade.GetComponent<XRGrabInteractable>(), data.quantidade, limparInventarioAntesCarregar))
                        throw new System.InvalidOperationException("Prefab individual ausente ou incompativel: " + unidade.itemId);
                    if (data.versaoEstadosIndividuais == 1)
                        ItemPersistente.ValidarEstadoIndividualNoPrefab(prefabUnidade, unidade);
                    if (DeveRestaurarDiretoPorPrefab(unidade, prefabUnidade)) continue;
                    ItemPersistente original = EncontrarOriginalParaRestaurarNoInventario(originais, unidade.itemId, id, usados, out int candidatos, unidade.origemCenaId);
                    if (original != null)
                    {
                        if (original.GetComponent<XRGrabInteractable>() == null ||
                            !slots[data.slot].ValidarEntradaSave(original.GetComponent<XRGrabInteractable>(), data.quantidade, limparInventarioAntesCarregar))
                            throw new System.InvalidOperationException("Original incompativel: " + id);
                        usados.Add(original);
                    }
                    else if (!PodeCriarInstanciaSalvaPorPrefab(prefabUnidade, data.quantidade, unidade, candidatos) &&
                             (candidatos > 1 || ExisteOriginalMesmoTipoNaoUsado(originais, unidade.itemId, usados)))
                        throw new System.InvalidOperationException(
                            $"Migracao ambigua; restauracao abortada: {id} " +
                            $"(item: {unidade.nomeItem}, slot: {data.slot}, origem: {unidade.origemCenaId})");
                }
            }
            return true;
        }
        catch (System.Exception ex) { erro = ex.Message; return false; }
    }

    public bool TentarCarregarInventario(List<InventorySaveData> itens, out string erro, bool adiarConfirmacao = false)
    {
        if (!ValidarRestauracao(itens, out erro)) return false;
        if (destruicoesPendentesCarga != null || confirmarCarga != null) { erro = "Restauracao ja em andamento."; return false; }
        objetosSubstituidos.Clear();
        var recuperacoesSlots = new List<System.Action>();
        foreach (var slot in slots) if (slot != null) recuperacoesSlots.Add(slot.CapturarRecuperacaoCarga());
        var existentes = new HashSet<ItemPersistente>(FindObjectsByType<ItemPersistente>(FindObjectsInactive.Include, FindObjectsSortMode.None));
        var recuperacoesItens = new List<RecuperacaoItemCarga>();
        foreach (var item in existentes) recuperacoesItens.Add(new RecuperacaoItemCarga(item));
        System.Action recuperar = () => {
            StopAllCoroutines();
            var falhas = new List<System.Exception>();
            foreach (var acao in recuperacoesSlots)
                try { acao(); } catch (System.Exception ex) { falhas.Add(ex); }
            foreach (var estado in recuperacoesItens)
                try { estado.Restaurar(); } catch (System.Exception ex) { falhas.Add(ex); }
            foreach (var item in FindObjectsByType<ItemPersistente>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (!existentes.Contains(item)) { item.gameObject.SetActive(false); Destroy(item.gameObject); }
            if (falhas.Count > 0) throw new System.AggregateException("Recuperacao incompleta.", falhas);
        };
        var anteriores = new Dictionary<SlotInventario, List<XRGrabInteractable>>();
        var quantidadesEsperadas = new Dictionary<SlotInventario, int>();
        foreach (InventorySaveData data in itens)
            quantidadesEsperadas[slots[data.slot]] = data.quantidade +
                (limparInventarioAntesCarregar ? 0 : slots[data.slot].ObterQuantidadeRealParaSave());
        // Captura os candidatos antes de retirar os antigos dos slots.
        List<ItemPersistente> originaisCena = ObterItensPersistentesSoltosCena();
        destruicoesPendentesCarga = new List<GameObject>();
        try
        {
            if (limparInventarioAntesCarregar)
            {
                foreach (SlotInventario slot in slots)
                {
                    anteriores[slot] = slot.ObterItensParaSave();
                    slot.LimparItensSalvosDoSlot(false, true);
                    foreach (XRGrabInteractable item in anteriores[slot])
                        if (item != null) item.gameObject.SetActive(false);
                }
            }
            HashSet<ItemPersistente> originaisUsados = new HashSet<ItemPersistente>();

            HashSet<string> instanciaIdsCarregados = new HashSet<string>();
            HashSet<SlotInventario> slotsRestaurados = new HashSet<SlotInventario>();

            for (int i = 0; i < itens.Count; i++)
            {
                InventorySaveData data = itens[i];
                if (DataInventarioSemIdentificacao(data))
                {
                    RegistrarFalhaItemIdVazio();
                    continue;
                }

                if (data.slot < 0 || slots == null || data.slot >= slots.Length || slots[data.slot] == null)
                {
                    { }
                    continue;
                }

                SlotInventario slotDestino = slots[data.slot];
                int quantidade = Mathf.Max(1, data.quantidade);
                GameObject prefabParaRestaurar = ObterPrefabParaRestaurar(data);
                bool restaurarDiretoPorPrefab = DeveRestaurarDiretoPorPrefab(data, prefabParaRestaurar);
                AtualizarDiagnosticoLoad(data, prefabParaRestaurar, quantidade, restaurarDiretoPorPrefab);

                List<string> instanciaIds = ObterInstanciaIdsParaRestaurar(data);
                int quantidadeComIdSalvo = instanciaIds.Count;

                for (int quantidadeIndex = 0; quantidadeIndex < quantidade; quantidadeIndex++)
                {
                    string instanciaId = ObterOuCriarInstanciaIdParaRestaurar(
                        instanciaIds,
                        quantidadeIndex,
                        data,
                        instanciaIdsCarregados);

                    if (!instanciaIdsCarregados.Add(instanciaId))
                    {
                        { }
                        continue;
                    }

                    InventorySaveData dataInstancia = CriarDataParaInstancia(data, instanciaId);
                    prefabParaRestaurar = ObterPrefabParaRestaurar(dataInstancia);
                    restaurarDiretoPorPrefab = DeveRestaurarDiretoPorPrefab(dataInstancia, prefabParaRestaurar);
                    bool esconderNaPilha = quantidadeIndex < quantidade - 1;
                    bool instanciaTinhaIdSalvo = quantidadeIndex < quantidadeComIdSalvo;
                    int candidatosRuntime = 0;

                    if (restaurarDiretoPorPrefab)
                    {
                        if (CriarERestaurarItemNoInventario(dataInstancia, slotDestino, esconderNaPilha))
                        {
                            slotsRestaurados.Add(slotDestino);
                            RemoverOriginalSoltoCorrespondenteAoItemRestauradoDireto(
                                originaisCena,
                                dataInstancia,
                                originaisUsados);
                        }

                        continue;
                    }

                    ItemPersistente originalCena = instanciaTinhaIdSalvo
                        ? EncontrarOriginalParaRestaurarNoInventario(
                            originaisCena,
                            dataInstancia.itemId,
                            dataInstancia.instanciaId,
                            originaisUsados,
                            out candidatosRuntime,
                            dataInstancia.origemCenaId)
                        : null;

                    bool podeCriarInstanciaSalvaPorPrefab = PodeCriarInstanciaSalvaPorPrefab(
                        prefabParaRestaurar,
                        quantidade,
                        dataInstancia,
                        candidatosRuntime);

                    if (originalCena != null)
                    {
                        originaisUsados.Add(originalCena);
                        if (RestaurarItemExistente(dataInstancia, originalCena, slotDestino, esconderNaPilha))
                            slotsRestaurados.Add(slotDestino);

                        continue;
                    }

                    if (instanciaTinhaIdSalvo && candidatosRuntime > 1 && !podeCriarInstanciaSalvaPorPrefab)
                    {
                        { }
                        continue;
                    }

                    if (instanciaTinhaIdSalvo &&
                        !podeCriarInstanciaSalvaPorPrefab &&
                        ExisteOriginalMesmoTipoNaoUsado(originaisCena, dataInstancia.itemId, originaisUsados))
                    {
                        { }
                        continue;
                    }

                    if (CriarERestaurarItemNoInventario(dataInstancia, slotDestino, esconderNaPilha))
                        slotsRestaurados.Add(slotDestino);
                }
            }

            FinalizarRestauracaoDosSlots();
            FinalizarVisualAposLoadDosSlots(slotsRestaurados);

            foreach (var esperado in quantidadesEsperadas)
                if (esperado.Key.ObterQuantidadeRealParaSave() != esperado.Value)
                    throw new System.InvalidOperationException("Restauracao parcial do inventario; quantidade divergente.");
            foreach (InventorySaveData data in itens)
            {
                var idsRestaurados = new HashSet<string>();
                foreach (XRGrabInteractable item in slots[data.slot].ObterItensParaSave())
                {
                    ItemPersistente persistente = item.GetComponent<ItemPersistente>();
                    if (persistente != null) idsRestaurados.Add(persistente.ObterInstanciaIdSemGerar());
                }
                foreach (string id in ObterInstanciaIdsParaRestaurar(data))
                    if (!idsRestaurados.Contains(id))
                        throw new System.InvalidOperationException("ID nao restaurado: " + id);
                if (data.versaoEstadosIndividuais == 1)
                {
                    var restaurados = slots[data.slot].ObterItensParaSave();
                    int inicio = restaurados.Count - data.quantidade;
                    for (int i = 0; i < data.quantidade; i++)
                    {
                        var persistente = restaurados[inicio + i].GetComponent<ItemPersistente>();
                        var esperado = data.CriarDataParaInstancia(data.instanciaIds[i]);
                        var atual = persistente.CriarSaveData(data.slot, 1, false);
                        bool mesmoTipo = atual.itemId == esperado.itemId ||
                            persistente.CorrespondeAIdDeTipoAnterior(esperado.itemId);
                        bool divergeInstancia = atual.instanciaId != esperado.instanciaId;
                        bool divergeTipo = !mesmoTipo;
                        bool divergeDurabilidade = !ItemPersistente.EhMigracaoDurabilidadeManopla(persistente.gameObject, esperado) && atual.durabilidade != esperado.durabilidade;
                        bool divergeExtras = atual.dadosExtrasJson != esperado.dadosExtrasJson;
                        bool divergeDurabilidadeMaxima = esperado.possuiDurabilidadeMaxima &&
                            (!atual.possuiDurabilidadeMaxima || atual.durabilidadeMaxima != esperado.durabilidadeMaxima);
                        if (divergeInstancia || divergeTipo || divergeDurabilidade || divergeExtras || divergeDurabilidadeMaxima)
                            throw new System.InvalidOperationException("Estado ou ordem individual nao restaurado: " + esperado.instanciaId +
                                " [DIAGNOSTICO slot=" + data.slot + " item=" + esperado.itemId + " objeto=" + persistente.name +
                                " | instancia=" + divergeInstancia + " (salvo=" + esperado.instanciaId + ", atual=" + atual.instanciaId + ")" +
                                " | tipo=" + divergeTipo + " (salvo=" + esperado.itemId + ", atual=" + atual.itemId + ")" +
                                " | durabilidade=" + divergeDurabilidade + " (salvo=" + esperado.durabilidade + ", atual=" + atual.durabilidade + ")" +
                                " | durabilidadeMax=" + divergeDurabilidadeMaxima + " (salvo=" + esperado.durabilidadeMaxima + ", atual=" + atual.durabilidadeMaxima + ")" +
                                " | extras=" + divergeExtras + " (salvo=" + ResumirDiagnostico(esperado.dadosExtrasJson) + ", atual=" + ResumirDiagnostico(atual.dadosExtrasJson) + ")]");
                    }
                }
            }
            var pendentes = new List<GameObject>(destruicoesPendentesCarga);
            objetosSubstituidos.UnionWith(pendentes);
            foreach (var par in anteriores) foreach (var item in par.Value)
                if (item != null) objetosSubstituidos.Add(item.gameObject);
            confirmarCarga = () => {
                if (slotsRestaurados.Count > 0 && isActiveAndEnabled)
                    StartCoroutine(FinalizarVisualAposLoadNosProximosFrames(new List<SlotInventario>(slotsRestaurados)));
                foreach (var original in pendentes)
                    if (original != null) { original.SetActive(false); Destroy(original); }
                foreach (var par in anteriores)
                    foreach (var item in par.Value) if (item != null) { item.gameObject.SetActive(false); Destroy(item.gameObject); }
            };
            recuperarCarga = recuperar;
            if (!adiarConfirmacao) ConfirmarCargaGlobal();
            return true;
        }
        catch (System.Exception ex)
        {
            erro = "Aplicacao do inventario falhou: " + ex.Message;
            try { recuperar(); }
            catch (System.Exception rollback) { erro += " Recuperacao em memoria incompleta: " + rollback.Message; }
            if (SaveManager.Instancia != null) SaveManager.Instancia.NotificarFalhaRestauracao(erro);
            return false;
        }
        finally { destruicoesPendentesCarga = null; }
    }

    private static string ResumirDiagnostico(string texto)
    {
        if (string.IsNullOrEmpty(texto)) return "(vazio)";
        return texto.Length <= 300 ? texto : texto.Substring(0, 300) + "...(" + texto.Length + " chars)";
    }

    private void FinalizarRestauracaoDosSlots()
    {
        if (slots == null)
            return;

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null)
                slots[i].FinalizarRestauracaoDoSave();
        }
    }

    private void FinalizarVisualAposLoadDosSlots(IEnumerable<SlotInventario> slotsRestaurados)
    {
        if (slotsRestaurados == null)
            return;

        foreach (SlotInventario slot in slotsRestaurados)
        {
            if (slot != null)
                slot.ForcarRecalculoVisualAposLoad();
        }
    }

    private IEnumerator FinalizarVisualAposLoadNosProximosFrames(List<SlotInventario> slotsRestaurados)
    {
        if (slotsRestaurados == null || slotsRestaurados.Count == 0)
            yield break;

        yield return null;
        FinalizarVisualAposLoadDosSlots(slotsRestaurados);

        yield return null;
        FinalizarVisualAposLoadDosSlots(slotsRestaurados);
    }

    private bool RestaurarItemExistente(InventorySaveData data, ItemPersistente persistente, SlotInventario slot, bool esconderNaPilha)
    {
        if (data == null || persistente == null || slot == null)
            return false;

        GameObject instancia = persistente.gameObject;
        instancia.name = SlotInventario.LimparNomeItem(instancia.name);
        instancia.SetActive(true);

        persistente.AplicarSaveData(data);

        XRGrabInteractable grab = instancia.GetComponent<XRGrabInteractable>();
        if (grab == null)
        {
            { }
            persistente.MarcarComoSoltoNaCena();
            return false;
        }

        persistente.MarcarComoNoInventario();

        if (!slot.RestaurarItemSalvoNoSlot(grab, esconderNaPilha))
        {
            { }
            persistente.MarcarComoSoltoNaCena();
            return false;
        }

        persistente.MarcarComoNoInventario();
        return true;
    }

    private bool CriarERestaurarItemNoInventario(InventorySaveData data, SlotInventario slot, bool esconderNaPilha)
    {
        if (data == null || slot == null)
            return false;

        GameObject prefab = ObterPrefabParaRestaurar(data);
        if (prefab == null)
            return false;

        Transform parent = parentItensRestaurados != null ? parentItensRestaurados : transform;
        GameObject instancia = Instantiate(prefab, parent);
        try
        {
            instancia.name = SlotInventario.LimparNomeItem(prefab.name);
            instancia.SetActive(true);

            ItemPersistente persistente = instancia.GetComponent<ItemPersistente>();
            if (persistente == null)
                persistente = instancia.AddComponent<ItemPersistente>();

            XRGrabInteractable grab = instancia.GetComponent<XRGrabInteractable>();
            if (grab == null)
            {
                Destroy(instancia);
                return false;
            }

            persistente.AplicarSaveData(data);
            persistente.MarcarComoNoInventario();

            if (!slot.RestaurarItemSalvoNoSlot(grab, esconderNaPilha))
            {
                Destroy(instancia);
                return false;
            }

            persistente.MarcarComoNoInventario();
            return true;
        }
        catch
        {
            instancia.SetActive(false);
            Destroy(instancia);
            throw;
        }
    }

    private void RemoverOriginalSoltoCorrespondenteAoItemRestauradoDireto(
        List<ItemPersistente> originaisCena,
        InventorySaveData data,
        HashSet<ItemPersistente> originaisUsados)
    {
        if (!destruirOriginaisSalvosNoInventario || originaisCena == null || data == null)
            return;

        ItemPersistente original = EncontrarOriginalParaLimpezaDireta(originaisCena, data, originaisUsados);

        if (original == null)
            return;

        // Saves anteriores a 0.5 nao carregavam a origem da cena. Transfere-a
        // somente do original ja identificado para a copia com o mesmo GUID salvo.
        if (string.IsNullOrEmpty(data.origemCenaId) && !string.IsNullOrEmpty(original.OrigemCenaId))
            foreach (var slot in slots)
            {
                if (slot == null) continue;
                foreach (var grab in slot.ObterItensParaSave())
                {
                    var restaurado = grab.GetComponent<ItemPersistente>();
                    if (restaurado != null && restaurado != original &&
                        restaurado.ObterInstanciaIdSemGerar() == data.instanciaId)
                        restaurado.DefinirOrigemCena(original.OrigemCenaId);
                }
            }
        originaisUsados?.Add(original);
        originaisCena.Remove(original);

        if (original.gameObject != null)
        {
            if (destruicoesPendentesCarga != null)
                destruicoesPendentesCarga.Add(original.gameObject);
            else
            {
                original.gameObject.SetActive(false);
                Destroy(original.gameObject);
            }
        }
    }

    private ItemPersistente EncontrarOriginalParaLimpezaDireta(
        List<ItemPersistente> originaisCena, InventorySaveData data, HashSet<ItemPersistente> usados)
    {
        if (originaisCena == null || data == null) return null;
        ItemPersistente encontrado = null;
        foreach (var item in originaisCena)
        {
            if (item == null || (usados != null && usados.Contains(item)) || item.EstaNoInventario() ||
                item.GetComponentInParent<SlotInventario>(true) != null || !item.CorrespondeAoItemId(data.itemId)) continue;
            bool mesmaInstancia = !string.IsNullOrWhiteSpace(data.instanciaId) &&
                item.ObterInstanciaIdSemGerar() == data.instanciaId.Trim();
            bool mesmaOrigem = ItemPersistente.InstanciaIdEhGuidValido(data.origemCenaId) &&
                item.OrigemCenaId == data.origemCenaId;
            if (!mesmaInstancia && !mesmaOrigem) continue;
            if (encontrado != null)
                throw new System.InvalidOperationException("Originais duplicados para limpeza do inventario: " + data.instanciaId);
            encontrado = item;
        }
        if (encontrado != null) return encontrado;
        // Saves individuais atuais identificam clones sem origem. Um item do mesmo tipo
        // no mundo nao e necessariamente o original: nunca o destruir por mera semelhanca.
        if (data.versaoEstadosIndividuais == 1 || !string.IsNullOrEmpty(data.origemCenaId)) return null;
        // Compatibilidade anterior aos IDs individuais: somente candidato unico.
        foreach (var item in originaisCena)
        {
            if (item == null || (usados != null && usados.Contains(item)) || item.EstaNoInventario() ||
                item.GetComponentInParent<SlotInventario>(true) != null || !item.CorrespondeAoItemId(data.itemId)) continue;
            if (encontrado != null) return null;
            encontrado = item;
        }
        return encontrado;
    }

    private List<ItemPersistente> ObterItensPersistentesSoltosCena()
    {
        ItemPersistente[] itens = FindObjectsByType<ItemPersistente>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        List<ItemPersistente> resultado = new List<ItemPersistente>();
        for (int i = 0; i < itens.Length; i++)
        {
            ItemPersistente item = itens[i];
            if (item == null)
                continue;

            if (item.EstaNoInventario() || item.GetComponentInParent<SlotInventario>(true) != null)
                continue;

            resultado.Add(item);
        }

        return resultado;
    }

    private ItemPersistente EncontrarOriginalParaRestaurarNoInventario(
        List<ItemPersistente> originaisCena,
        string itemId,
        string instanciaId,
        HashSet<ItemPersistente> usados,
        out int candidatosRuntime,
        string origemCenaId = null)
    {
        candidatosRuntime = 0;

        if (originaisCena == null || string.IsNullOrWhiteSpace(instanciaId))
            return null;

        string instanciaIdNormalizado = instanciaId.Trim();

        for (int i = 0; i < originaisCena.Count; i++)
        {
            ItemPersistente item = originaisCena[i];
            if (item == null || usados.Contains(item))
                continue;

            if (string.Equals(item.ObterInstanciaIdSemGerar(), instanciaIdNormalizado, System.StringComparison.Ordinal))
                return item;
        }

        if (string.IsNullOrWhiteSpace(itemId))
            return null;

        string itemIdNormalizado = itemId.Trim();

        // Origem registrada no save: so vale se identificar exatamente um objeto solto
        // compativel. Mais de um (ou nenhum) cai no comportamento anterior, sem escolher por semelhanca.
        if (ItemPersistente.InstanciaIdEhGuidValido(origemCenaId))
        {
            ItemPersistente porOrigem = null;
            int correspondencias = 0;
            for (int i = 0; i < originaisCena.Count; i++)
            {
                ItemPersistente item = originaisCena[i];
                if (item == null || usados.Contains(item))
                    continue;

                if (item.OrigemCenaId != origemCenaId.Trim() || !item.CorrespondeAoItemId(itemIdNormalizado))
                    continue;

                correspondencias++;
                porOrigem = item;
            }

            if (correspondencias == 1)
                return porOrigem;
        }

        ItemPersistente encontrado = null;

        for (int i = 0; i < originaisCena.Count; i++)
        {
            ItemPersistente item = originaisCena[i];
            if (item == null || usados.Contains(item))
                continue;

            if (!item.InstanciaIdFoiGeradoEmRuntime())
                continue;

            if (!item.CorrespondeAoItemId(itemIdNormalizado))
                continue;

            candidatosRuntime++;
            encontrado = item;
        }

        return candidatosRuntime == 1 ? encontrado : null;
    }

    private bool ExisteOriginalMesmoTipoNaoUsado(
        List<ItemPersistente> originaisCena,
        string itemId,
        HashSet<ItemPersistente> usados)
    {
        if (originaisCena == null || string.IsNullOrWhiteSpace(itemId))
            return false;

        string itemIdNormalizado = itemId.Trim();
        for (int i = 0; i < originaisCena.Count; i++)
        {
            ItemPersistente item = originaisCena[i];
            if (item == null || usados.Contains(item))
                continue;

            if (item.CorrespondeAoItemId(itemIdNormalizado))
                return true;
        }

        return false;
    }

    private void LimparSlots()
    {
        if (slots == null)
            return;

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != null)
                slots[i].LimparItensSalvosDoSlot(true);
        }
    }

    private void DestruirOriginaisSalvos(List<InventorySaveData> itens)
    {
        HashSet<string> instanciaIdsSalvos = ExtrairInstanciaIdsSalvos(itens);
        if (instanciaIdsSalvos.Count == 0)
            return;

        ItemPersistente[] itensCena = FindObjectsByType<ItemPersistente>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);
        HashSet<string> instanciaIdsEncontrados = new HashSet<string>();
        HashSet<ItemPersistente> removidos = new HashSet<ItemPersistente>();

        for (int i = 0; i < itensCena.Length; i++)
        {
            ItemPersistente item = itensCena[i];
            if (item == null || !item.DestruirOriginalAoCarregarSeEstiverNoInventario)
                continue;

            if (item.EstaNoInventario() || item.GetComponentInParent<SlotInventario>(true) != null)
                continue;

            string instanciaId = item.ObterInstanciaId();
            if (string.IsNullOrWhiteSpace(instanciaId) || !instanciaIdsSalvos.Contains(instanciaId.Trim()))
                continue;

            instanciaIdsEncontrados.Add(instanciaId.Trim());
            removidos.Add(item);
            Destroy(item.gameObject);
        }

        RemoverOriginaisComIdRuntimePorItemId(itens, itensCena, instanciaIdsEncontrados, removidos);
    }

    private void RemoverOriginaisComIdRuntimePorItemId(
        List<InventorySaveData> itens,
        ItemPersistente[] itensCena,
        HashSet<string> instanciaIdsEncontrados,
        HashSet<ItemPersistente> removidos)
    {
        if (itens == null || itensCena == null)
            return;

        for (int i = 0; i < itens.Count; i++)
        {
            InventorySaveData data = itens[i];
            if (data == null || string.IsNullOrWhiteSpace(data.itemId))
                continue;

            List<string> instanciaIds = ObterInstanciaIdsParaRestaurar(data);
            for (int j = 0; j < instanciaIds.Count; j++)
            {
                string instanciaId = instanciaIds[j];
                if (instanciaIdsEncontrados.Contains(instanciaId))
                    continue;

                ItemPersistente candidato = EncontrarUnicoOriginalRuntimePorItemId(
                    itensCena,
                    data.itemId,
                    removidos,
                    out int totalCandidatos);

                if (candidato == null)
                {
                    if (totalCandidatos > 1)
                    {
                        { }
                    }

                    continue;
                }

                removidos.Add(candidato);
                instanciaIdsEncontrados.Add(instanciaId);
                { }
                Destroy(candidato.gameObject);
            }
        }
    }

    private ItemPersistente EncontrarUnicoOriginalRuntimePorItemId(
        ItemPersistente[] itensCena,
        string itemId,
        HashSet<ItemPersistente> ignorar,
        out int totalCandidatos)
    {
        totalCandidatos = 0;
        if (itensCena == null || string.IsNullOrWhiteSpace(itemId))
            return null;

        string itemIdNormalizado = itemId.Trim();
        ItemPersistente encontrado = null;

        for (int i = 0; i < itensCena.Length; i++)
        {
            ItemPersistente item = itensCena[i];
            if (item == null || ignorar.Contains(item))
                continue;

            if (item.EstaNoInventario() || item.GetComponentInParent<SlotInventario>(true) != null)
                continue;

            if (!item.InstanciaIdFoiGeradoEmRuntime())
                continue;

            if (!item.CorrespondeAoItemId(itemIdNormalizado))
                continue;

            totalCandidatos++;
            encontrado = item;
        }

        return totalCandidatos == 1 ? encontrado : null;
    }

    private HashSet<string> ExtrairInstanciaIdsSalvos(List<InventorySaveData> itens)
    {
        HashSet<string> instanciaIds = new HashSet<string>();
        if (itens == null)
            return instanciaIds;

        for (int i = 0; i < itens.Count; i++)
        {
            InventorySaveData item = itens[i];
            if (item == null)
                continue;

            if (ItemPersistente.InstanciaIdEhGuidValido(item.instanciaId))
                instanciaIds.Add(item.instanciaId.Trim());

            if (item.instanciaIds == null)
                continue;

            for (int j = 0; j < item.instanciaIds.Count; j++)
            {
                string instanciaId = item.instanciaIds[j];
                if (ItemPersistente.InstanciaIdEhGuidValido(instanciaId))
                    instanciaIds.Add(instanciaId.Trim());
            }
        }

        return instanciaIds;
    }

    private List<string> ObterInstanciaIdsParaRestaurar(InventorySaveData data)
    {
        List<string> ids = new List<string>();
        if (data == null)
            return ids;

        AdicionarInstanciaIdUnico(ids, data.instanciaId);

        if (data.instanciaIds == null)
            return ids;

        for (int i = 0; i < data.instanciaIds.Count; i++)
            AdicionarInstanciaIdUnico(ids, data.instanciaIds[i]);

        return ids;
    }

    private string ObterOuCriarInstanciaIdParaRestaurar(
        List<string> ids,
        int indice,
        InventorySaveData data,
        HashSet<string> idsJaUsados)
    {
        if (ids == null)
            ids = new List<string>();

        if (indice < ids.Count && !string.IsNullOrWhiteSpace(ids[indice]))
        {
            string idSalvo = ids[indice].Trim();
            if (idsJaUsados == null || !idsJaUsados.Contains(idSalvo))
                return idSalvo;
        }

        string novoId;
        do
        {
            novoId = CriarInstanciaIdGeradoParaStack(data);
        }
        while ((idsJaUsados != null && idsJaUsados.Contains(novoId)) || ids.Contains(novoId));

        ids.Add(novoId);
        return novoId;
    }

    private string CriarInstanciaIdGeradoParaStack(InventorySaveData data)
    {
        return System.Guid.NewGuid().ToString("N");
    }

    private GameObject ObterPrefabParaRestaurar(InventorySaveData data)
    {
        if (data == null ||
            (string.IsNullOrWhiteSpace(data.itemId) && string.IsNullOrWhiteSpace(data.nomeItem)))
        {
            return null;
        }

        ItemDatabaseLocal database = ItemDatabaseLocal.Instancia != null
            ? ItemDatabaseLocal.Instancia
            : FindFirstObjectByType<ItemDatabaseLocal>();

        if (database == null)
            return ObterPrefabFallbackSemDatabase(data);

        GameObject prefab = ObterPrefabPorPossiveisIds(database, data.itemId, data.nomeItem);
        return prefab != null ? prefab : ObterPrefabFallbackSemDatabase(data);
    }

    private bool DeveRestaurarDiretoPorPrefab(InventorySaveData data, GameObject prefab)
    {
        if (data == null)
            return false;

        if (prefab == null)
        {
            if (ItemIdPareceFlecha(data.itemId) || ItemIdPareceFlecha(data.nomeItem))
                ultimaFalhaPrefabAusente = true;

            return false;
        }

        return prefab.GetComponent<Flecha>() != null ||
               prefab.GetComponentInChildren<Flecha>(true) != null;
    }

    private static bool ItemIdPareceFlecha(string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId))
            return false;

        return itemId.IndexOf("Flexa", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               itemId.IndexOf("Flecha", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               itemId.IndexOf("Arrow", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private void AtualizarDiagnosticoLoad(InventorySaveData data, GameObject prefab, int quantidade, bool loadDiretoPorPrefab)
    {
        ultimoItemIdCarregado = data != null ? data.itemId : string.Empty;
        ultimoPrefabEncontrado = prefab != null;
        ultimaQuantidadeCarregada = Mathf.Max(0, quantidade);
        ultimaFalhaPrefabAusente = prefab == null &&
                                   data != null &&
                                   (ItemIdPareceFlecha(data.itemId) || ItemIdPareceFlecha(data.nomeItem));
        ultimaFalhaItemIdVazio = DataInventarioSemIdentificacao(data);
        ultimoLoadDiretoPorPrefab = loadDiretoPorPrefab;
    }

    private void RegistrarFalhaItemIdVazio()
    {
        ultimoItemIdCarregado = string.Empty;
        ultimoPrefabEncontrado = false;
        ultimaQuantidadeCarregada = 0;
        ultimaFalhaPrefabAusente = false;
        ultimaFalhaItemIdVazio = true;
        ultimoLoadDiretoPorPrefab = false;
    }

    private bool DataInventarioSemIdentificacao(InventorySaveData data)
    {
        return data == null ||
               (string.IsNullOrWhiteSpace(data.itemId) && string.IsNullOrWhiteSpace(data.nomeItem));
    }

    private void AdicionarInstanciaIdUnico(List<string> ids, string instanciaId)
    {
        if (ids == null || !ItemPersistente.InstanciaIdEhGuidValido(instanciaId))
            return;

        string id = instanciaId.Trim();
        if (!ids.Contains(id))
            ids.Add(id);
    }

    private InventorySaveData CriarDataParaInstancia(InventorySaveData origem, string instanciaId)
    {
        return origem.CriarDataParaInstancia(instanciaId);
    }

    private void AplicarInstanciaIdsDaPilha(InventorySaveData data, List<XRGrabInteractable> itens)
    {
        if (data == null)
            return;

        data.instanciaIds = new List<string>();
        data.versaoEstadosIndividuais = 1;
        data.estadosIndividuais = new List<InventoryItemState>();

        if (itens != null)
        {
            for (int i = 0; i < itens.Count; i++)
            {
                XRGrabInteractable item = itens[i];
                if (item == null)
                    continue;

                ItemPersistente persistente = GarantirItemPersistenteParaSave(item);
                if (persistente == null)
                    continue;

                InventorySaveData unidade = persistente.CriarSaveData(data.slot, 1, data.equipado);
                data.instanciaIds.Add(unidade.instanciaId);
                data.estadosIndividuais.Add(new InventoryItemState
                {
                    instanciaId = unidade.instanciaId, origemCenaId = unidade.origemCenaId, itemId = unidade.itemId, nomeItem = unidade.nomeItem,
                    durabilidade = unidade.durabilidade,
                    possuiDurabilidadeMaxima = unidade.possuiDurabilidadeMaxima,
                    durabilidadeMaxima = unidade.durabilidadeMaxima,
                    instanciaCriadaEmRuntime = unidade.instanciaCriadaEmRuntime,
                    equipado = unidade.equipado, dadosExtrasJson = unidade.dadosExtrasJson
                });
            }
        }

        if (data.instanciaIds.Count == 0)
            AdicionarInstanciaIdUnico(data.instanciaIds, data.instanciaId);

        if (data.instanciaIds.Count > 0)
            data.instanciaId = data.instanciaIds[0];
        data.ValidarEstadosIndividuais();
    }

    private void MarcarOrigemRuntimeNoSave(InventorySaveData data, List<XRGrabInteractable> itens)
    {
        if (data == null)
            return;

        data.instanciaCriadaEmRuntime = false;

        if (itens == null || itens.Count != 1 || itens[0] == null)
            return;

        ItemPersistente persistente = GarantirItemPersistenteParaSave(itens[0]);
        data.instanciaCriadaEmRuntime = persistente != null && persistente.InstanciaIdFoiGeradoEmRuntime();
    }

    private InventorySaveData CriarSaveComItemPersistente(ItemPersistente item, int indiceSlot, int quantidade)
    {
        return item.CriarSaveData(indiceSlot, Mathf.Max(1, quantidade), false);
    }

    private void GarantirPersistenciaDosItensDaPilha(List<XRGrabInteractable> itens)
    {
        if (itens == null)
            return;

        for (int i = 0; i < itens.Count; i++)
            GarantirItemPersistenteParaSave(itens[i]);
    }

    private ItemPersistente GarantirItemPersistenteParaSave(XRGrabInteractable item)
    {
        if (item == null)
            return null;

        ItemPersistente persistente = item.GetComponent<ItemPersistente>();
        if (persistente == null)
            persistente = item.gameObject.AddComponent<ItemPersistente>();

        persistente.MarcarComoNoInventario();
        return persistente;
    }

    private void NormalizarNomeItemSalvo(InventorySaveData data, XRGrabInteractable representante)
    {
        if (data == null)
            return;

        ItemInventarioDados dados = representante != null
            ? representante.GetComponent<ItemInventarioDados>()
            : null;

        if (dados != null && dados.PrefabParaStack != null)
        {
            string nomePrefabStack = LimparNomeParaBuscaPrefab(dados.PrefabParaStack.name);
            if (!string.IsNullOrWhiteSpace(nomePrefabStack))
            {
                data.nomeItem = nomePrefabStack;
                return;
            }
        }

        string nomeAtual = !string.IsNullOrWhiteSpace(data.nomeItem)
            ? data.nomeItem
            : representante != null ? representante.gameObject.name : string.Empty;

        data.nomeItem = LimparNomeParaBuscaPrefab(nomeAtual);
    }

    private GameObject ObterPrefabPorPossiveisIds(ItemDatabaseLocal database, string itemId, string nomeItem)
    {
        GameObject prefab = ObterPrefabPorId(database, itemId);
        if (prefab != null)
            return prefab;

        prefab = ObterPrefabPorId(database, nomeItem);
        if (prefab != null)
            return prefab;

        prefab = ObterPrefabPorId(database, LimparNomeParaBuscaPrefab(itemId));
        if (prefab != null)
            return prefab;

        return ObterPrefabPorId(database, LimparNomeParaBuscaPrefab(nomeItem));
    }

    private GameObject ObterPrefabFallbackSemDatabase(InventorySaveData data)
    {
        GameObject prefab = ObterPrefabPorReferenciasDaCena(data);
        if (prefab != null)
            return prefab;

#if UNITY_EDITOR
        prefab = ObterPrefabPorGuidNoEditor(data != null ? data.itemId : null);
        if (prefab != null)
            return prefab;

        return ObterPrefabPorGuidNoEditor(data != null ? data.nomeItem : null);
#else
        return null;
#endif
    }

    private GameObject ObterPrefabPorReferenciasDaCena(InventorySaveData data)
    {
        if (DataInventarioSemIdentificacao(data))
            return null;

        ItemInventarioDados[] dadosItens = FindObjectsByType<ItemInventarioDados>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < dadosItens.Length; i++)
        {
            ItemInventarioDados dados = dadosItens[i];
            if (dados == null)
                continue;

            GameObject prefab = dados.PrefabParaStack;
            if (prefab == null)
                continue;

            if (ReferenciaCorrespondeAoItemSalvo(data, dados.gameObject, dados, prefab))
                return prefab;
        }

        ItemPersistente[] persistentes = FindObjectsByType<ItemPersistente>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None);

        for (int i = 0; i < persistentes.Length; i++)
        {
            ItemPersistente persistente = persistentes[i];
            if (persistente == null)
                continue;

            GameObject prefab = persistente.PrefabReferencia;
            if (prefab == null)
            {
                ItemInventarioDados dados = persistente.GetComponent<ItemInventarioDados>();
                prefab = dados != null ? dados.PrefabParaStack : null;
            }

            if (prefab == null)
                continue;

            if (ReferenciaCorrespondeAoItemSalvo(data, persistente.gameObject, persistente.GetComponent<ItemInventarioDados>(), prefab))
                return prefab;
        }

        return null;
    }

    private bool ReferenciaCorrespondeAoItemSalvo(
        InventorySaveData data,
        GameObject referencia,
        ItemInventarioDados dados,
        GameObject prefab)
    {
        if (data == null)
            return false;

        if (TextoCorrespondeAoItemSalvo(data, referencia != null ? referencia.name : null))
            return true;

        if (TextoCorrespondeAoItemSalvo(data, prefab != null ? prefab.name : null))
            return true;

        if (dados != null && TextoCorrespondeAoItemSalvo(data, dados.NomeItem))
            return true;

        ItemPersistente persistenteReferencia = referencia != null ? referencia.GetComponent<ItemPersistente>() : null;
        if (PersistenteCorrespondeAoItemSalvo(data, persistenteReferencia))
            return true;

        ItemPersistente persistentePrefab = prefab != null ? prefab.GetComponentInChildren<ItemPersistente>(true) : null;
        return PersistenteCorrespondeAoItemSalvo(data, persistentePrefab);
    }

    private bool PersistenteCorrespondeAoItemSalvo(InventorySaveData data, ItemPersistente persistente)
    {
        if (data == null || persistente == null)
            return false;

        return persistente.CorrespondeAoItemId(data.itemId) ||
               persistente.CorrespondeAoItemId(data.nomeItem) ||
               TextoCorrespondeAoItemSalvo(data, persistente.ObterNomeItem());
    }

    private bool TextoCorrespondeAoItemSalvo(InventorySaveData data, string texto)
    {
        if (data == null || string.IsNullOrWhiteSpace(texto))
            return false;

        string textoLimpo = LimparNomeParaBuscaPrefab(texto);
        string itemIdLimpo = LimparNomeParaBuscaPrefab(data.itemId);
        string nomeLimpo = LimparNomeParaBuscaPrefab(data.nomeItem);

        return (!string.IsNullOrWhiteSpace(data.itemId) && string.Equals(texto.Trim(), data.itemId.Trim(), System.StringComparison.Ordinal)) ||
               (!string.IsNullOrWhiteSpace(data.nomeItem) && string.Equals(texto.Trim(), data.nomeItem.Trim(), System.StringComparison.Ordinal)) ||
               (!string.IsNullOrWhiteSpace(itemIdLimpo) && string.Equals(textoLimpo, itemIdLimpo, System.StringComparison.Ordinal)) ||
               (!string.IsNullOrWhiteSpace(nomeLimpo) && string.Equals(textoLimpo, nomeLimpo, System.StringComparison.Ordinal));
    }

    private bool PodeCriarInstanciaSalvaPorPrefab(
        GameObject prefab,
        int quantidade,
        InventorySaveData dataInstancia,
        int candidatosRuntime)
    {
        if (prefab == null)
            return false;

        // Todo original de cena recebe origem em SaveManager.Start; save individual sem origem e um clone.
        return quantidade > 1 ||
               (dataInstancia != null && (dataInstancia.instanciaCriadaEmRuntime || dataInstancia.cloneSemOrigem));
    }

#if UNITY_EDITOR
    private GameObject ObterPrefabPorGuidNoEditor(string possivelGuid)
    {
        if (string.IsNullOrWhiteSpace(possivelGuid))
            return null;

        string caminho = AssetDatabase.GUIDToAssetPath(possivelGuid.Trim());
        return string.IsNullOrWhiteSpace(caminho)
            ? null
            : AssetDatabase.LoadAssetAtPath<GameObject>(caminho);
    }
#endif

    private GameObject ObterPrefabPorId(ItemDatabaseLocal database, string id)
    {
        if (database == null || string.IsNullOrWhiteSpace(id))
            return null;

        return database.ObterPrefab(id.Trim());
    }

    private string LimparNomeParaBuscaPrefab(string nome)
    {
        string limpo = SlotInventario.LimparNomeItem(nome);
        if (string.IsNullOrWhiteSpace(limpo))
            return string.Empty;

        int abre = limpo.LastIndexOf('(');
        bool terminaComParenteses = limpo.EndsWith(")");
        if (abre > 0 && terminaComParenteses)
        {
            string conteudo = limpo.Substring(abre + 1, limpo.Length - abre - 2).Trim();
            if (int.TryParse(conteudo, out _))
                limpo = limpo.Substring(0, abre).TrimEnd();
        }

        return limpo.Trim();
    }

    private InventorySaveData CriarSaveFallback(XRGrabInteractable item, int indiceSlot, int quantidade)
    {
        string nome = LimparNomeParaBuscaPrefab(item.gameObject.name);
        { }
        return new InventorySaveData
        {
            itemId = nome,
            nomeItem = nome,
            instanciaId = string.Empty,
            instanciaIds = new List<string>(),
            instanciaCriadaEmRuntime = true,
            quantidade = Mathf.Max(1, quantidade),
            slot = indiceSlot,
            estaNoInventario = true,
            durabilidade = -1f,
            equipado = false,
            dadosExtrasJson = string.Empty
        };
    }

    private void AtualizarReferencias()
    {
        if (inventario == null)
            inventario = GetComponent<InventarioVR>();

        if (inventario == null)
            inventario = FindFirstObjectByType<InventarioVR>();

        if (inventario != null)
            slots = NormalizarSlots(inventario.ObterSlotsParaSave());

        if ((slots == null || slots.Length == 0))
            slots = NormalizarSlots(FindObjectsByType<SlotInventario>(FindObjectsInactive.Include, FindObjectsSortMode.None));

        slots = NormalizarSlots(slots);
    }

    private SlotInventario[] NormalizarSlots(SlotInventario[] origem)
    {
        if (origem == null || origem.Length == 0)
            return new SlotInventario[0];

        List<SlotInventario> resultado = new List<SlotInventario>();
        HashSet<SlotInventario> vistos = new HashSet<SlotInventario>();

        for (int i = 0; i < origem.Length; i++)
        {
            SlotInventario slot = origem[i];
            if (slot == null || !vistos.Add(slot))
                continue;

            resultado.Add(slot);
        }

        return resultado.ToArray();
    }

}
