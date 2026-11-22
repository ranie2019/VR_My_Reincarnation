using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Base dos paineis do menu VR que sao montados por codigo (Social, Mapa, Configuracoes).
/// O conteudo e construido numa area de largura fixa (1000 unidades) e escalado para
/// caber no painel existente, entao funciona com qualquer tamanho/escala de Canvas.
/// </summary>
[ExecuteAlways]
public abstract class PainelMenuBase : MonoBehaviour
{
    protected const float LarguraProjeto = 1000f;

    private RectTransform raizEscalada;
    private RectTransform areaConteudo;
    private bool construido;
    private Vector2 ultimoTamanhoPainel;

    protected RectTransform AreaConteudo => areaConteudo;

    protected abstract void ConstruirConteudo(RectTransform area);

    /// <summary>False quando o painel usa um layout montado a mao na cena (nada e gerado por codigo).</summary>
    protected virtual bool ConstruirAutomaticamente => true;

    protected virtual void AoAbrir() { }
    protected virtual void AoFechar() { }

    protected virtual void OnEnable()
    {
        if (!construido)
            construido = ConstruirAutomaticamente ? Construir() : true;

        AjustarEscala(true);
        if (construido) AoAbrir();
    }

    protected virtual void OnDisable()
    {
        if (construido) AoFechar();
    }

    protected virtual void LateUpdate()
    {
        if (construido) AjustarEscala(false);
    }

    /// <summary>Apaga e monta o conteudo de novo (ex.: depois de restaurar padroes).</summary>
    protected void Reconstruir()
    {
        if (areaConteudo == null) return;
        for (int i = areaConteudo.childCount - 1; i >= 0; i--)
            Destruir(areaConteudo.GetChild(i).gameObject);
        ConstruirConteudo(areaConteudo);
        MarcarSomenteVisualizacao();
    }

    /// <summary>Destroy no Play, DestroyImmediate no Editor (onde Destroy nao pode ser usado).</summary>
    protected static void Destruir(GameObject go)
    {
        if (go == null) return;
        if (Application.isPlaying) Destroy(go);
        else DestroyImmediate(go);
    }

    /// <summary>
    /// No Editor o conteudo e so uma previa: nao e salvo na cena/prefab (DontSave) e e refeito sempre que o painel for ativado.
    /// </summary>
    private void MarcarSomenteVisualizacao()
    {
        if (Application.isPlaying || raizEscalada == null) return;
        Transform[] todos = raizEscalada.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < todos.Length; i++)
            todos[i].gameObject.hideFlags = HideFlags.DontSave;
    }

    private bool Construir()
    {
        RectTransform painel = transform as RectTransform;
        if (painel == null)
        {
            Debug.LogWarning("[PainelMenu] O painel '" + name + "' nao tem RectTransform; interface nao criada.", this);
            return false;
        }

        // Sobras de uma previa anterior do Editor (DontSave sobrevive a recompilacao): remove antes de montar de novo.
        for (int i = transform.childCount - 1; i >= 0; i--)
            if (transform.GetChild(i).name == "ConteudoMVP") DestroyImmediate(transform.GetChild(i).gameObject);

        raizEscalada = ConstrutorUIMenu.CriarRetangulo("ConteudoMVP", transform);
        raizEscalada.anchorMin = raizEscalada.anchorMax = new Vector2(0.5f, 0.5f);
        raizEscalada.pivot = new Vector2(0.5f, 0.5f);

        Image fundo = ConstrutorUIMenu.CriarImagem("Fundo", raizEscalada, ConstrutorUIMenu.FundoPainel);
        ConstrutorUIMenu.Esticar(fundo.rectTransform);

        areaConteudo = ConstrutorUIMenu.CriarRetangulo("Area", raizEscalada);
        ConstrutorUIMenu.Esticar(areaConteudo);

        raizEscalada.SetAsLastSibling();
        ConstruirConteudo(areaConteudo);
        MarcarSomenteVisualizacao();
        return true;
    }

    private void AjustarEscala(bool forcar)
    {
        RectTransform painel = transform as RectTransform;
        if (painel == null || raizEscalada == null) return;

        Vector2 tamanho = painel.rect.size;
        if (tamanho.x < 1f || tamanho.y < 1f) tamanho = new Vector2(LarguraProjeto, LarguraProjeto * 0.6f);
        if (!forcar && (tamanho - ultimoTamanhoPainel).sqrMagnitude < 0.0001f) return;
        ultimoTamanhoPainel = tamanho;

        raizEscalada.sizeDelta = new Vector2(LarguraProjeto, LarguraProjeto * tamanho.y / tamanho.x);
        raizEscalada.localScale = Vector3.one * (tamanho.x / LarguraProjeto);
        raizEscalada.anchoredPosition = Vector2.zero;
    }
}
