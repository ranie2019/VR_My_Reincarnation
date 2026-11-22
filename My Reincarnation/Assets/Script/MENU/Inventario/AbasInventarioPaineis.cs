using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Abas do inventario (Geral / Equipamento / Consumo / Missao) sobre UM unico estoque de slots.
/// Os botoes sao filhos do "Button Inventario"; descobre tudo pelo nome, sem configurar no Inspector.
/// - Geral: todos os slots, nas posicoes originais.
/// - Demais abas: itens da categoria no topo (linha 1, 2, ...), depois os slots vazios; o resto fica escondido.
/// - Ao abrir o inventario no menu, comeca sempre no Geral.
/// - A categoria vem do campo "Categoria no inventario" do ItemInventarioDados (ou deteccao automatica).
/// </summary>
[DisallowMultipleComponent]
public class AbasInventarioPaineis : MonoBehaviour
{
    private class Aba
    {
        public Button botao;
        public CategoriaInventario categoria;
        public Image fundo;
        public Color corOriginal = Color.white;
    }

    private static AbasInventarioPaineis instancia;

    private readonly List<Aba> abas = new List<Aba>();
    private readonly List<SlotInventario> listaTemp = new List<SlotInventario>();
    private readonly List<SlotInventario> vaziosTemp = new List<SlotInventario>();
    private MyMenu menu;
    private Transform raizInventario;
    private InventarioScrollVR scroll;
    private int atual = -1;
    private bool conectado;
    private bool inventarioAberto;
    private float proximaVerificacao;
    private int assinatura;
    private const float IntervaloVerificacao = 0.3f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reiniciar()
    {
        instancia = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Iniciar()
    {
        if (instancia != null) return;
        GameObject go = new GameObject("AbasInventarioPaineis");
        DontDestroyOnLoad(go);
        instancia = go.AddComponent<AbasInventarioPaineis>();
    }

    private void Start()
    {
        StartCoroutine(Conectar());
    }

    private void OnDestroy()
    {
        if (menu != null) menu.AbaAlterada -= AoAbaAlterada;
        FiltroCategoriaInventario.Ativa = CategoriaInventario.Geral;
    }

    private IEnumerator Conectar()
    {
        for (int tentativa = 0; tentativa < 40 && !conectado; tentativa++)
        {
            if (TentarConectar()) yield break;
            yield return new WaitForSeconds(0.5f);
        }
    }

    private static bool CategoriaDoNome(string nome, out CategoriaInventario categoria)
    {
        string n = ConstrutorUIMenu.Normalizar(nome);
        categoria = CategoriaInventario.Geral;
        if (n.Contains("geral")) return true;
        if (n.Contains("equip")) { categoria = CategoriaInventario.Equipamentos; return true; }
        if (n.Contains("consum")) { categoria = CategoriaInventario.Consumiveis; return true; }
        if (n.Contains("miss")) { categoria = CategoriaInventario.Missao; return true; }
        if (n.Contains("material")) { categoria = CategoriaInventario.Materiais; return true; }
        return false;
    }

    private bool TentarConectar()
    {
        menu = FindFirstObjectByType<MyMenu>(FindObjectsInactive.Include);
        if (menu == null) return false;

        MyMenu.AbaMenuDados[] lista = menu.ObterAbas();
        if (lista == null) return false;

        raizInventario = null;
        for (int i = 0; i < lista.Length; i++)
        {
            MyMenu.AbaMenuDados a = lista[i];
            if (a == null || a.botao == null) continue;
            if (ConstrutorUIMenu.Normalizar(a.botao.name).Contains("inventario"))
            {
                raizInventario = a.botao.transform;
                break;
            }
        }
        if (raizInventario == null) return false;

        scroll = raizInventario.GetComponentInChildren<InventarioScrollVR>(true);
        if (scroll == null) return false;

        abas.Clear();
        for (int i = 0; i < raizInventario.childCount; i++)
        {
            Transform filho = raizInventario.GetChild(i);
            Button botao = filho.GetComponent<Button>();
            if (botao == null || !CategoriaDoNome(filho.name, out CategoriaInventario cat)) continue;

            Aba aba = new Aba { botao = botao, categoria = cat, fundo = botao.targetGraphic as Image };
            if (aba.fundo != null) aba.corOriginal = aba.fundo.color;
            abas.Add(aba);
        }
        if (abas.Count == 0) return false;

        for (int i = 0; i < abas.Count; i++)
        {
            int indice = i;
            abas[i].botao.onClick.AddListener(() => Selecionar(indice));
        }

        menu.AbaAlterada += AoAbaAlterada;
        conectado = true;
        FiltroCategoriaInventario.Ativa = CategoriaInventario.Geral;

        // Estado inicial: os botoes das abas so existem com o inventario aberto.
        MyMenu.AbaMenuDados[] todas = menu.ObterAbas();
        int ativa = menu.AbaAtiva;
        inventarioAberto = ativa >= 0 && todas != null && ativa < todas.Length &&
                           todas[ativa] != null && todas[ativa].botao != null &&
                           todas[ativa].botao.transform == raizInventario;
        if (inventarioAberto)
            Selecionar(IndiceDaCategoria(CategoriaInventario.Geral), true);
        else
            EsconderBotoesDasAbas();
        return true;
    }

    private void AoAbaAlterada(MyMenu.AbaMenuDados aba, bool aberta)
    {
        if (aba == null || aba.botao == null || aba.botao.transform != raizInventario) return;

        inventarioAberto = aberta;
        if (aberta)
        {
            for (int i = 0; i < abas.Count; i++)
                if (abas[i].botao != null) abas[i].botao.gameObject.SetActive(true);
            Selecionar(IndiceDaCategoria(CategoriaInventario.Geral), true);
        }
        else
        {
            FiltroCategoriaInventario.Ativa = CategoriaInventario.Geral;
            EsconderBotoesDasAbas();
            if (scroll != null) scroll.DefinirListaExibicao(null, true);
            atual = -1;
        }
    }

    private void EsconderBotoesDasAbas()
    {
        for (int i = 0; i < abas.Count; i++)
            if (abas[i].botao != null && abas[i].botao.gameObject.activeSelf)
                abas[i].botao.gameObject.SetActive(false);
    }

    private int IndiceDaCategoria(CategoriaInventario cat)
    {
        for (int i = 0; i < abas.Count; i++)
            if (abas[i].categoria == cat) return i;
        return 0;
    }

    private void Selecionar(int indice)
    {
        Selecionar(indice, true);
    }

    private void Selecionar(int indice, bool voltarAoTopo)
    {
        if (indice < 0 || indice >= abas.Count || scroll == null) return;

        atual = indice;
        FiltroCategoriaInventario.Ativa = abas[indice].categoria;

        for (int i = 0; i < abas.Count; i++)
        {
            Aba a = abas[i];
            if (a.fundo == null) continue;
            a.fundo.color = i == indice ? a.corOriginal : a.corOriginal * 0.65f;
        }

        Reconstruir(voltarAoTopo);
    }

    private void Reconstruir(bool voltarAoTopo)
    {
        if (scroll == null || atual < 0) return;

        CategoriaInventario alvo = abas[atual].categoria;
        if (alvo == CategoriaInventario.Geral)
        {
            scroll.DefinirListaExibicao(null, voltarAoTopo);
            return;
        }

        listaTemp.Clear();
        vaziosTemp.Clear();
        SlotInventario[] slots = scroll.Slots;
        if (slots != null)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                SlotInventario slot = slots[i];
                if (slot == null) continue;
                if (!slot.PossuiItem()) vaziosTemp.Add(slot);
                else if (CategoriaDoSlot(slot) == alvo) listaTemp.Add(slot);
            }
        }
        listaTemp.AddRange(vaziosTemp);
        assinatura = CalcularAssinatura();
        scroll.DefinirListaExibicao(new List<SlotInventario>(listaTemp), voltarAoTopo);
    }

    private static CategoriaInventario CategoriaDoSlot(SlotInventario slot)
    {
        var item = slot.ObterItemRepresentanteParaSave();
        return item == null ? CategoriaInventario.Materiais : FiltroCategoriaInventario.CategoriaDe(item);
    }

    private int CalcularAssinatura()
    {
        int h = 17;
        SlotInventario[] slots = scroll.Slots;
        if (slots == null) return h;
        for (int i = 0; i < slots.Length; i++)
        {
            SlotInventario slot = slots[i];
            int v = 0;
            if (slot != null && slot.PossuiItem()) v = 1 + (int)CategoriaDoSlot(slot);
            h = h * 31 + v;
        }
        return h;
    }

    private void Update()
    {
        if (!conectado) return;

        // Protecao: com o inventario fechado, os botoes das abas nunca ficam visiveis.
        if (!inventarioAberto)
        {
            EsconderBotoesDasAbas();
            return;
        }

        if (atual < 0 || scroll == null) return;
        if (abas[atual].categoria == CategoriaInventario.Geral) return;
        if (Time.unscaledTime < proximaVerificacao) return;
        proximaVerificacao = Time.unscaledTime + IntervaloVerificacao;

        // Item colocado/retirado: reorganiza a aba mantendo a rolagem.
        if (CalcularAssinatura() != assinatura)
            Reconstruir(false);
    }
}
