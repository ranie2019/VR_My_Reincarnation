using System;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Ajudantes para montar interface uGUI/TextMeshPro por codigo.
/// Usado pelos paineis Social, Mapa e Configuracoes do menu VR.
/// </summary>
internal static class ConstrutorUIMenu
{
    public static readonly Color FundoPainel = new Color(0.06f, 0.06f, 0.08f, 1f);
    public static readonly Color FundoCartao = new Color(0.13f, 0.13f, 0.17f, 1f);
    public static readonly Color FundoCartaoClaro = new Color(0.18f, 0.18f, 0.23f, 1f);
    public static readonly Color Destaque = new Color(0.86f, 0.68f, 0.24f, 1f);
    public static readonly Color CorBotao = new Color(0.22f, 0.22f, 0.29f, 1f);
    public static readonly Color CorBotaoAtivo = new Color(0.55f, 0.43f, 0.12f, 1f);
    public static readonly Color TextoNormal = new Color(0.93f, 0.93f, 0.93f, 1f);
    public static readonly Color TextoSuave = new Color(0.62f, 0.62f, 0.68f, 1f);
    public static readonly Color Online = new Color(0.30f, 0.80f, 0.40f, 1f);
    public static readonly Color Offline = new Color(0.45f, 0.45f, 0.50f, 1f);
    public static readonly Color Aviso = new Color(0.95f, 0.65f, 0.15f, 1f);

    private static Sprite spriteCirculo;
    private static Sprite spriteSeta;

    // ------------------------------------------------------------------
    // Basicos
    // ------------------------------------------------------------------

    public static RectTransform CriarRetangulo(string nome, Transform pai)
    {
        GameObject go = new GameObject(nome, typeof(RectTransform));
        RectTransform rt = (RectTransform)go.transform;
        rt.SetParent(pai, false);
        return rt;
    }

    public static void Esticar(RectTransform rt, float margem = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(margem, margem);
        rt.offsetMax = new Vector2(-margem, -margem);
    }

    public static Image CriarImagem(string nome, Transform pai, Color cor)
    {
        RectTransform rt = CriarRetangulo(nome, pai);
        Image img = rt.gameObject.AddComponent<Image>();
        img.color = cor;
        return img;
    }

    public static TextMeshProUGUI CriarTexto(string nome, Transform pai, string texto, float tamanho, Color cor,
        TextAlignmentOptions alinhamento = TextAlignmentOptions.Left, FontStyles estilo = FontStyles.Normal)
    {
        RectTransform rt = CriarRetangulo(nome, pai);
        TextMeshProUGUI t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        t.text = texto;
        t.fontSize = tamanho;
        t.color = cor;
        t.alignment = alinhamento;
        t.fontStyle = estilo;
        t.raycastTarget = false;
        return t;
    }

    public static LayoutElement DefinirLayout(GameObject go, float larguraPref = -1f, float alturaPref = -1f,
        float flexLargura = -1f, float flexAltura = -1f)
    {
        LayoutElement le = go.GetComponent<LayoutElement>();
        if (le == null) le = go.AddComponent<LayoutElement>();
        if (larguraPref >= 0f) le.preferredWidth = larguraPref;
        if (alturaPref >= 0f) le.preferredHeight = alturaPref;
        if (flexLargura >= 0f) le.flexibleWidth = flexLargura;
        if (flexAltura >= 0f) le.flexibleHeight = flexAltura;
        return le;
    }

    public static RectTransform CriarGrupoVertical(string nome, Transform pai, float espaco = 8f, float margem = 0f)
    {
        RectTransform rt = CriarRetangulo(nome, pai);
        VerticalLayoutGroup g = rt.gameObject.AddComponent<VerticalLayoutGroup>();
        g.spacing = espaco;
        g.padding = new RectOffset((int)margem, (int)margem, (int)margem, (int)margem);
        g.childControlWidth = true;
        g.childControlHeight = true;
        g.childForceExpandWidth = true;
        g.childForceExpandHeight = false;
        return rt;
    }

    public static RectTransform CriarGrupoHorizontal(string nome, Transform pai, float espaco = 8f, float margem = 0f)
    {
        RectTransform rt = CriarRetangulo(nome, pai);
        HorizontalLayoutGroup g = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
        g.spacing = espaco;
        g.padding = new RectOffset((int)margem, (int)margem, (int)margem, (int)margem);
        g.childControlWidth = true;
        g.childControlHeight = true;
        g.childForceExpandWidth = false;
        g.childForceExpandHeight = true;
        return rt;
    }

    // ------------------------------------------------------------------
    // Controles
    // ------------------------------------------------------------------

    public static Button CriarBotao(string nome, Transform pai, string rotulo, float tamanho, UnityAction acao, Color? cor = null)
    {
        Image img = CriarImagem(nome, pai, cor ?? CorBotao);
        Button botao = img.gameObject.AddComponent<Button>();
        botao.targetGraphic = img;

        ColorBlock c = botao.colors;
        c.normalColor = Color.white;
        c.highlightedColor = new Color(1f, 0.93f, 0.65f, 1f);
        c.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
        c.selectedColor = Color.white;
        c.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.6f);
        botao.colors = c;

        if (acao != null) botao.onClick.AddListener(acao);

        TextMeshProUGUI txt = CriarTexto("Rotulo", img.transform, rotulo, tamanho, TextoNormal,
            TextAlignmentOptions.Center, FontStyles.Bold);
        Esticar(txt.rectTransform, 6f);
        return botao;
    }

    public static void DefinirRotuloBotao(Button botao, string rotulo)
    {
        if (botao == null) return;
        TextMeshProUGUI t = botao.GetComponentInChildren<TextMeshProUGUI>(true);
        if (t != null) t.text = rotulo;
    }

    /// <summary>Botao liga/desliga. Retorna o botao; o estado fica guardado em closure.</summary>
    public static Button CriarBotaoAlternar(string nome, Transform pai, bool valorInicial, Action<bool> aoMudar,
        float tamanho = 30f, string textoLigado = "LIGADO", string textoDesligado = "DESLIGADO")
    {
        bool valor = valorInicial;
        Button botao = null;
        Action atualizar = () =>
        {
            DefinirRotuloBotao(botao, valor ? textoLigado : textoDesligado);
            Image img = botao.targetGraphic as Image;
            if (img != null) img.color = valor ? CorBotaoAtivo : CorBotao;
        };
        botao = CriarBotao(nome, pai, valor ? textoLigado : textoDesligado, tamanho, () =>
        {
            valor = !valor;
            atualizar();
            if (aoMudar != null) aoMudar(valor);
        });
        atualizar();
        return botao;
    }

    /// <summary>Seletor "&lt; valor &gt;" para escolher entre opcoes.</summary>
    public static RectTransform CriarSeletor(string nome, Transform pai, string[] opcoes, int indiceInicial,
        Action<int> aoMudar, float tamanho = 30f)
    {
        RectTransform raiz = CriarGrupoHorizontal(nome, pai, 8f, 0f);
        int indice = Mathf.Clamp(indiceInicial, 0, Mathf.Max(0, opcoes.Length - 1));
        TextMeshProUGUI valor = null;

        Button anterior = CriarBotao("Anterior", raiz, "<", tamanho, () =>
        {
            indice = (indice - 1 + opcoes.Length) % opcoes.Length;
            valor.text = opcoes[indice];
            if (aoMudar != null) aoMudar(indice);
        });
        DefinirLayout(anterior.gameObject, larguraPref: 70f);

        Image caixa = CriarImagem("Valor", raiz, FundoCartaoClaro);
        DefinirLayout(caixa.gameObject, flexLargura: 1f);
        valor = CriarTexto("Texto", caixa.transform, opcoes[indice], tamanho, TextoNormal, TextAlignmentOptions.Center);
        Esticar(valor.rectTransform, 6f);

        Button proximo = CriarBotao("Proximo", raiz, ">", tamanho, () =>
        {
            indice = (indice + 1) % opcoes.Length;
            valor.text = opcoes[indice];
            if (aoMudar != null) aoMudar(indice);
        });
        DefinirLayout(proximo.gameObject, larguraPref: 70f);
        return raiz;
    }

    public static Slider CriarSlider(string nome, Transform pai, float minimo, float maximo, float valor,
        UnityAction<float> aoMudar)
    {
        RectTransform raiz = CriarRetangulo(nome, pai);
        Slider slider = raiz.gameObject.AddComponent<Slider>();

        Image fundo = CriarImagem("Fundo", raiz, FundoCartaoClaro);
        fundo.rectTransform.anchorMin = new Vector2(0f, 0.3f);
        fundo.rectTransform.anchorMax = new Vector2(1f, 0.7f);
        fundo.rectTransform.offsetMin = Vector2.zero;
        fundo.rectTransform.offsetMax = Vector2.zero;

        RectTransform areaPreench = CriarRetangulo("Area Preenchimento", raiz);
        areaPreench.anchorMin = new Vector2(0f, 0.3f);
        areaPreench.anchorMax = new Vector2(1f, 0.7f);
        areaPreench.offsetMin = new Vector2(10f, 0f);
        areaPreench.offsetMax = new Vector2(-10f, 0f);
        Image preench = CriarImagem("Preenchimento", areaPreench, Destaque);
        preench.rectTransform.sizeDelta = new Vector2(10f, 0f);

        RectTransform areaAlca = CriarRetangulo("Area Alca", raiz);
        areaAlca.anchorMin = Vector2.zero;
        areaAlca.anchorMax = Vector2.one;
        areaAlca.offsetMin = new Vector2(16f, 0f);
        areaAlca.offsetMax = new Vector2(-16f, 0f);
        Image alca = CriarImagem("Alca", areaAlca, Color.white);
        alca.rectTransform.sizeDelta = new Vector2(32f, 0f);
        alca.sprite = ObterSpriteCirculo();

        slider.fillRect = preench.rectTransform;
        slider.handleRect = alca.rectTransform;
        slider.targetGraphic = alca;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = minimo;
        slider.maxValue = maximo;
        slider.wholeNumbers = false;
        slider.value = Mathf.Clamp(valor, minimo, maximo);
        if (aoMudar != null) slider.onValueChanged.AddListener(aoMudar);
        return slider;
    }

    /// <summary>
    /// Lista com rolagem (arrastar ou botoes ^ v). O conteudo e um grupo vertical.
    /// Dê ao retorno um LayoutElement com flexibleHeight para ocupar o espaco.
    /// </summary>
    public static RectTransform CriarListaRolavel(string nome, Transform pai, out RectTransform conteudo, float espaco = 8f)
    {
        RectTransform raiz = CriarGrupoHorizontal(nome, pai, 8f, 0f);

        Image viewport = CriarImagem("Viewport", raiz, new Color(0f, 0f, 0f, 0.25f));
        DefinirLayout(viewport.gameObject, flexLargura: 1f);
        viewport.gameObject.AddComponent<RectMask2D>();

        conteudo = CriarGrupoVertical("Conteudo", viewport.transform, espaco, 8f);
        conteudo.anchorMin = new Vector2(0f, 1f);
        conteudo.anchorMax = new Vector2(1f, 1f);
        conteudo.pivot = new Vector2(0.5f, 1f);
        conteudo.sizeDelta = Vector2.zero;
        conteudo.anchoredPosition = Vector2.zero;
        ContentSizeFitter fit = conteudo.gameObject.AddComponent<ContentSizeFitter>();
        fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport.rectTransform;
        scroll.content = conteudo;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 30f;

        RectTransform coluna = CriarGrupoVertical("Botoes Rolagem", raiz, 8f, 0f);
        DefinirLayout(coluna.gameObject, larguraPref: 70f);
        Button sobe = CriarBotao("Sobe", coluna, "^", 36f, () => Rolar(scroll, 0.25f));
        DefinirLayout(sobe.gameObject, alturaPref: 70f);
        Button desce = CriarBotao("Desce", coluna, "v", 36f, () => Rolar(scroll, -0.25f));
        DefinirLayout(desce.gameObject, alturaPref: 70f);
        return raiz;
    }

    private static void Rolar(ScrollRect scroll, float delta)
    {
        if (scroll == null) return;
        scroll.verticalNormalizedPosition = Mathf.Clamp01(scroll.verticalNormalizedPosition + delta);
    }

    public static TMP_InputField CriarCampoTexto(string nome, Transform pai, string textoPlaceholder, float tamanho)
    {
        Image fundo = CriarImagem(nome, pai, FundoCartaoClaro);
        // Desativado enquanto monta para evitar OnEnable com referencias vazias.
        fundo.gameObject.SetActive(false);

        RectTransform area = CriarRetangulo("Area Texto", fundo.transform);
        Esticar(area, 10f);
        area.gameObject.AddComponent<RectMask2D>();

        TextMeshProUGUI placeholder = CriarTexto("Placeholder", area, textoPlaceholder, tamanho, TextoSuave,
            TextAlignmentOptions.Left, FontStyles.Italic);
        Esticar(placeholder.rectTransform);
        TextMeshProUGUI texto = CriarTexto("Texto", area, "", tamanho, TextoNormal);
        Esticar(texto.rectTransform);

        TMP_InputField campo = fundo.gameObject.AddComponent<TMP_InputField>();
        campo.textViewport = area;
        campo.textComponent = texto;
        campo.placeholder = placeholder;
        campo.targetGraphic = fundo;
        campo.lineType = TMP_InputField.LineType.SingleLine;
        campo.characterLimit = 120;
        fundo.gameObject.SetActive(true);
        return campo;
    }

    /// <summary>Linha de abas. O chamador pinta com PintarAbas.</summary>
    public static Button[] CriarAbas(string nome, Transform pai, string[] rotulos, Action<int> aoSelecionar, float tamanho = 30f)
    {
        RectTransform raiz = CriarGrupoHorizontal(nome, pai, 8f, 0f);
        Button[] botoes = new Button[rotulos.Length];
        for (int i = 0; i < rotulos.Length; i++)
        {
            int indice = i;
            botoes[i] = CriarBotao("Aba " + rotulos[i], raiz, rotulos[i], tamanho, () => aoSelecionar(indice));
            DefinirLayout(botoes[i].gameObject, flexLargura: 1f);
        }
        return botoes;
    }

    public static void PintarAbas(Button[] botoes, int ativo)
    {
        for (int i = 0; i < botoes.Length; i++)
        {
            if (botoes[i] == null) continue;
            Image img = botoes[i].targetGraphic as Image;
            if (img != null) img.color = i == ativo ? CorBotaoAtivo : CorBotao;
        }
    }

    // ------------------------------------------------------------------
    // Sprites procedurais (sem depender de assets)
    // ------------------------------------------------------------------

    public static Sprite ObterSpriteCirculo()
    {
        if (spriteCirculo != null) return spriteCirculo;
        const int n = 64;
        Texture2D tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        float r = n * 0.5f - 1f;
        Color[] px = new Color[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f));
                px[y * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(r - d + 0.5f));
            }
        }
        tex.SetPixels(px);
        tex.Apply(false, true);
        spriteCirculo = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        return spriteCirculo;
    }

    /// <summary>Seta apontando para cima (+Y), usada como marcador do jogador.</summary>
    public static Sprite ObterSpriteSeta()
    {
        if (spriteSeta != null) return spriteSeta;
        const int n = 64;
        Texture2D tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color[] px = new Color[n * n];
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                // Triangulo com ponta em cima e base com recorte.
                float fy = y / (float)(n - 1);               // 0 base .. 1 ponta
                float larg = (1f - fy) * 0.5f;               // meia largura permitida
                float fx = Mathf.Abs(x / (float)(n - 1) - 0.5f);
                bool dentro = fx <= larg && fy >= 0.05f;
                bool recorte = fy < 0.30f && fx < (0.30f - fy) * 0.9f;   // entalhe na base
                px[y * n + x] = dentro && !recorte ? Color.white : new Color(1f, 1f, 1f, 0f);
            }
        }
        tex.SetPixels(px);
        tex.Apply(false, true);
        spriteSeta = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        return spriteSeta;
    }

    // ------------------------------------------------------------------
    // Texto
    // ------------------------------------------------------------------

    public static string Normalizar(string texto)
    {
        if (string.IsNullOrEmpty(texto)) return string.Empty;
        string s = texto.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        StringBuilder sb = new StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }
        return sb.ToString();
    }
}
