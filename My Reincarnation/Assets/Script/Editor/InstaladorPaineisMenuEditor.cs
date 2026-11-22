using UnityEditor;
using UnityEngine;

/// <summary>
/// Grava os paineis Social, Mapa e Configuracoes (componentes) no prefab do Player para que a interface
/// apareca tambem no Editor, fora do Play. Roda sozinho uma vez e pode ser repetido pelo menu:
/// My Reincarnation > Paineis do Menu > Instalar nos prefabs.
/// O conteudo mostrado no Editor e apenas uma previa (nao e salvo na cena).
/// </summary>
public static class InstaladorPaineisMenuEditor
{
    private const string ChaveInstalado = "MR_PaineisMenuInstalados_v1";
    private const string CaminhoPlayer = "Assets/Avatar/Player.prefab";

    [InitializeOnLoadMethod]
    private static void ExecutarUmaVez()
    {
        if (EditorPrefs.GetBool(ChaveInstalado, false)) return;

        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            if (Instalar(false)) EditorPrefs.SetBool(ChaveInstalado, true);
        };
    }

    [MenuItem("My Reincarnation/Paineis do Menu/Instalar nos prefabs")]
    private static void Manual()
    {
        Instalar(true);
    }

    private static bool Instalar(bool mostrarDialogo)
    {
        string caminho = CaminhoPlayer;
        if (AssetDatabase.LoadAssetAtPath<GameObject>(caminho) == null)
        {
            string[] guids = AssetDatabase.FindAssets("Player t:Prefab");
            caminho = guids.Length > 0 ? AssetDatabase.GUIDToAssetPath(guids[0]) : null;
        }

        if (string.IsNullOrEmpty(caminho))
        {
            Debug.LogWarning("[PaineisMenu] Prefab do Player nao encontrado.");
            return false;
        }

        GameObject raiz = PrefabUtility.LoadPrefabContents(caminho);
        try
        {
            MyMenu[] menus = raiz.GetComponentsInChildren<MyMenu>(true);
            if (menus.Length == 0)
            {
                Debug.LogWarning("[PaineisMenu] Nenhum MyMenu em '" + caminho + "'.");
                return false;
            }

            int adicionados = 0;
            for (int i = 0; i < menus.Length; i++)
                adicionados += InstaladorPaineisMenu.InstalarNoMenu(menus[i]);

            if (adicionados > 0)
            {
                PrefabUtility.SaveAsPrefabAsset(raiz, caminho);
                Debug.Log("[PaineisMenu] " + adicionados + " painel(is) gravado(s) em '" + caminho + "'.");
            }

            if (mostrarDialogo)
                EditorUtility.DisplayDialog("Paineis do menu",
                    adicionados > 0 ? adicionados + " painel(is) instalado(s) em " + caminho + "."
                                    : "Os paineis ja estavam instalados.", "OK");
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(raiz);
        }
    }
}
