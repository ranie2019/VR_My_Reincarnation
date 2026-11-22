#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Lista a categoria de inventario de todos os prefabs com ItemInventarioDados e a sugestao automatica.
/// "Aplicar" marca como Consumo apenas o que a deteccao reconhece com certeza como consumivel.
/// </summary>
public static class AuditoriaCategoriasInventarioEditor
{
    [MenuItem("My Reincarnation/Inventario/Auditar categorias dos itens")]
    public static void Auditar() { Executar(false); }

    [MenuItem("My Reincarnation/Inventario/Aplicar Consumo nos itens detectados")]
    public static void AplicarConsumo() { Executar(true); }

    private static void Executar(bool aplicar)
    {
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });
        var linhas = new StringBuilder();
        int total = 0, alterados = 0, duvidosos = 0;

        for (int i = 0; i < guids.Length; i++)
        {
            string caminho = AssetDatabase.GUIDToAssetPath(guids[i]);
            GameObject go = AssetDatabase.LoadAssetAtPath<GameObject>(caminho);
            if (go == null) continue;

            ItemInventarioDados dados = go.GetComponentInChildren<ItemInventarioDados>(true);
            if (dados == null) continue;

            total++;
            TipoItemInventario atual = dados.TipoNoInventario;
            CategoriaInventario sugerida = CategoriaInventarioUtil.ClassificarAutomatico(go, dados, null);

            string aviso = "";
            if (sugerida == CategoriaInventario.Materiais)
            {
                duvidosos++;
                aviso = "  <-- sem categoria clara: confira (Equipamento, Consumo ou Missao?)";
            }
            else if (sugerida == CategoriaInventario.Consumiveis && atual != TipoItemInventario.Consumo)
            {
                aviso = "  <-- parece Consumo";
                if (aplicar)
                {
                    var so = new SerializedObject(dados);
                    SerializedProperty prop = so.FindProperty("tipoNoInventario");
                    if (prop != null)
                    {
                        prop.enumValueIndex = (int)TipoItemInventario.Consumo;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        EditorUtility.SetDirty(dados);
                        alterados++;
                        aviso = "  <-- AJUSTADO para Consumo";
                    }
                }
            }

            linhas.AppendLine(caminho + " | atual: " + atual + " | sugerida: " + CategoriaInventarioUtil.Rotulo(sugerida) + aviso);
        }

        if (alterados > 0) AssetDatabase.SaveAssets();

        Debug.Log("[AuditoriaCategorias] " + total + " item(ns) com ItemInventarioDados; " +
                  alterados + " ajustado(s); " + duvidosos + " sem categoria clara.\n" + linhas);
    }
}
#endif
