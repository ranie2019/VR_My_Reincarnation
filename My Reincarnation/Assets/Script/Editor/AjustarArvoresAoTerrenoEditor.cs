#if UNITY_EDITOR
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Cravar as arvores no chao: move cada arvore (VidaArvore) no eixo Y ate a base da malha ficar
/// levemente enterrada na superficie do Terrain. So altera Y. Desfaz com Ctrl+Z.
/// </summary>
public static class AjustarArvoresAoTerrenoEditor
{
    // Quanto a base entra no chao (metros), como um tronco real fincado na terra.
    private const float Enterrar = 0.05f;
    private const float Tolerancia = 0.005f;

    [MenuItem("My Reincarnation/Natureza/Ajustar todas as arvores ao terreno")]
    public static void AjustarTodas()
    {
        VidaArvore[] arvores = Object.FindObjectsByType<VidaArvore>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Executar(arvores);
    }

    [MenuItem("My Reincarnation/Natureza/Ajustar arvores selecionadas ao terreno")]
    public static void AjustarSelecionadas()
    {
        var lista = new System.Collections.Generic.List<VidaArvore>();
        foreach (GameObject go in Selection.gameObjects)
            lista.AddRange(go.GetComponentsInChildren<VidaArvore>(true));
        Executar(lista.ToArray());
    }

    private static void Executar(VidaArvore[] arvores)
    {
        if (arvores == null || arvores.Length == 0)
        {
            Debug.LogWarning("[AjustarArvores] Nenhuma arvore (VidaArvore) encontrada.");
            return;
        }

        Terrain[] terrenos = Terrain.activeTerrains;
        if (terrenos == null || terrenos.Length == 0)
        {
            Debug.LogWarning("[AjustarArvores] Nenhum Terrain ativo na cena.");
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Ajustar arvores ao terreno");
        int grupo = Undo.GetCurrentGroup();

        int ajustadas = 0, semMalha = 0, foraDoTerreno = 0;
        float maiorDeslocamento = 0f;
        var avisos = new StringBuilder();

        for (int i = 0; i < arvores.Length; i++)
        {
            VidaArvore arvore = arvores[i];
            if (arvore == null) continue;

            Transform t = arvore.transform;

            if (!TentarObterBaseMundo(t, out float baseY))
            {
                semMalha++;
                if (avisos.Length < 1500) avisos.AppendLine("  sem malha: " + Caminho(t));
                continue;
            }

            if (!TentarObterAlturaTerreno(terrenos, t.position, out float chaoY))
            {
                foraDoTerreno++;
                if (avisos.Length < 1500) avisos.AppendLine("  fora do terreno: " + Caminho(t));
                continue;
            }

            float delta = (chaoY - Enterrar) - baseY;
            if (Mathf.Abs(delta) < Tolerancia) continue;

            Undo.RecordObject(t, "Ajustar arvore ao terreno");
            Vector3 p = t.position;
            p.y += delta;
            t.position = p;
            EditorUtility.SetDirty(t);
            if (t.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(t.gameObject.scene);

            ajustadas++;
            maiorDeslocamento = Mathf.Max(maiorDeslocamento, Mathf.Abs(delta));
        }

        Undo.CollapseUndoOperations(grupo);

        Debug.Log("[AjustarArvores] " + arvores.Length + " arvore(s) verificada(s): " + ajustadas + " ajustada(s) " +
                  "(maior deslocamento " + maiorDeslocamento.ToString("0.00") + " m), " + semMalha + " sem malha, " +
                  foraDoTerreno + " fora do terreno. Salve a cena (Ctrl+S). Ctrl+Z desfaz.\n" + avisos);
    }

    // Menor Y no mundo entre todas as malhas da arvore (funciona mesmo com o objeto inativo).
    private static bool TentarObterBaseMundo(Transform raiz, out float baseY)
    {
        baseY = float.MaxValue;
        bool achou = false;

        MeshFilter[] filtros = raiz.GetComponentsInChildren<MeshFilter>(true);
        for (int i = 0; i < filtros.Length; i++)
        {
            if (filtros[i] == null || filtros[i].sharedMesh == null) continue;
            achou |= AtualizarMinimo(filtros[i].sharedMesh.bounds, filtros[i].transform, ref baseY);
        }

        SkinnedMeshRenderer[] skins = raiz.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        for (int i = 0; i < skins.Length; i++)
        {
            if (skins[i] == null || skins[i].sharedMesh == null) continue;
            achou |= AtualizarMinimo(skins[i].sharedMesh.bounds, skins[i].transform, ref baseY);
        }

        return achou;
    }

    private static bool AtualizarMinimo(Bounds local, Transform t, ref float minY)
    {
        Vector3 c = local.center, e = local.extents;
        for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 w = t.TransformPoint(c + new Vector3(sx * e.x, sy * e.y, sz * e.z));
                    if (w.y < minY) minY = w.y;
                }
        return true;
    }

    private static bool TentarObterAlturaTerreno(Terrain[] terrenos, Vector3 pos, out float y)
    {
        y = 0f;
        for (int i = 0; i < terrenos.Length; i++)
        {
            Terrain terreno = terrenos[i];
            if (terreno == null || terreno.terrainData == null) continue;

            Vector3 origem = terreno.transform.position;
            Vector3 tamanho = terreno.terrainData.size;
            if (pos.x < origem.x || pos.x > origem.x + tamanho.x || pos.z < origem.z || pos.z > origem.z + tamanho.z)
                continue;

            y = terreno.SampleHeight(pos) + origem.y;
            return true;
        }
        return false;
    }

    private static string Caminho(Transform t)
    {
        string s = t.name;
        for (Transform p = t.parent; p != null; p = p.parent) s = p.name + "/" + s;
        return s;
    }
}
#endif
