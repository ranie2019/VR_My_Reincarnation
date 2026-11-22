using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Painel de Configuracoes do menu VR (conforto, controles, audio, graficos e jogo).
/// Monta a interface por codigo e salva em JSON (ConfiguracoesJogo).
/// </summary>
[ExecuteAlways]
public class PainelConfiguracoesUI : PainelMenuBase
{
    private static readonly string[] NomesCategorias = { "Conforto", "Controles", "Áudio", "Gráficos", "Jogo" };
    private static readonly int[] Angulos = { 15, 30, 45, 60, 90 };
    private static readonly int[] Taxas = { 72, 90, 120 };

    private RectTransform[] paginas;
    private Button[] botoesCategoria;
    private int categoriaAtiva;
    private TextMeshProUGUI textoFps;
    private TextMeshProUGUI textoStatus;
    private float proximoFps;

    protected override void ConstruirConteudo(RectTransform area)
    {
        ConfiguracoesJogo.Carregar();
        DadosConfiguracoes d = ConfiguracoesJogo.Atual;

        RectTransform raiz = ConstrutorUIMenu.CriarGrupoVertical("Raiz", area, 12f, 20f);
        ConstrutorUIMenu.Esticar(raiz);

        // Cabecalho
        RectTransform cab = ConstrutorUIMenu.CriarGrupoHorizontal("Cabecalho", raiz, 10f, 0f);
        ConstrutorUIMenu.DefinirLayout(cab.gameObject, alturaPref: 60f);
        TextMeshProUGUI titulo = ConstrutorUIMenu.CriarTexto("Titulo", cab, "CONFIGURAÇÕES", 44f,
            ConstrutorUIMenu.Destaque, TextAlignmentOptions.Left, FontStyles.Bold);
        ConstrutorUIMenu.DefinirLayout(titulo.gameObject, flexLargura: 1f);
        textoFps = ConstrutorUIMenu.CriarTexto("Fps", cab, "FPS: --", 28f, ConstrutorUIMenu.TextoSuave, TextAlignmentOptions.Right);
        ConstrutorUIMenu.DefinirLayout(textoFps.gameObject, larguraPref: 240f);

        // Corpo: categorias + pagina
        RectTransform corpo = ConstrutorUIMenu.CriarGrupoHorizontal("Corpo", raiz, 16f, 0f);
        ConstrutorUIMenu.DefinirLayout(corpo.gameObject, flexAltura: 1f);

        RectTransform lateral = ConstrutorUIMenu.CriarGrupoVertical("Categorias", corpo, 10f, 0f);
        ConstrutorUIMenu.DefinirLayout(lateral.gameObject, larguraPref: 240f);
        botoesCategoria = new Button[NomesCategorias.Length];
        for (int i = 0; i < NomesCategorias.Length; i++)
        {
            int indice = i;
            botoesCategoria[i] = ConstrutorUIMenu.CriarBotao("Cat " + NomesCategorias[i], lateral,
                NomesCategorias[i], 30f, () => MostrarCategoria(indice));
            ConstrutorUIMenu.DefinirLayout(botoesCategoria[i].gameObject, alturaPref: 70f);
        }

        Image caixa = ConstrutorUIMenu.CriarImagem("Caixa", corpo, ConstrutorUIMenu.FundoCartao);
        ConstrutorUIMenu.DefinirLayout(caixa.gameObject, flexLargura: 1f);

        paginas = new RectTransform[NomesCategorias.Length];
        for (int i = 0; i < paginas.Length; i++)
        {
            paginas[i] = ConstrutorUIMenu.CriarGrupoVertical("Pagina " + NomesCategorias[i], caixa.transform, 14f, 20f);
            ConstrutorUIMenu.Esticar(paginas[i]);
            paginas[i].GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.UpperLeft;
        }

        ConstruirConforto(paginas[0], d);
        ConstruirControles(paginas[1], d);
        ConstruirAudio(paginas[2], d);
        ConstruirGraficos(paginas[3], d);
        ConstruirJogo(paginas[4], d);

        // Rodape
        RectTransform rodape = ConstrutorUIMenu.CriarGrupoHorizontal("Rodape", raiz, 12f, 0f);
        ConstrutorUIMenu.DefinirLayout(rodape.gameObject, alturaPref: 70f);
        textoStatus = ConstrutorUIMenu.CriarTexto("Status", rodape, "As alterações são aplicadas na hora.", 24f,
            ConstrutorUIMenu.TextoSuave, TextAlignmentOptions.Left);
        ConstrutorUIMenu.DefinirLayout(textoStatus.gameObject, flexLargura: 1f);

        Button restaurar = ConstrutorUIMenu.CriarBotao("Restaurar", rodape, "Restaurar padrões", 26f, RestaurarPadroes);
        ConstrutorUIMenu.DefinirLayout(restaurar.gameObject, larguraPref: 300f);
        Button salvar = ConstrutorUIMenu.CriarBotao("Salvar", rodape, "Salvar", 26f, () =>
        {
            ConfiguracoesJogo.Salvar();
            textoStatus.text = "Configurações salvas.";
        }, ConstrutorUIMenu.CorBotaoAtivo);
        ConstrutorUIMenu.DefinirLayout(salvar.gameObject, larguraPref: 200f);

        MostrarCategoria(Mathf.Clamp(categoriaAtiva, 0, paginas.Length - 1));
    }

    private void RestaurarPadroes()
    {
        ConfiguracoesJogo.RestaurarPadroes();
        Reconstruir();
        if (textoStatus != null) textoStatus.text = "Padrões restaurados.";
    }

    private void MostrarCategoria(int indice)
    {
        categoriaAtiva = indice;
        for (int i = 0; i < paginas.Length; i++)
            paginas[i].gameObject.SetActive(i == indice);
        ConstrutorUIMenu.PintarAbas(botoesCategoria, indice);
    }

    // ------------------------------------------------------------------
    // Categorias
    // ------------------------------------------------------------------

    private void ConstruirConforto(RectTransform pagina, DadosConfiguracoes d)
    {
        RectTransform l1 = Linha(pagina, "Tipo de giro");
        ConstrutorUIMenu.DefinirLayout(
            ConstrutorUIMenu.CriarSeletor("Giro", l1, new[] { "Por passos", "Contínuo" }, d.giroPorPassos ? 0 : 1, i =>
            {
                ConfiguracoesJogo.Atual.giroPorPassos = i == 0;
                ConfiguracoesJogo.AplicarConforto();
            }).gameObject, larguraPref: 460f);

        RectTransform l2 = Linha(pagina, "Ângulo do giro por passos");
        string[] nomesAngulos = new string[Angulos.Length];
        int idxAngulo = 0;
        for (int i = 0; i < Angulos.Length; i++)
        {
            nomesAngulos[i] = Angulos[i] + "°";
            if (Angulos[i] == d.anguloGiro) idxAngulo = i;
        }
        ConstrutorUIMenu.DefinirLayout(
            ConstrutorUIMenu.CriarSeletor("Angulo", l2, nomesAngulos, idxAngulo, i =>
            {
                ConfiguracoesJogo.Atual.anguloGiro = Angulos[i];
                ConfiguracoesJogo.AplicarConforto();
            }).gameObject, larguraPref: 460f);

        LinhaSlider(pagina, "Velocidade do giro contínuo", 30f, 180f, d.velocidadeGiro, v => v.ToString("0") + "°/s", v =>
        {
            ConfiguracoesJogo.Atual.velocidadeGiro = v;
            ConfiguracoesJogo.AplicarConforto();
        });

        RectTransform l4 = Linha(pagina, "Vinheta de conforto (reduz enjoo ao girar)");
        ConstrutorUIMenu.DefinirLayout(
            ConstrutorUIMenu.CriarBotaoAlternar("Vinheta", l4, d.vinhetaConforto, v =>
            {
                ConfiguracoesJogo.Atual.vinhetaConforto = v;
                ConfiguracoesJogo.AplicarConforto();
            }).gameObject, larguraPref: 460f);
    }

    private void ConstruirControles(RectTransform pagina, DadosConfiguracoes d)
    {
        RectTransform l1 = Linha(pagina, "Mão dominante");
        ConstrutorUIMenu.DefinirLayout(
            ConstrutorUIMenu.CriarSeletor("Mao", l1, new[] { "Direita", "Esquerda" }, d.maoDominanteDireita ? 0 : 1, i =>
            {
                ConfiguracoesJogo.Atual.maoDominanteDireita = i == 0;
            }).gameObject, larguraPref: 460f);

        TextMeshProUGUI nota = ConstrutorUIMenu.CriarTexto("Nota", pagina,
            "A mão dominante fica salva e será usada pelas armas e pelo menu numa próxima versão.", 24f,
            ConstrutorUIMenu.TextoSuave);
        ConstrutorUIMenu.DefinirLayout(nota.gameObject, alturaPref: 70f);
    }

    private void ConstruirAudio(RectTransform pagina, DadosConfiguracoes d)
    {
        LinhaSlider(pagina, "Volume geral", 0f, 1f, d.volumeGeral, Percentual, v =>
        {
            ConfiguracoesJogo.Atual.volumeGeral = v;
            ConfiguracoesJogo.AplicarAudio();
        });
        LinhaSlider(pagina, "Música", 0f, 1f, d.volumeMusica, Percentual, v => ConfiguracoesJogo.Atual.volumeMusica = v);
        LinhaSlider(pagina, "Efeitos", 0f, 1f, d.volumeEfeitos, Percentual, v => ConfiguracoesJogo.Atual.volumeEfeitos = v);
        LinhaSlider(pagina, "Voz", 0f, 1f, d.volumeVoz, Percentual, v => ConfiguracoesJogo.Atual.volumeVoz = v);

        TextMeshProUGUI nota = ConstrutorUIMenu.CriarTexto("Nota", pagina,
            "Por enquanto só o volume geral é aplicado; os demais ficam salvos para quando houver mixer de áudio.", 24f,
            ConstrutorUIMenu.TextoSuave);
        ConstrutorUIMenu.DefinirLayout(nota.gameObject, alturaPref: 70f);
    }

    private void ConstruirGraficos(RectTransform pagina, DadosConfiguracoes d)
    {
        string[] nomesTaxas = new string[Taxas.Length];
        int idxTaxa = 0;
        for (int i = 0; i < Taxas.Length; i++)
        {
            nomesTaxas[i] = Taxas[i] + " Hz";
            if (Taxas[i] == d.taxaAtualizacao) idxTaxa = i;
        }
        RectTransform l1 = Linha(pagina, "Taxa de atualização (Quest 2: 72 ou 90)");
        ConstrutorUIMenu.DefinirLayout(
            ConstrutorUIMenu.CriarSeletor("Taxa", l1, nomesTaxas, idxTaxa, i =>
            {
                ConfiguracoesJogo.Atual.taxaAtualizacao = Taxas[i];
                ConfiguracoesJogo.AplicarGraficos();
            }).gameObject, larguraPref: 460f);

        LinhaSlider(pagina, "Escala de renderização", 0.7f, 1.3f, d.escalaRender, v => v.ToString("0.00") + "x", v =>
        {
            ConfiguracoesJogo.Atual.escalaRender = v;
            ConfiguracoesJogo.AplicarGraficos();
        });

        RectTransform l3 = Linha(pagina, "Mostrar FPS");
        ConstrutorUIMenu.DefinirLayout(
            ConstrutorUIMenu.CriarBotaoAlternar("Fps", l3, d.mostrarFps, v =>
            {
                ConfiguracoesJogo.Atual.mostrarFps = v;
                ConfiguracoesJogo.AplicarFps();
            }).gameObject, larguraPref: 460f);

        TextMeshProUGUI nota = ConstrutorUIMenu.CriarTexto("Nota", pagina,
            "Taxas maiores e escala acima de 1.0 reduzem o desempenho. O contador de FPS acima fica sempre visível neste painel.", 24f,
            ConstrutorUIMenu.TextoSuave);
        ConstrutorUIMenu.DefinirLayout(nota.gameObject, alturaPref: 70f);
    }

    private void ConstruirJogo(RectTransform pagina, DadosConfiguracoes d)
    {
        RectTransform l1 = Linha(pagina, "Idioma");
        ConstrutorUIMenu.DefinirLayout(
            ConstrutorUIMenu.CriarSeletor("Idioma", l1, new[] { "Português", "English" }, d.idioma, i =>
            {
                ConfiguracoesJogo.Atual.idioma = i;
            }).gameObject, larguraPref: 460f);

        RectTransform l2 = Linha(pagina, "Legendas de diálogo");
        ConstrutorUIMenu.DefinirLayout(
            ConstrutorUIMenu.CriarBotaoAlternar("Legendas", l2, d.legendas, v =>
            {
                ConfiguracoesJogo.Atual.legendas = v;
            }).gameObject, larguraPref: 460f);

        TextMeshProUGUI nota = ConstrutorUIMenu.CriarTexto("Nota", pagina,
            "Idioma e legendas ficam salvos; a tradução do jogo ainda não está implementada.", 24f,
            ConstrutorUIMenu.TextoSuave);
        ConstrutorUIMenu.DefinirLayout(nota.gameObject, alturaPref: 70f);
    }

    // ------------------------------------------------------------------
    // Linhas
    // ------------------------------------------------------------------

    private static string Percentual(float v)
    {
        return Mathf.RoundToInt(v * 100f) + "%";
    }

    private static RectTransform Linha(RectTransform pagina, string rotulo)
    {
        RectTransform linha = ConstrutorUIMenu.CriarGrupoHorizontal("Linha " + rotulo, pagina, 12f, 0f);
        ConstrutorUIMenu.DefinirLayout(linha.gameObject, alturaPref: 70f);
        TextMeshProUGUI t = ConstrutorUIMenu.CriarTexto("Rotulo", linha, rotulo, 28f, ConstrutorUIMenu.TextoNormal);
        ConstrutorUIMenu.DefinirLayout(t.gameObject, flexLargura: 1f);
        return linha;
    }

    private static void LinhaSlider(RectTransform pagina, string rotulo, float min, float max, float valor,
        System.Func<float, string> formatar, UnityEngine.Events.UnityAction<float> aoMudar)
    {
        RectTransform linha = Linha(pagina, rotulo);
        Slider slider = ConstrutorUIMenu.CriarSlider("Slider", linha, min, max, valor, null);
        ConstrutorUIMenu.DefinirLayout(slider.gameObject, larguraPref: 330f);
        TextMeshProUGUI txt = ConstrutorUIMenu.CriarTexto("Valor", linha, formatar(valor), 26f,
            ConstrutorUIMenu.Destaque, TextAlignmentOptions.Right);
        ConstrutorUIMenu.DefinirLayout(txt.gameObject, larguraPref: 120f);
        slider.onValueChanged.AddListener(v =>
        {
            txt.text = formatar(v);
            if (aoMudar != null) aoMudar(v);
        });
    }

    // ------------------------------------------------------------------
    // Ciclo de vida
    // ------------------------------------------------------------------

    protected override void AoFechar()
    {
        if (Application.isPlaying) ConfiguracoesJogo.Salvar();
    }

    private void Update()
    {
        if (!Application.isPlaying || textoFps == null || Time.unscaledTime < proximoFps) return;
        proximoFps = Time.unscaledTime + 0.5f;
        float dt = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
        textoFps.text = "FPS: " + Mathf.RoundToInt(1f / dt);
    }
}
