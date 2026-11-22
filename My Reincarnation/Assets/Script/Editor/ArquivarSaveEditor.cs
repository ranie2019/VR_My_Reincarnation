#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Move os arquivos de save atuais para uma subpasta de backup (nao apaga nada),
/// para o jogo comecar sem save. Use com o Play parado.
/// </summary>
public static class ArquivarSaveEditor
{
    [MenuItem("My Reincarnation/Save/Arquivar save atual (backup)")]
    public static void Arquivar()
    {
        if (EditorApplication.isPlaying)
        {
            EditorUtility.DisplayDialog("Arquivar save", "Pare o Play antes de arquivar o save.", "OK");
            return;
        }

        string pasta = Application.persistentDataPath;
        if (!Directory.Exists(pasta))
        {
            Debug.Log("[ArquivarSave] Pasta de save nao existe: " + pasta);
            return;
        }

        string[] arquivos = Directory.GetFiles(pasta, "save*");
        if (arquivos.Length == 0)
        {
            Debug.Log("[ArquivarSave] Nenhum arquivo save* em " + pasta);
            return;
        }

        string destino = Path.Combine(pasta, "save_arquivado_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        Directory.CreateDirectory(destino);

        int movidos = 0;
        foreach (string arquivo in arquivos)
        {
            try
            {
                File.Move(arquivo, Path.Combine(destino, Path.GetFileName(arquivo)));
                movidos++;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ArquivarSave] Falha ao mover " + arquivo + ": " + ex.Message);
            }
        }

        Debug.Log("[ArquivarSave] " + movidos + " arquivo(s) movido(s) para: " + destino);
    }
}
#endif
