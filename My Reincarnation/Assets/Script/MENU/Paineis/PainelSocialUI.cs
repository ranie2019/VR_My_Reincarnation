using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Painel Social do menu VR: Amigos, Guilda e Chat.
/// MVP somente visual: usa dados de exemplo e deixa claro que o modo online ainda nao existe.
/// Nenhuma logica de rede aqui; quando houver backend, basta trocar as listas de exemplo.
/// </summary>
[ExecuteAlways]
public class PainelSocialUI : PainelMenuBase
{
    private const string AvisoOffline = "Modo offline: os recursos sociais chegam com o modo online. Os dados abaixo são exemplos.";

    private struct Amigo
    {
        public string nome; public int nivel; public bool online; public string local;
        public Amigo(string n, int lv, bool on, string loc) { nome = n; nivel = lv; online = on; local = loc; }
    }

    private struct Membro
    {
        public string nome; public int nivel; public string cargo; public bool online;
        public Membro(string n, int lv, string c, bool on) { nome = n; nivel = lv; cargo = c; online = on; }
    }

    private static readonly Amigo[] AmigosExemplo =
    {
        new Amigo("Aldric", 24, true,  "Cidade Inicial"),
        new Amigo("Mira",   18, true,  "Ruínas do Norte"),
        new Amigo("Thorn",  31, false, "visto há 2 h"),
        new Amigo("Lyra",   12, false, "visto ontem"),
    };

    private static readonly Membro[] MembrosExemplo =
    {
        new Membro("Aldric", 24, "Líder",   true),
        new Membro("Mira",   18, "Oficial", true),
        new Membro("Thorn",  31, "Membro",  false),
        new Membro("Você",    1, "Membro",  true),
    };

    private static readonly string[] Abas = { "Amigos", "Guilda", "Chat" };
    private static readonly string[] Canais = { "Global", "Guilda", "Amigos", "Grupo" };
    private static readonly string[] RespostasRapidas = { "Olá!", "Bora caçar?", "Preciso de ajuda", "Obrigado!" };

    private RectTransform[] paginas;
    private Button[] botoesAbas;
    private TextMeshProUGUI textoAviso;

    // Chat
    private readonly List<string>[] mensagens = new List<string>[Canais.Length];
    private int canalAtual;
    private Button[] botoesCanais;
    private RectTransform conteudoChat;
    private TMP_InputField campoChat;
    private ScrollRect scrollChat;

    protected override void ConstruirConteudo(RectTransform area)
    {
        for (int i = 0; i < mensagens.Length; i++)
        {
            if (mensagens[i] == null) mensagens[i] = new List<string>();
            if (mensagens[i].Count == 0)
                mensagens[i].Add("<color=#DBAD3D>Sistema:</color> Chat online indisponível. Mensagens ficam só neste aparelho.");
        }

        RectTransform raiz = ConstrutorUIMenu.CriarGrupoVertical("Raiz", area, 12f, 20f);
        ConstrutorUIMenu.Esticar(raiz);

        TextMeshProUGUI titulo = ConstrutorUIMenu.CriarTexto("Titulo", raiz, "SOCIAL", 44f, ConstrutorUIMenu.Destaque,
            TextAlignmentOptions.Left, FontStyles.Bold);
        ConstrutorUIMenu.DefinirLayout(titulo.gameObject, alturaPref: 60f);

        Image faixa = ConstrutorUIMenu.CriarImagem("FaixaAviso", raiz, new Color(0.35f, 0.24f, 0.05f, 1f));
        ConstrutorUIMenu.DefinirLayout(faixa.gameObject, alturaPref: 64f);
        textoAviso = ConstrutorUIMenu.CriarTexto("Aviso", faixa.transform, AvisoOffline, 22f, ConstrutorUIMenu.Aviso,
            TextAlignmentOptions.Center);
        ConstrutorUIMenu.Esticar(textoAviso.rectTransform, 8f);

        botoesAbas = ConstrutorUIMenu.CriarAbas("Abas", raiz, Abas, MostrarAba, 30f);
        ConstrutorUIMenu.DefinirLayout(botoesAbas[0].transform.parent.gameObject, alturaPref: 70f);

        Image caixa = ConstrutorUIMenu.CriarImagem("Caixa", raiz, ConstrutorUIMenu.FundoCartao);
        ConstrutorUIMenu.DefinirLayout(caixa.gameObject, flexAltura: 1f);

        paginas = new RectTransform[Abas.Length];
        for (int i = 0; i < paginas.Length; i++)
        {
            paginas[i] = ConstrutorUIMenu.CriarGrupoVertical("Pagina " + Abas[i], caixa.transform, 10f, 14f);
            ConstrutorUIMenu.Esticar(paginas[i]);
        }

        ConstruirAmigos(paginas[0]);
        ConstruirGuilda(paginas[1]);
        ConstruirChat(paginas[2]);
        MostrarAba(0);
    }

    private void MostrarAba(int indice)
    {
        for (int i = 0; i < paginas.Length; i++)
            paginas[i].gameObject.SetActive(i == indice);
        ConstrutorUIMenu.PintarAbas(botoesAbas, indice);
    }

    private void AvisarIndisponivel(string acao)
    {
        if (textoAviso != null) textoAviso.text = acao + ": disponível quando o modo online for lançado.";
    }

    // ------------------------------------------------------------------
    // Amigos
    // ------------------------------------------------------------------

    private void ConstruirAmigos(RectTransform pagina)
    {
        RectTransform topo = ConstrutorUIMenu.CriarGrupoHorizontal("Topo", pagina, 12f, 0f);
        ConstrutorUIMenu.DefinirLayout(topo.gameObject, alturaPref: 64f);
        TextMeshProUGUI cont = ConstrutorUIMenu.CriarTexto("Contagem", topo, "Amigos (exemplo): " + AmigosExemplo.Length + "/50", 28f,
            ConstrutorUIMenu.TextoNormal);
        ConstrutorUIMenu.DefinirLayout(cont.gameObject, flexLargura: 1f);
        Button pedidos = ConstrutorUIMenu.CriarBotao("Pedidos", topo, "Pedidos (0)", 24f, () => AvisarIndisponivel("Pedidos de amizade"));
        ConstrutorUIMenu.DefinirLayout(pedidos.gameObject, larguraPref: 220f);
        Button adicionar = ConstrutorUIMenu.CriarBotao("Adicionar", topo, "+ Adicionar amigo", 24f,
            () => AvisarIndisponivel("Adicionar amigo"), ConstrutorUIMenu.CorBotaoAtivo);
        ConstrutorUIMenu.DefinirLayout(adicionar.gameObject, larguraPref: 300f);

        RectTransform conteudo;
        RectTransform lista = ConstrutorUIMenu.CriarListaRolavel("Lista", pagina, out conteudo, 8f);
        ConstrutorUIMenu.DefinirLayout(lista.gameObject, flexAltura: 1f);

        for (int i = 0; i < AmigosExemplo.Length; i++)
        {
            Amigo a = AmigosExemplo[i];
            Image cartao = ConstrutorUIMenu.CriarImagem("Amigo " + a.nome, conteudo, ConstrutorUIMenu.FundoCartaoClaro);
            ConstrutorUIMenu.DefinirLayout(cartao.gameObject, alturaPref: 84f);
            RectTransform linha = ConstrutorUIMenu.CriarGrupoHorizontal("Linha", cartao.transform, 12f, 10f);
            ConstrutorUIMenu.Esticar(linha);
            linha.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;

            Image ponto = ConstrutorUIMenu.CriarImagem("Status", linha, a.online ? ConstrutorUIMenu.Online : ConstrutorUIMenu.Offline);
            ponto.sprite = ConstrutorUIMenu.ObterSpriteCirculo();
            ConstrutorUIMenu.DefinirLayout(ponto.gameObject, larguraPref: 26f, alturaPref: 26f);

            TextMeshProUGUI nome = ConstrutorUIMenu.CriarTexto("Nome", linha, a.nome, 30f, ConstrutorUIMenu.TextoNormal,
                TextAlignmentOptions.Left, FontStyles.Bold);
            ConstrutorUIMenu.DefinirLayout(nome.gameObject, larguraPref: 200f);
            TextMeshProUGUI nivel = ConstrutorUIMenu.CriarTexto("Nivel", linha, "Nv " + a.nivel, 26f, ConstrutorUIMenu.Destaque);
            ConstrutorUIMenu.DefinirLayout(nivel.gameObject, larguraPref: 110f);
            TextMeshProUGUI local = ConstrutorUIMenu.CriarTexto("Local", linha, a.local, 24f, ConstrutorUIMenu.TextoSuave);
            ConstrutorUIMenu.DefinirLayout(local.gameObject, flexLargura: 1f);

            string nomeAmigo = a.nome;
            Button msg = ConstrutorUIMenu.CriarBotao("Mensagem", linha, "Mensagem", 22f, () => AvisarIndisponivel("Mensagem para " + nomeAmigo));
            ConstrutorUIMenu.DefinirLayout(msg.gameObject, larguraPref: 160f);
            Button conv = ConstrutorUIMenu.CriarBotao("Convidar", linha, "Convidar", 22f, () => AvisarIndisponivel("Convidar " + nomeAmigo));
            ConstrutorUIMenu.DefinirLayout(conv.gameObject, larguraPref: 140f);
        }
    }

    // ------------------------------------------------------------------
    // Guilda
    // ------------------------------------------------------------------

    private void ConstruirGuilda(RectTransform pagina)
    {
        Image cartao = ConstrutorUIMenu.CriarImagem("CartaoGuilda", pagina, ConstrutorUIMenu.FundoCartaoClaro);
        ConstrutorUIMenu.DefinirLayout(cartao.gameObject, alturaPref: 150f);
        RectTransform linha = ConstrutorUIMenu.CriarGrupoHorizontal("Linha", cartao.transform, 16f, 14f);
        ConstrutorUIMenu.Esticar(linha);
        linha.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;

        Image brasao = ConstrutorUIMenu.CriarImagem("Brasao", linha, ConstrutorUIMenu.CorBotaoAtivo);
        ConstrutorUIMenu.DefinirLayout(brasao.gameObject, larguraPref: 110f, alturaPref: 110f);
        TextMeshProUGUI letra = ConstrutorUIMenu.CriarTexto("Letra", brasao.transform, "L", 64f, ConstrutorUIMenu.Destaque,
            TextAlignmentOptions.Center, FontStyles.Bold);
        ConstrutorUIMenu.Esticar(letra.rectTransform);

        RectTransform info = ConstrutorUIMenu.CriarGrupoVertical("Info", linha, 4f, 0f);
        ConstrutorUIMenu.DefinirLayout(info.gameObject, flexLargura: 1f);
        TextMeshProUGUI nome = ConstrutorUIMenu.CriarTexto("Nome", info, "Lobos de Ferro (exemplo)", 34f, ConstrutorUIMenu.TextoNormal,
            TextAlignmentOptions.Left, FontStyles.Bold);
        ConstrutorUIMenu.DefinirLayout(nome.gameObject, alturaPref: 46f);
        TextMeshProUGUI det = ConstrutorUIMenu.CriarTexto("Detalhes", info, "Nível 3  •  Membros " + MembrosExemplo.Length + "/20",
            26f, ConstrutorUIMenu.TextoSuave);
        ConstrutorUIMenu.DefinirLayout(det.gameObject, alturaPref: 36f);
        TextMeshProUGUI motd = ConstrutorUIMenu.CriarTexto("Mensagem", info, "Mensagem do dia: caçada de Slimes às 20h!", 24f,
            ConstrutorUIMenu.Destaque);
        ConstrutorUIMenu.DefinirLayout(motd.gameObject, alturaPref: 34f);

        RectTransform acoes = ConstrutorUIMenu.CriarGrupoHorizontal("Acoes", pagina, 12f, 0f);
        ConstrutorUIMenu.DefinirLayout(acoes.gameObject, alturaPref: 64f);
        string[] rotulos = { "Criar guilda", "Procurar guilda", "Convidar", "Sair" };
        for (int i = 0; i < rotulos.Length; i++)
        {
            string r = rotulos[i];
            Button b = ConstrutorUIMenu.CriarBotao("Acao " + r, acoes, r, 24f, () => AvisarIndisponivel(r));
            ConstrutorUIMenu.DefinirLayout(b.gameObject, flexLargura: 1f);
        }

        TextMeshProUGUI cab = ConstrutorUIMenu.CriarTexto("CabMembros", pagina, "Membros", 28f, ConstrutorUIMenu.Destaque,
            TextAlignmentOptions.Left, FontStyles.Bold);
        ConstrutorUIMenu.DefinirLayout(cab.gameObject, alturaPref: 38f);

        RectTransform conteudo;
        RectTransform lista = ConstrutorUIMenu.CriarListaRolavel("Membros", pagina, out conteudo, 6f);
        ConstrutorUIMenu.DefinirLayout(lista.gameObject, flexAltura: 1f);
        for (int i = 0; i < MembrosExemplo.Length; i++)
        {
            Membro m = MembrosExemplo[i];
            Image c = ConstrutorUIMenu.CriarImagem("Membro " + m.nome, conteudo, ConstrutorUIMenu.FundoCartaoClaro);
            ConstrutorUIMenu.DefinirLayout(c.gameObject, alturaPref: 64f);
            RectTransform l = ConstrutorUIMenu.CriarGrupoHorizontal("Linha", c.transform, 12f, 10f);
            ConstrutorUIMenu.Esticar(l);
            l.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;

            Image ponto = ConstrutorUIMenu.CriarImagem("Status", l, m.online ? ConstrutorUIMenu.Online : ConstrutorUIMenu.Offline);
            ponto.sprite = ConstrutorUIMenu.ObterSpriteCirculo();
            ConstrutorUIMenu.DefinirLayout(ponto.gameObject, larguraPref: 24f, alturaPref: 24f);
            TextMeshProUGUI n = ConstrutorUIMenu.CriarTexto("Nome", l, m.nome, 28f, ConstrutorUIMenu.TextoNormal);
            ConstrutorUIMenu.DefinirLayout(n.gameObject, flexLargura: 1f);
            TextMeshProUGUI lv = ConstrutorUIMenu.CriarTexto("Nivel", l, "Nv " + m.nivel, 24f, ConstrutorUIMenu.Destaque);
            ConstrutorUIMenu.DefinirLayout(lv.gameObject, larguraPref: 110f);
            TextMeshProUGUI cargo = ConstrutorUIMenu.CriarTexto("Cargo", l, m.cargo, 24f, ConstrutorUIMenu.TextoSuave,
                TextAlignmentOptions.Right);
            ConstrutorUIMenu.DefinirLayout(cargo.gameObject, larguraPref: 160f);
        }
    }

    // ------------------------------------------------------------------
    // Chat
    // ------------------------------------------------------------------

    private void ConstruirChat(RectTransform pagina)
    {
        botoesCanais = ConstrutorUIMenu.CriarAbas("Canais", pagina, Canais, MostrarCanal, 26f);
        ConstrutorUIMenu.DefinirLayout(botoesCanais[0].transform.parent.gameObject, alturaPref: 60f);

        RectTransform lista = ConstrutorUIMenu.CriarListaRolavel("Mensagens", pagina, out conteudoChat, 4f);
        ConstrutorUIMenu.DefinirLayout(lista.gameObject, flexAltura: 1f);
        scrollChat = lista.GetComponentInChildren<ScrollRect>(true);

        RectTransform rapidas = ConstrutorUIMenu.CriarGrupoHorizontal("Rapidas", pagina, 8f, 0f);
        ConstrutorUIMenu.DefinirLayout(rapidas.gameObject, alturaPref: 56f);
        for (int i = 0; i < RespostasRapidas.Length; i++)
        {
            string texto = RespostasRapidas[i];
            Button b = ConstrutorUIMenu.CriarBotao("Rapida " + i, rapidas, texto, 22f, () => EnviarMensagem(texto));
            ConstrutorUIMenu.DefinirLayout(b.gameObject, flexLargura: 1f);
        }

        RectTransform envio = ConstrutorUIMenu.CriarGrupoHorizontal("Envio", pagina, 8f, 0f);
        ConstrutorUIMenu.DefinirLayout(envio.gameObject, alturaPref: 70f);
        campoChat = ConstrutorUIMenu.CriarCampoTexto("Campo", envio, "Toque para digitar...", 28f);
        ConstrutorUIMenu.DefinirLayout(campoChat.gameObject, flexLargura: 1f);
        Button enviar = ConstrutorUIMenu.CriarBotao("Enviar", envio, "Enviar", 28f, () =>
        {
            EnviarMensagem(campoChat.text);
            campoChat.text = string.Empty;
        }, ConstrutorUIMenu.CorBotaoAtivo);
        ConstrutorUIMenu.DefinirLayout(enviar.gameObject, larguraPref: 180f);

        MostrarCanal(canalAtual);
    }

    private void MostrarCanal(int indice)
    {
        canalAtual = Mathf.Clamp(indice, 0, Canais.Length - 1);
        ConstrutorUIMenu.PintarAbas(botoesCanais, canalAtual);
        RedesenharMensagens();
    }

    private void EnviarMensagem(string texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return;
        List<string> lista = mensagens[canalAtual];
        // Escapa "<" para o texto do jogador nao virar tag de formatacao.
        lista.Add("<color=#FFFFFF>Você:</color> " + texto.Trim().Replace("<", "‹"));
        while (lista.Count > 50) lista.RemoveAt(0);
        RedesenharMensagens();
    }

    private void RedesenharMensagens()
    {
        if (conteudoChat == null) return;
        for (int i = conteudoChat.childCount - 1; i >= 0; i--)
            Destruir(conteudoChat.GetChild(i).gameObject);

        List<string> lista = mensagens[canalAtual];
        for (int i = 0; i < lista.Count; i++)
        {
            TextMeshProUGUI t = ConstrutorUIMenu.CriarTexto("Msg " + i, conteudoChat, lista[i], 26f, ConstrutorUIMenu.TextoNormal);
            t.richText = true;
        }

        if (scrollChat != null)
        {
            Canvas.ForceUpdateCanvases();
            scrollChat.verticalNormalizedPosition = 0f;   // vai para a mensagem mais recente
        }
    }
}
