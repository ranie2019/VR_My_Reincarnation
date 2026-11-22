using System;
using System.Collections.Generic;
using UnityEngine;

public enum CategoriaInventario
{
    Geral = 0,
    Equipamentos = 1,
    Consumiveis = 2,
    Missao = 3,
    Materiais = 4
}

/// <summary>
/// Opcional (legado): forca a categoria de um item que nao tem ItemInventarioDados.
/// Preferir o campo "Categoria no inventario" do ItemInventarioDados.
/// </summary>
[DisallowMultipleComponent]
public class CategoriaItemInventario : MonoBehaviour
{
    public CategoriaInventario categoria = CategoriaInventario.Materiais;
}

/// <summary>Aba atualmente filtrada no inventario; consultada pelos slots ao aceitar um item.</summary>
public static class FiltroCategoriaInventario
{
    private static readonly Dictionary<int, CategoriaInventario> cache = new Dictionary<int, CategoriaInventario>();

    /// <summary>Geral = sem filtro.</summary>
    public static CategoriaInventario Ativa = CategoriaInventario.Geral;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reiniciar()
    {
        Ativa = CategoriaInventario.Geral;
        cache.Clear();
    }

    public static CategoriaInventario CategoriaDe(Component item)
    {
        if (item == null) return CategoriaInventario.Geral;
        int id = item.gameObject.GetInstanceID();
        if (cache.TryGetValue(id, out CategoriaInventario cat)) return cat;
        cat = CategoriaInventarioUtil.Classificar(item.gameObject, null);
        if (cache.Count > 512) cache.Clear();
        cache[id] = cat;
        return cat;
    }

    /// <summary>Na aba Geral tudo e aceito; nas demais, so itens daquela categoria.</summary>
    public static bool PermiteItem(Component item)
    {
        if (Ativa == CategoriaInventario.Geral || item == null) return true;
        return CategoriaDe(item) == Ativa;
    }
}

public static class CategoriaInventarioUtil
{
    private static readonly string[] TiposEquipamento =
    {
        "Espada", "Escudo", "Arco", "CajadoMagico", "Machado", "Picareta", "Equipamento",
        "EquiparElmo", "EquiparPeitoral", "EquiparManoplas", "AtributosManoplas", "Flecha"
    };

    private static readonly string[] TiposConsumivel = { "Cocumelo" };

    private static readonly string[] PalavrasConsumivel =
    {
        "pocao", "elixir", "cogumelo", "cocumelo", "comida", "carne", "pao", "fruta", "erva", "cura"
    };

    public static string Rotulo(CategoriaInventario categoria)
    {
        switch (categoria)
        {
            case CategoriaInventario.Geral: return "Geral";
            case CategoriaInventario.Equipamentos: return "Equipamentos";
            case CategoriaInventario.Consumiveis: return "Consumiveis";
            case CategoriaInventario.Missao: return "Missao";
            default: return "Materiais";
        }
    }

    /// <summary>
    /// Ordem: 1) campo "Categoria no inventario" do ItemInventarioDados; 2) componente CategoriaItemInventario;
    /// 3) deteccao automatica. Itens sem categoria (Materiais) aparecem so na aba Geral.
    /// </summary>
    public static CategoriaInventario Classificar(GameObject item, IList<string> nomesItensMissao)
    {
        if (item == null)
            return CategoriaInventario.Materiais;

        ItemInventarioDados dados = item.GetComponentInChildren<ItemInventarioDados>(true);
        if (dados != null)
        {
            switch (dados.TipoNoInventario)
            {
                case TipoItemInventario.Equipamento: return CategoriaInventario.Equipamentos;
                case TipoItemInventario.Consumo: return CategoriaInventario.Consumiveis;
                case TipoItemInventario.Missao: return CategoriaInventario.Missao;
            }
        }

        CategoriaItemInventario manual = item.GetComponentInChildren<CategoriaItemInventario>(true);
        if (manual != null && manual.categoria != CategoriaInventario.Geral)
            return manual.categoria;

        return ClassificarAutomatico(item, dados, nomesItensMissao);
    }

    /// <summary>Sugestao automatica (ignora o campo do ItemInventarioDados). Usada tambem pela auditoria do editor.</summary>
    public static CategoriaInventario ClassificarAutomatico(GameObject item, ItemInventarioDados dados, IList<string> nomesItensMissao)
    {
        if (item == null)
            return CategoriaInventario.Materiais;

        string nome = dados != null ? dados.NomeItem : SlotInventario.LimparNomeItem(item.name);
        string nomeNorm = ConstrutorUIMenu.Normalizar(nome);

        if (dados != null && dados.EhFlecha())
            return CategoriaInventario.Equipamentos;

        if (nomesItensMissao != null)
        {
            for (int i = 0; i < nomesItensMissao.Count; i++)
            {
                string alvo = ConstrutorUIMenu.Normalizar(nomesItensMissao[i]);
                if (!string.IsNullOrEmpty(alvo) && nomeNorm.Contains(alvo))
                    return CategoriaInventario.Missao;
            }
        }

        MonoBehaviour[] componentes = item.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < componentes.Length; i++)
        {
            if (componentes[i] == null) continue;
            for (Type t = componentes[i].GetType(); t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                if (Array.IndexOf(TiposEquipamento, t.Name) >= 0) return CategoriaInventario.Equipamentos;
                if (Array.IndexOf(TiposConsumivel, t.Name) >= 0) return CategoriaInventario.Consumiveis;
            }
        }

        for (int i = 0; i < PalavrasConsumivel.Length; i++)
            if (nomeNorm.Contains(PalavrasConsumivel[i]))
                return CategoriaInventario.Consumiveis;

        return CategoriaInventario.Materiais;
    }
}
