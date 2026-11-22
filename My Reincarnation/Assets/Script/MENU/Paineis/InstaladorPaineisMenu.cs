using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Liga automaticamente os paineis Social, Mapa e Configuracoes as abas do MyMenu quando o jogo inicia
/// (sem precisar editar a cena). Identifica a aba pelo nome do botao, do texto do botao e do painel.
/// Tambem carrega e aplica as configuracoes salvas do jogador.
/// </summary>
public class InstaladorPaineisMenu : MonoBehaviour
{
    private static InstaladorPaineisMenu instancia;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reiniciar()
    {
        instancia = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Iniciar()
    {
        if (instancia != null) return;
        GameObject go = new GameObject("InstaladorPaineisMenu");
        DontDestroyOnLoad(go);
        instancia = go.AddComponent<InstaladorPaineisMenu>();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += AoCarregarCena;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= AoCarregarCena;
    }

    private void Start()
    {
        ConfiguracoesJogo.Carregar();
        StartCoroutine(TentarInstalar());
    }

    private void AoCarregarCena(Scene cena, LoadSceneMode modo)
    {
        StopAllCoroutines();
        StartCoroutine(TentarInstalar());
    }

    // O menu pode estar dentro de um prefab instanciado depois do carregamento: tenta por alguns segundos.
    private IEnumerator TentarInstalar()
    {
        for (int tentativa = 0; tentativa < 20; tentativa++)
        {
            if (Instalar()) yield break;
            yield return new WaitForSeconds(0.5f);
        }
        Debug.LogWarning("[PaineisMenu] Nenhum MyMenu com abas Social/Mapa/Configuracoes encontrado na cena.");
    }

    /// <summary>Retorna true quando encontrou ao menos um MyMenu.</summary>
    private static bool Instalar()
    {
        MyMenu[] menus = FindObjectsByType<MyMenu>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        if (menus.Length == 0) return false;

        for (int m = 0; m < menus.Length; m++)
            InstalarNoMenu(menus[m]);
        return true;
    }

    /// <summary>Adiciona os paineis Social/Mapa/Configuracoes nas abas do menu. Retorna quantos componentes foram adicionados.</summary>
    public static int InstalarNoMenu(MyMenu menu)
    {
        if (menu == null) return 0;
        MyMenu.AbaMenuDados[] abas = menu.ObterAbas();
        if (abas == null) return 0;

        int adicionados = 0;
        for (int i = 0; i < abas.Length; i++)
        {
            MyMenu.AbaMenuDados aba = abas[i];
            if (aba == null || aba.painel == null) continue;

            string chave = ConstrutorUIMenu.Normalizar(MontarChave(aba));
            if (ContemAlgum(chave, "social", "amigo", "friend", "guild"))
                adicionados += Garantir<PainelSocialUI>(aba.painel, "Social");
            else if (ContemAlgum(chave, "mapa", "map"))
                adicionados += Garantir<PainelMapaUI>(aba.painel, "Mapa");
            else if (ContemAlgum(chave, "config", "opcoes", "opcao", "setting", "option"))
                adicionados += Garantir<PainelConfiguracoesUI>(aba.painel, "Configuracoes");
        }
        return adicionados;
    }

    private static int Garantir<T>(GameObject painel, string nome) where T : PainelMenuBase
    {
        if (painel.GetComponent<T>() != null) return 0;
        painel.AddComponent<T>();
        Debug.Log("[PaineisMenu] Painel '" + nome + "' instalado em '" + painel.name + "'.");
        return 1;
    }

    private static string MontarChave(MyMenu.AbaMenuDados aba)
    {
        StringBuilder sb = new StringBuilder();
        sb.Append(aba.painel.name).Append(' ');
        if (aba.botao != null)
        {
            sb.Append(aba.botao.name).Append(' ');
            TMP_Text[] textos = aba.botao.GetComponentsInChildren<TMP_Text>(true);
            for (int i = 0; i < textos.Length; i++)
                if (textos[i] != null) sb.Append(textos[i].text).Append(' ');
        }
        return sb.ToString();
    }

    private static bool ContemAlgum(string texto, params string[] termos)
    {
        for (int i = 0; i < termos.Length; i++)
            if (texto.Contains(termos[i])) return true;
        return false;
    }
}
