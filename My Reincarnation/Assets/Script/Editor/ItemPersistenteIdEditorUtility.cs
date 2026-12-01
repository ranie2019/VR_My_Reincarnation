using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class ItemPersistenteIdEditorUtility
{
    private const string CampoTipoItemId = "tipoItemId";
    private const string CampoItemId = "itemId";
    private const string CampoInstanciaId = "instanciaId";
    private const string CampoOrigemCenaId = "origemCenaId";
    private const string CampoItensDatabase = "itens";
    private const string CampoDatabaseItemId = "itemId";
    private const string CampoDatabasePrefab = "prefab";
    private static readonly string[] PastasIgnoradasNaSincronizacaoPrefabs =
    {
        "Assets/Samples/",
        "Assets/VRTemplateAssets/"
    };

    static ItemPersistenteIdEditorUtility()
    {
        EditorApplication.delayCall += SincronizarIdentidadesAutomaticamente;
        EditorApplication.playModeStateChanged += ConfigurarReposicaoDeItensDaCena.AoMudarPlayMode;
        EditorSceneManager.sceneSaving += ConfigurarReposicaoDeItensDaCena.AoSalvarCena;
    }

    private static void SincronizarIdentidadesAutomaticamente()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        SincronizarIdsDosPrefabs(false);
        GerarIdsDaCenaInterno(false);
    }

    [MenuItem("Tools/Save/Gerar IDs dos Itens Persistentes da Cena")]
    public static void GerarIdsDosItensPersistentesDaCena()
    {
        if (!PodeExecutarFerramentaDeCena("Gerar IDs dos Itens Persistentes da Cena"))
            return;

        GerarIdsDaCenaInterno(true);
    }

    private static void GerarIdsDaCenaInterno(bool registrarUndo)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        Scene cena = SceneManager.GetActiveScene();
        if (!cena.IsValid() || !cena.isLoaded)
        {
            { }
            return;
        }

        List<ItemPersistente> itens = ObterItensPersistentesDaCenaAtiva();
        HashSet<string> idsUsados = new HashSet<string>(StringComparer.Ordinal);
        var origensUsadas = new HashSet<string>(StringComparer.Ordinal);
        int idsGerados = 0;
        int duplicadosCorrigidos = 0;

        for (int i = 0; i < itens.Count; i++)
        {
            ItemPersistente item = itens[i];
            string instanciaId = LerStringSerializada(item, CampoInstanciaId);

            string origemId = LerStringSerializada(item, CampoOrigemCenaId);
            if (ItemPersistente.InstanciaIdEhGuidValido(instanciaId) && idsUsados.Add(instanciaId))
            {
                if (!ItemPersistente.InstanciaIdEhGuidValido(origemId) || !origensUsadas.Add(origemId))
                {
                    DefinirStringSerializada(item, CampoOrigemCenaId, instanciaId);
                    origensUsadas.Add(instanciaId);
                    if (PrefabUtility.IsPartOfPrefabInstance(item)) PrefabUtility.RecordPrefabInstancePropertyModifications(item);
                    EditorUtility.SetDirty(item); EditorSceneManager.MarkSceneDirty(cena);
                }
                continue;
            }

            bool eraDuplicado = !string.IsNullOrWhiteSpace(instanciaId);
            string novoId = CriarGuidUnico(idsUsados);

            if (registrarUndo)
                Undo.RecordObject(item, "Gerar instanciaId persistente");
            DefinirStringSerializada(item, CampoInstanciaId, novoId);
            if (!ItemPersistente.InstanciaIdEhGuidValido(origemId) || !origensUsadas.Add(origemId)) origemId = novoId;
            DefinirStringSerializada(item, CampoOrigemCenaId, origemId);
            origensUsadas.Add(origemId);
            if (PrefabUtility.IsPartOfPrefabInstance(item)) PrefabUtility.RecordPrefabInstancePropertyModifications(item);
            EditorUtility.SetDirty(item);

            idsGerados++;
            if (eraDuplicado)
                duplicadosCorrigidos++;
        }

        if (idsGerados > 0)
            EditorSceneManager.MarkSceneDirty(cena);

        { }
    }

    [MenuItem("Tools/Save/Limpar IDs dos Prefabs ItemPersistente")]
    public static void LimparIdsDosPrefabsItemPersistente()
    {
        if (!PodeExecutarForaDoPlayMode("Limpar IDs dos Prefabs ItemPersistente"))
            return;

        SincronizarIdsDosPrefabs(true);
    }

    private static void SincronizarIdsDosPrefabs(bool salvarAssets)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });
        int prefabsAlterados = 0;
        int idsLimpados = 0;
        // Aplicar overrides ao prefab pode fazer a cena herdar seu GUID. Preserva
        // a identidade das instancias carregadas antes de limpar o asset de origem.
        var identidadesCena = new Dictionary<ItemPersistente, string[]>();
        foreach (var item in Resources.FindObjectsOfTypeAll<ItemPersistente>())
            if (item != null && !EditorUtility.IsPersistent(item) && item.gameObject.scene.IsValid() && item.gameObject.scene.isLoaded &&
                !PrefabUtility.IsPartOfPrefabAsset(item) && !EditorSceneManager.IsPreviewScene(item.gameObject.scene))
            {
                string id = LerStringSerializada(item, CampoInstanciaId);
                if (ItemPersistente.InstanciaIdEhGuidValido(id))
                    identidadesCena[item] = new[] { id, LerStringSerializada(item, CampoOrigemCenaId) };
            }

        AssetDatabase.StartAssetEditing();
        try
        {
            for (int i = 0; i < guids.Length; i++)
            {
                string caminho = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (DeveIgnorarPrefabNaSincronizacao(caminho))
                    continue;

                // Cache apenas da revisao automatica, valido nesta sessao do Editor.
                // Mudancas no prefab OU em suas dependencias invalidam a entrada.
                // A ferramenta manual continua forcando a revisao completa.
                string chaveRevisao = "MyReincarnation.PrefabSync." + guids[i];
                string hashRevisao = AssetDatabase.GetAssetDependencyHash(caminho).ToString();
                if (!salvarAssets && SessionState.GetString(chaveRevisao, string.Empty) == hashRevisao)
                    continue;
                if (!PrefabContemItemPersistente(caminho))
                {
                    SessionState.SetString(chaveRevisao, hashRevisao);
                    continue;
                }

                string tipoIdAutomatico = AssetDatabase.AssetPathToGUID(caminho);
                GameObject raiz = PrefabUtility.LoadPrefabContents(caminho);
                if (raiz == null)
                    continue;

                bool alterouPrefab = false;
                try
                {
                    ItemPersistente[] itens = raiz.GetComponentsInChildren<ItemPersistente>(true);
                    for (int j = 0; j < itens.Length; j++)
                    {
                        string tipoAtual = LerStringSerializada(itens[j], CampoTipoItemId);
                        if (!string.Equals(tipoAtual, tipoIdAutomatico, StringComparison.Ordinal))
                        {
                            DefinirStringSerializada(itens[j], CampoTipoItemId, tipoIdAutomatico);
                            alterouPrefab = true;
                        }

                        if (!string.IsNullOrWhiteSpace(LerStringSerializada(itens[j], CampoOrigemCenaId)))
                        { DefinirStringSerializada(itens[j], CampoOrigemCenaId, string.Empty); alterouPrefab = true; }
                        string instanciaId = LerStringSerializada(itens[j], CampoInstanciaId);
                        if (string.IsNullOrWhiteSpace(instanciaId))
                            continue;

                        DefinirStringSerializada(itens[j], CampoInstanciaId, string.Empty);
                        alterouPrefab = true;
                        idsLimpados++;
                    }

                    if (alterouPrefab)
                    {
                        PrefabUtility.SaveAsPrefabAsset(raiz, caminho);
                        prefabsAlterados++;
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(raiz);
                }
                // Executado somente se a revisao terminou sem excecao.
                // Mantem o hash de entrada: se a sincronizacao modificar o asset,
                // a proxima importacao o revisara com o novo hash.
                SessionState.SetString(chaveRevisao, hashRevisao);
            }
        }
        finally
        {
            AssetDatabase.StopAssetEditing();
            foreach (var par in identidadesCena)
            {
                if (par.Key == null) continue;
                bool mudou = false;
                if (LerStringSerializada(par.Key, CampoInstanciaId) != par.Value[0])
                { DefinirStringSerializada(par.Key, CampoInstanciaId, par.Value[0]); mudou = true; }
                if (ItemPersistente.InstanciaIdEhGuidValido(par.Value[1]) &&
                    LerStringSerializada(par.Key, CampoOrigemCenaId) != par.Value[1])
                { DefinirStringSerializada(par.Key, CampoOrigemCenaId, par.Value[1]); mudou = true; }
                if (!mudou) continue;
                if (PrefabUtility.IsPartOfPrefabInstance(par.Key)) PrefabUtility.RecordPrefabInstancePropertyModifications(par.Key);
                EditorUtility.SetDirty(par.Key);
                EditorSceneManager.MarkSceneDirty(par.Key.gameObject.scene);
            }
        }

        if (salvarAssets && prefabsAlterados > 0)
            AssetDatabase.SaveAssets();

        { }
    }

    private static bool DeveIgnorarPrefabNaSincronizacao(string caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho))
            return true;

        string caminhoNormalizado = caminho.Replace('\\', '/');
        for (int i = 0; i < PastasIgnoradasNaSincronizacaoPrefabs.Length; i++)
        {
            string pastaIgnorada = PastasIgnoradasNaSincronizacaoPrefabs[i];
            if (!string.IsNullOrWhiteSpace(pastaIgnorada) &&
                caminhoNormalizado.StartsWith(pastaIgnorada, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool PrefabContemItemPersistente(string caminho)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(caminho);
        return prefab != null && prefab.GetComponentInChildren<ItemPersistente>(true) != null;
    }

    [MenuItem("Tools/Save/Validar IDs Persistentes")]
    public static void ValidarIdsPersistentes()
    {
        if (!PodeExecutarFerramentaDeCena("Validar IDs Persistentes"))
            return;

        List<ItemPersistente> itens = ObterItensPersistentesDaCenaAtiva();
        Dictionary<string, ItemPersistente> primeiroPorInstanciaId = new Dictionary<string, ItemPersistente>(StringComparer.Ordinal);
        HashSet<string> idsDatabase = ObterIdsDoDatabaseAtivo();

        int avisos = 0;

        for (int i = 0; i < itens.Count; i++)
        {
            ItemPersistente item = itens[i];
            string itemId = item.ObterTipoItemId();
            string instanciaId = LerStringSerializada(item, CampoInstanciaId);

            if (string.IsNullOrWhiteSpace(itemId))
            {
                avisos++;
                { }
            }
            else if (idsDatabase.Count > 0 && !idsDatabase.Contains(itemId))
            {
                avisos++;
                { }
            }

            if (!ItemPersistente.InstanciaIdEhGuidValido(instanciaId))
            {
                avisos++;
                { }
                continue;
            }

            if (primeiroPorInstanciaId.TryGetValue(instanciaId, out ItemPersistente primeiro))
            {
                avisos++;
                { }
            }
            else
            {
                primeiroPorInstanciaId.Add(instanciaId, item);
            }
        }

        avisos += ValidarDatabaseAtivo();
        { }
    }

    private static List<ItemPersistente> ObterItensPersistentesDaCenaAtiva()
    {
        Scene cenaAtiva = SceneManager.GetActiveScene();
        ItemPersistente[] todos = Resources.FindObjectsOfTypeAll<ItemPersistente>();
        List<ItemPersistente> resultado = new List<ItemPersistente>();

        for (int i = 0; i < todos.Length; i++)
        {
            ItemPersistente item = todos[i];
            if (item == null || EditorUtility.IsPersistent(item))
                continue;

            if (PrefabUtility.IsPartOfPrefabAsset(item.gameObject))
                continue;

            if (item.gameObject.scene == cenaAtiva)
                resultado.Add(item);
        }

        return resultado;
    }

    private static bool PodeExecutarFerramentaDeCena(string nomeOperacao)
    {
        if (!PodeExecutarForaDoPlayMode(nomeOperacao))
            return false;

        var prefabStage = PrefabStageUtility.GetCurrentPrefabStage();
        if (prefabStage != null && SceneManager.GetActiveScene() == prefabStage.scene)
        {
            { }
            return false;
        }

        return true;
    }

    private static bool PodeExecutarForaDoPlayMode(string nomeOperacao)
    {
        if (!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode)
            return true;

        { }
        return false;
    }

    private static HashSet<string> ObterIdsDoDatabaseAtivo()
    {
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        ItemDatabaseLocal database = ObterDatabaseAtivo();
        if (database == null)
            return ids;

        SerializedObject serializedObject = new SerializedObject(database);
        SerializedProperty itens = serializedObject.FindProperty(CampoItensDatabase);
        if (itens == null || !itens.isArray)
            return ids;

        for (int i = 0; i < itens.arraySize; i++)
        {
            SerializedProperty entrada = itens.GetArrayElementAtIndex(i);
            SerializedProperty tipoItemId = entrada.FindPropertyRelative(CampoTipoItemId);
            SerializedProperty itemId = entrada.FindPropertyRelative(CampoDatabaseItemId);
            if (tipoItemId != null && !string.IsNullOrWhiteSpace(tipoItemId.stringValue))
                ids.Add(tipoItemId.stringValue.Trim());
            if (itemId != null && !string.IsNullOrWhiteSpace(itemId.stringValue))
                ids.Add(itemId.stringValue.Trim());
        }

        return ids;
    }

    private static int ValidarDatabaseAtivo()
    {
        ItemDatabaseLocal database = ObterDatabaseAtivo();
        if (database == null)
        {
            { }
            return 1;
        }

        int avisos = 0;
        SerializedObject serializedObject = new SerializedObject(database);
        SerializedProperty itens = serializedObject.FindProperty(CampoItensDatabase);
        if (itens == null || !itens.isArray)
        {
            { }
            return 1;
        }

        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < itens.arraySize; i++)
        {
            SerializedProperty entrada = itens.GetArrayElementAtIndex(i);
            SerializedProperty itemId = entrada.FindPropertyRelative(CampoDatabaseItemId);
            SerializedProperty prefab = entrada.FindPropertyRelative(CampoDatabasePrefab);

            bool itemIdVazio = itemId == null || string.IsNullOrWhiteSpace(itemId.stringValue);
            bool prefabVazio = prefab == null || prefab.objectReferenceValue == null;

            if (itemIdVazio && prefabVazio)
            {
                avisos++;
                { }
                continue;
            }

            if (itemIdVazio)
            {
                avisos++;
                { }
                continue;
            }

            string id = itemId.stringValue.Trim();
            if (!ids.Add(id))
            {
                avisos++;
                { }
            }

            if (prefabVazio)
            {
                avisos++;
                { }
            }
        }

        return avisos;
    }

    private static ItemDatabaseLocal ObterDatabaseAtivo()
    {
        Scene cenaAtiva = SceneManager.GetActiveScene();
        ItemDatabaseLocal[] databases = Resources.FindObjectsOfTypeAll<ItemDatabaseLocal>();
        for (int i = 0; i < databases.Length; i++)
        {
            ItemDatabaseLocal database = databases[i];
            if (database == null || EditorUtility.IsPersistent(database))
                continue;

            if (database.gameObject.scene == cenaAtiva)
                return database;
        }

        return null;
    }

    private static string LerStringSerializada(UnityEngine.Object alvo, string nomeCampo)
    {
        SerializedObject serializedObject = new SerializedObject(alvo);
        SerializedProperty propriedade = serializedObject.FindProperty(nomeCampo);
        return propriedade == null ? string.Empty : propriedade.stringValue.Trim();
    }

    private static void DefinirStringSerializada(UnityEngine.Object alvo, string nomeCampo, string valor)
    {
        SerializedObject serializedObject = new SerializedObject(alvo);
        SerializedProperty propriedade = serializedObject.FindProperty(nomeCampo);
        if (propriedade == null)
            return;

        propriedade.stringValue = valor;
        serializedObject.ApplyModifiedProperties();
    }

    private static string CriarGuidUnico(HashSet<string> idsUsados)
    {
        string id;
        do
        {
            id = Guid.NewGuid().ToString("N");
        }
        while (!idsUsados.Add(id));

        return id;
    }

    private static string ObterCaminhoHierarquia(Transform transform)
    {
        if (transform == null)
            return "(sem transform)";

        string caminho = transform.name;
        Transform atual = transform.parent;
        while (atual != null)
        {
            caminho = atual.name + "/" + caminho;
            atual = atual.parent;
        }

        return caminho;
    }
}

internal sealed class ConfigurarReposicaoDeItensDaCena : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        PrepararCena(scene, preservarListaSeNaoEncontrar: true);
    }

    internal static void AoMudarPlayMode(PlayModeStateChange estado)
    {
        if (estado != PlayModeStateChange.ExitingEditMode) return;
        for (int i = 0; i < SceneManager.sceneCount; i++)
            PrepararCena(SceneManager.GetSceneAt(i));
    }

    internal static void AoSalvarCena(Scene scene, string caminho)
    {
        if (!EditorApplication.isPlaying)
            PrepararCena(scene);
    }

    private static void PrepararCena(Scene scene, bool preservarListaSeNaoEncontrar = false)
    {
        if (!scene.IsValid() || !scene.isLoaded || EditorSceneManager.IsPreviewScene(scene))
            return;
        var gestores = new List<SaveManager>();
        GameObject[] raizes = scene.GetRootGameObjects();
        foreach (GameObject raiz in raizes)
            gestores.AddRange(raiz.GetComponentsInChildren<SaveManager>(true));
        if (gestores.Count == 0) return;

        // O Unity prepara a cena antes de criar os clones durante a partida.
        var originais = new List<KeyValuePair<ItemPersistente, GameObject>>();
        var modelos = new Dictionary<string, GameObject>();
        foreach (GameObject raiz in raizes)
        {
            foreach (ItemPersistente item in raiz.GetComponentsInChildren<ItemPersistente>(true))
            {
                if (item.GetComponent<Respawnitem>() != null || item.GetComponent<Cocumelo>() != null ||
                    !PrefabUtility.IsAnyPrefabInstanceRoot(item.gameObject))
                    continue;

                string caminho = PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(item.gameObject);
                if (string.IsNullOrEmpty(caminho)) continue;
                if (!modelos.TryGetValue(caminho, out GameObject modelo))
                {
                    modelo = AssetDatabase.LoadAssetAtPath<GameObject>(caminho);
                    modelos.Add(caminho, modelo);
                }
                if (modelo != null && modelo.GetComponent<ItemPersistente>() != null)
                    originais.Add(new KeyValuePair<ItemPersistente, GameObject>(item, modelo));
            }
        }

        // A cena processada pode ja ter perdido os vinculos de prefab.
        if (preservarListaSeNaoEncontrar && originais.Count == 0) return;
        foreach (SaveManager gestor in gestores)
        {
            using (var serializado = new SerializedObject(gestor))
            {
                SerializedProperty lista = serializado.FindProperty("originaisComReposicao");
                lista.arraySize = originais.Count;
                for (int i = 0; i < originais.Count; i++)
                {
                    SerializedProperty entrada = lista.GetArrayElementAtIndex(i);
                    entrada.FindPropertyRelative("original").objectReferenceValue = originais[i].Key;
                    entrada.FindPropertyRelative("prefab").objectReferenceValue = originais[i].Value;
                }
                serializado.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
