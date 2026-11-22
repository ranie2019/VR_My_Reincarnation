using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>
/// Abas do inventario VR: Geral, Equipamentos, Consumiveis, Missao e Materiais.
/// Funciona sobre o InventarioScrollVR: a aba Geral mostra tudo; as demais mostram apenas os itens da
/// categoria (de cima para baixo) seguidos dos slots vazios. A interface e criada por codigo, acima da grade.
/// Adicionado automaticamente a todo InventarioScrollVR da cena.
/// </summary>
[DisallowMultipleComponent]
public class InventarioAbasVR : MonoBehaviour
{
    [SerializeField] private InventarioScrollVR scroll;
    [SerializeField] private InventarioVR inventario;
    [SerializeField] private string[] nomesItensMissao = { "Madeira" };
    [SerializeField, Min(0.1f)] private float intervaloVerificacao = 0.3f;

    private static readonly CategoriaInventario[] Abas =
    {
        CategoriaInventario.Geral, CategoriaInventario.Equipamentos, CategoriaInventario.Consumiveis,
        CategoriaInventario.Missao, CategoriaInventario.Materiais
    };

    private const float LarguraPx = 700f;
    private const float AlturaPx = 90f;

    private GameObject raizUI;
    private Canvas canvas;
    private Button[] botoes;
    private int abaAtual;
    private bool estavaAberto;
    private float proximaVerificacao;
    private int assinatura;
    private readonly List<SlotInventario> listaTemp = new List<SlotInventario>();
    private readonly List<SlotInventario> vaziosTemp = new List<SlotInventario>();
    private readonly Dictionary<int, CategoriaInventario> cache = new Dictionary<int, CategoriaInventario>();

    public int AbaAtual => abaAtual;

    // Auto-instalacao desativada: as abas agora sao botoes/paineis da cena (AbasInventarioPaineis).
    // Chame manualmente se quiser a barra de abas gerada por codigo sobre um unico estoque.
    public static void InstalarNasCenas()
    {
        InventarioScrollVR[] todos = FindObjectsByType<InventarioScrollVR>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < todos.Length; i++)
            if (todos[i] != null && todos[i].GetComponent<InventarioAbasVR>() == null)
                todos[i].gameObject.AddComponent<InventarioAbasVR>();
    }

    private void Awake()
    {
        if (scroll == null) scroll = GetComponent<InventarioScrollVR>();
        if (scroll == null) scroll = GetComponentInParent<InventarioScrollVR>(true);
        if (inventario == null) inventario = GetComponentInParent<InventarioVR>(true);
    }

    private void OnDestroy()
    {
        if (raizUI != null) Destroy(raizUI);
    }

    private bool InventarioAberto()
    {
        if (inventario != null) return inventario.EstaAberto();
        return isActiveAndEnabled && gameObject.activeInHierarchy;
    }

    private void Update()
    {
        if (scroll == null) return;

        bool aberto = InventarioAberto();
        if (aberto != estavaAberto)
        {
            estavaAberto = aberto;
            if (aberto)
            {
                GarantirUI();
                raizUI.SetActive(true);
                // Ao abrir, sempre comeca na aba Geral.
                SelecionarAba(0);
            }
            else
            {
                if (raizUI != null) raizUI.SetActive(false);
                abaAtual = 0;
                scroll.DefinirListaExibicao(null, true);
            }
        }

        if (!aberto || abaAtual == 0 || Time.unscaledTime < proximaVerificacao) return;
        proximaVerificacao = Time.unscaledTime + intervaloVerificacao;

        // Itens colocados/retirados mudam a lista da aba: reorganiza mantendo a rolagem.
        int nova = CalcularAssinatura();
        if (nova != assinatura)
            Reconstruir(false);
    }

    private void LateUpdate()
    {
        if (raizUI != null && raizUI.activeSelf && estavaAberto)
            PosicionarUI();
    }

    public void SelecionarAba(int indice)
    {
        abaAtual = Mathf.Clamp(indice, 0, Abas.Length - 1);
        if (botoes != null) ConstrutorUIMenu.PintarAbas(botoes, abaAtual);
        Reconstruir(true);
    }

    private void Reconstruir(bool voltarAoTopo)
    {
        if (scroll == null) return;

        if (abaAtual == 0)
        {
            scroll.DefinirListaExibicao(null, voltarAoTopo);
            return;
        }

        CategoriaInventario alvo = Abas[abaAtual];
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

    private CategoriaInventario CategoriaDoSlot(SlotInventario slot)
    {
        var item = slot.ObterItemRepresentanteParaSave();
        if (item == null) return CategoriaInventario.Materiais;
        int id = item.GetInstanceID();
        if (!cache.TryGetValue(id, out CategoriaInventario cat))
        {
            cat = CategoriaInventarioUtil.Classificar(item.gameObject, nomesItensMissao);
            cache[id] = cat;
        }
        return cat;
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

    // ------------------------------------------------------------------
    // Interface
    // ------------------------------------------------------------------

    private void GarantirUI()
    {
        if (raizUI != null) return;

        raizUI = new GameObject("Abas Inventario", typeof(RectTransform));
        raizUI.layer = LayerMask.NameToLayer("UI");
        canvas = raizUI.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        raizUI.AddComponent<GraphicRaycaster>();
        raizUI.AddComponent<TrackedDeviceGraphicRaycaster>();

        RectTransform rt = (RectTransform)raizUI.transform;
        rt.sizeDelta = new Vector2(LarguraPx, AlturaPx);

        Image fundo = ConstrutorUIMenu.CriarImagem("Fundo", rt, ConstrutorUIMenu.FundoPainel);
        ConstrutorUIMenu.Esticar(fundo.rectTransform);
        fundo.raycastTarget = false;

        string[] rotulos = new string[Abas.Length];
        for (int i = 0; i < Abas.Length; i++) rotulos[i] = CategoriaInventarioUtil.Rotulo(Abas[i]);

        botoes = ConstrutorUIMenu.CriarAbas("Barra", rt, rotulos, SelecionarAba, 26f);
        RectTransform barra = (RectTransform)botoes[0].transform.parent;
        ConstrutorUIMenu.Esticar(barra, 8f);
        ConstrutorUIMenu.PintarAbas(botoes, abaAtual);
        SetLayerRecursivo(raizUI.transform, raizUI.layer);
    }

    private static void SetLayerRecursivo(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        for (int i = 0; i < t.childCount; i++) SetLayerRecursivo(t.GetChild(i), layer);
    }

    // Coloca a barra acima da primeira linha da grade, virada para o jogador.
    private void PosicionarUI()
    {
        int cols = scroll.Colunas;
        if (!scroll.ObterPosicaoVisivelMundo(0, out Vector3 p0)) return;

        Vector3 direita = Vector3.right, baixo = Vector3.down;
        float passoX = 0.1f, passoY = 0.1f;
        if (cols > 1 && scroll.ObterPosicaoVisivelMundo(1, out Vector3 p1))
        {
            Vector3 d = p1 - p0;
            if (d.sqrMagnitude > 1e-8f) { passoX = d.magnitude; direita = d / passoX; }
        }
        if (scroll.ObterPosicaoVisivelMundo(cols, out Vector3 pc))
        {
            Vector3 d = pc - p0;
            if (d.sqrMagnitude > 1e-8f) { passoY = d.magnitude; baixo = d / passoY; }
        }

        Vector3 cima = -baixo;
        Vector3 centroLinha = p0 + direita * (passoX * (cols - 1) * 0.5f);
        Vector3 centro = centroLinha + cima * (passoY * 1.05f);

        Vector3 normal = Vector3.Cross(direita, cima).normalized;
        Camera cam = Camera.main;
        if (cam != null && Vector3.Dot(normal, cam.transform.position - centro) < 0f) normal = -normal;

        // Canvas de mundo e visto pelo lado -forward: forward aponta para longe do jogador.
        Transform t = raizUI.transform;
        t.rotation = Quaternion.LookRotation(-normal, cima);
        t.position = centro + normal * 0.004f;
        float largura = Mathf.Max(passoX * cols, 0.2f);
        float escala = largura / LarguraPx;
        t.localScale = new Vector3(escala, escala, escala);
        if (canvas != null && cam != null && canvas.worldCamera == null) canvas.worldCamera = cam;
    }
}
