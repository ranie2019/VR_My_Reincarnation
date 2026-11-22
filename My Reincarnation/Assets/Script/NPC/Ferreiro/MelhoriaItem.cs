using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Guarda o nivel de melhoria (fortificacao) de cada equipamento, por instancia (ItemPersistente).
/// Arquivo proprio: melhorias_itens.json em Application.persistentDataPath.
/// Bonus de dano/defesa: max(nivel, 10% do valor base x nivel).
/// </summary>
public static class MelhoriaItem
{
    [Serializable]
    private class Arquivo
    {
        public System.Collections.Generic.List<string> ids = new System.Collections.Generic.List<string>();
        public System.Collections.Generic.List<int> niveis = new System.Collections.Generic.List<int>();
    }

    private static Dictionary<string, int> niveis;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Limpar() { niveis = null; }

    private static string Caminho { get { return Path.Combine(Application.persistentDataPath, "melhorias_itens.json"); } }

    private static Dictionary<string, int> Carregar()
    {
        if (niveis != null) return niveis;
        niveis = new Dictionary<string, int>();
        try
        {
            string caminho = Caminho;
            if (!File.Exists(caminho)) return niveis;
            Arquivo dados = JsonUtility.FromJson<Arquivo>(File.ReadAllText(caminho));
            if (dados == null || dados.ids == null || dados.niveis == null) return niveis;
            int n = Mathf.Min(dados.ids.Count, dados.niveis.Count);
            for (int i = 0; i < n; i++)
                if (!string.IsNullOrEmpty(dados.ids[i]) && dados.niveis[i] > 0) niveis[dados.ids[i]] = dados.niveis[i];
        }
        catch (Exception e) { Debug.LogWarning("[MelhoriaItem] Falha ao ler melhorias: " + e.Message); }
        return niveis;
    }

    public static int ObterNivel(string instanciaId)
    {
        if (string.IsNullOrEmpty(instanciaId)) return 0;
        int nivel;
        return Carregar().TryGetValue(instanciaId, out nivel) ? nivel : 0;
    }

    public static int ObterNivel(Component item)
    {
        if (item == null) return 0;
        ItemPersistente pers = item.GetComponentInParent<ItemPersistente>(true);
        return pers != null ? ObterNivel(pers.ObterInstanciaIdSemGerar()) : 0;
    }

    /// <summary>Bonus a somar ao valor base (dano ou defesa). Zero quando o item nao foi melhorado.</summary>
    public static int Bonus(Component item, int valorBase)
    {
        int nivel = ObterNivel(item);
        if (nivel <= 0) return 0;
        return Mathf.Max(nivel, Mathf.RoundToInt(Mathf.Max(0, valorBase) * 0.10f * nivel));
    }

    public static bool DefinirNivel(string instanciaId, int nivel)
    {
        if (string.IsNullOrEmpty(instanciaId)) return false;
        Dictionary<string, int> mapa = Carregar();
        bool existia = mapa.TryGetValue(instanciaId, out int anterior);
        if (nivel > 0) mapa[instanciaId] = nivel; else mapa.Remove(instanciaId);
        if (Gravar()) return true;
        if (existia) mapa[instanciaId] = anterior; else mapa.Remove(instanciaId);
        return false;
    }

    private static bool Gravar()
    {
        try
        {
            var dados = new Arquivo();
            foreach (var par in niveis) { dados.ids.Add(par.Key); dados.niveis.Add(par.Value); }
            string caminho = Caminho;
            string temp = caminho + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(dados));
            try
            {
                if (File.Exists(caminho)) File.Replace(temp, caminho, null);
                else File.Move(temp, caminho);
            }
            catch
            {
                File.Copy(temp, caminho, true);
                File.Delete(temp);
            }
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError("[MelhoriaItem] Falha ao gravar melhorias: " + e.Message);
            return false;
        }
    }
}
