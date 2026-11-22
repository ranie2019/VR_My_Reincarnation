using UnityEngine;

/// <summary>Em qual aba do inventario o item aparece (alem do Geral, onde todos aparecem).</summary>
public enum TipoItemInventario
{
    [InspectorName("Equipamento")] Equipamento = 0,
    [InspectorName("Consumo")] Consumo = 1,
    [InspectorName("Missao")] Missao = 2
}

[DisallowMultipleComponent]
public class ItemInventarioDados : MonoBehaviour
{
    [SerializeField] private string nomeItem;
    [SerializeField] private GameObject prefabParaStack;

    [Header("Categoria no inventario")]
    [Tooltip("Aba em que o item aparece alem do Geral (o Geral mostra tudo sempre).")]
    [SerializeField] private TipoItemInventario tipoNoInventario = TipoItemInventario.Equipamento;

    [Header("Flecha / Municao")]
    [SerializeField] private bool ehFlecha;
    [SerializeField] private string idTipoFlecha;
    [SerializeField] private GameObject prefabFlechaParaDisparo;
    [SerializeField] private Sprite iconeFlecha;
    [SerializeField] private string nomeExibicaoFlecha;

    public string NomeItem => string.IsNullOrWhiteSpace(nomeItem)
        ? SlotInventario.LimparNomeItem(gameObject.name)
        : nomeItem.Trim();

    public GameObject PrefabParaStack => prefabParaStack;

    public TipoItemInventario TipoNoInventario => tipoNoInventario;

    public bool EhFlecha()
    {
        return ehFlecha;
    }

    public string ObterIdTipoFlecha()
    {
        if (!string.IsNullOrWhiteSpace(idTipoFlecha))
            return idTipoFlecha.Trim();

        return NomeItem;
    }

    public GameObject ObterPrefabFlechaParaDisparo()
    {
        if (prefabFlechaParaDisparo != null)
            return prefabFlechaParaDisparo;

        if (prefabParaStack != null)
            return prefabParaStack;

        return gameObject;
    }

    public Sprite ObterIconeFlecha()
    {
        return iconeFlecha;
    }

    public string ObterNomeExibicaoFlecha()
    {
        return string.IsNullOrWhiteSpace(nomeExibicaoFlecha)
            ? NomeItem
            : nomeExibicaoFlecha.Trim();
    }
}
