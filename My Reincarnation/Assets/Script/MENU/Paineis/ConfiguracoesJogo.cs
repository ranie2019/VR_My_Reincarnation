using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Management;

[Serializable]
public class DadosConfiguracoes
{
    // Conforto
    public bool giroPorPassos = true;
    public int anguloGiro = 45;
    public float velocidadeGiro = 90f;
    public bool vinhetaConforto = true;

    // Controles
    public bool maoDominanteDireita = true;

    // Audio
    public float volumeGeral = 1f;
    public float volumeMusica = 0.8f;
    public float volumeEfeitos = 1f;
    public float volumeVoz = 1f;

    // Graficos
    public int taxaAtualizacao = 72;
    public float escalaRender = 1f;
    public bool mostrarFps = false;

    // Jogo
    public int idioma = 0;          // 0 = Portugues, 1 = English
    public bool legendas = true;
}

/// <summary>
/// Configuracoes do jogador (JSON em persistentDataPath, separado do save).
/// Aplica o que o projeto ja suporta; o restante fica salvo para uso futuro.
/// </summary>
public static class ConfiguracoesJogo
{
    public static DadosConfiguracoes Atual { get; private set; } = new DadosConfiguracoes();

    private static bool carregado;
    private static bool configuracaoDoUsuario;   // so mexe no contador de FPS depois que o jogador salvou algo
    private static readonly List<MonoBehaviour> provedoresConforto = new List<MonoBehaviour>();
    private static float ultimaBuscaConforto = -999f;

    private static string Caminho
    {
        get { return Path.Combine(Application.persistentDataPath, "configuracoes.json"); }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reiniciar()
    {
        carregado = false;
        configuracaoDoUsuario = false;
        Atual = new DadosConfiguracoes();
        provedoresConforto.Clear();
        ultimaBuscaConforto = -999f;
    }

    public static void Carregar()
    {
        if (carregado) return;
        carregado = true;
        try
        {
            if (File.Exists(Caminho))
            {
                DadosConfiguracoes lido = JsonUtility.FromJson<DadosConfiguracoes>(File.ReadAllText(Caminho));
                if (lido != null)
                {
                    Atual = Sanear(lido);
                    configuracaoDoUsuario = true;
                }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Configuracoes] Nao foi possivel ler o arquivo, usando padroes: " + e.Message);
            Atual = new DadosConfiguracoes();
        }
        if (Application.isPlaying) Aplicar();   // no Editor so le os valores (previa do painel)
    }

    public static void Salvar()
    {
        try
        {
            File.WriteAllText(Caminho, JsonUtility.ToJson(Atual, true));
            configuracaoDoUsuario = true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[Configuracoes] Nao foi possivel salvar: " + e.Message);
        }
    }

    public static void RestaurarPadroes()
    {
        Atual = new DadosConfiguracoes();
        Aplicar();
        AplicarFps();
        Salvar();
    }

    public static void Aplicar()
    {
        AplicarAudio();
        AplicarGraficos();
        AplicarConforto();
        if (configuracaoDoUsuario) AplicarFps();
    }

    private static DadosConfiguracoes Sanear(DadosConfiguracoes d)
    {
        d.anguloGiro = Mathf.Clamp(d.anguloGiro, 10, 180);
        d.velocidadeGiro = Mathf.Clamp(d.velocidadeGiro, 20f, 360f);
        d.volumeGeral = Mathf.Clamp01(d.volumeGeral);
        d.volumeMusica = Mathf.Clamp01(d.volumeMusica);
        d.volumeEfeitos = Mathf.Clamp01(d.volumeEfeitos);
        d.volumeVoz = Mathf.Clamp01(d.volumeVoz);
        if (d.taxaAtualizacao != 72 && d.taxaAtualizacao != 90 && d.taxaAtualizacao != 120) d.taxaAtualizacao = 72;
        d.escalaRender = Mathf.Clamp(d.escalaRender, 0.6f, 1.5f);
        d.idioma = Mathf.Clamp(d.idioma, 0, 1);
        return d;
    }

    // ------------------------------------------------------------------
    // Aplicacao
    // ------------------------------------------------------------------

    public static void AplicarAudio()
    {
        AudioListener.volume = Atual.volumeGeral;
    }

    public static void AplicarGraficos()
    {
        try { XRSettings.eyeTextureResolutionScale = Atual.escalaRender; }
        catch (Exception) { /* sem XR ativo */ }

        try
        {
            XRGeneralSettings geral = XRGeneralSettings.Instance;
            XRLoader loader = geral != null && geral.Manager != null ? geral.Manager.activeLoader : null;
            XRDisplaySubsystem tela = loader != null ? loader.GetLoadedSubsystem<XRDisplaySubsystem>() : null;
            if (tela != null && tela.running)
            {
                // Nem toda versao do Unity expoe este metodo; por reflexao nao quebra a compilacao.
                MethodInfo pedir = tela.GetType().GetMethod("TryRequestDisplayRefreshRate", new[] { typeof(float) });
                if (pedir != null) pedir.Invoke(tela, new object[] { (float)Atual.taxaAtualizacao });
            }
        }
        catch (Exception) { /* headset/plataforma sem suporte */ }
    }

    /// <summary>Liga/desliga o contador de FPS de teste (DisplayFPS), se existir na cena.</summary>
    public static void AplicarFps()
    {
        DisplayFPS[] contadores = UnityEngine.Object.FindObjectsByType<DisplayFPS>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < contadores.Length; i++)
            if (contadores[i] != null) contadores[i].gameObject.SetActive(Atual.mostrarFps);
    }

    /// <summary>
    /// Giro por passos/continuo e vinheta. Usa reflexao para nao depender de versoes do XRI;
    /// so troca de modo se os dois provedores existirem (nunca desativa o unico giro).
    /// </summary>
    public static void AplicarConforto()
    {
        if (provedoresConforto.Count == 0 || provedoresConforto.Exists(p => p == null))
        {
            if (Time.unscaledTime - ultimaBuscaConforto < 2f && provedoresConforto.Count == 0) return;
            ultimaBuscaConforto = Time.unscaledTime;
            provedoresConforto.Clear();
            MonoBehaviour[] todos = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < todos.Length; i++)
            {
                if (todos[i] == null) continue;
                string tipo = todos[i].GetType().Name;
                if (tipo == "SnapTurnProvider" || tipo == "ContinuousTurnProvider" || tipo == "TunnelingVignetteController")
                    provedoresConforto.Add(todos[i]);
            }
        }

        bool temPassos = false, temContinuo = false;
        for (int i = 0; i < provedoresConforto.Count; i++)
        {
            if (provedoresConforto[i] == null) continue;
            string tipo = provedoresConforto[i].GetType().Name;
            if (tipo == "SnapTurnProvider") temPassos = true;
            else if (tipo == "ContinuousTurnProvider") temContinuo = true;
        }
        bool podeTrocar = temPassos && temContinuo;

        for (int i = 0; i < provedoresConforto.Count; i++)
        {
            MonoBehaviour p = provedoresConforto[i];
            if (p == null) continue;
            switch (p.GetType().Name)
            {
                case "SnapTurnProvider":
                    if (podeTrocar) p.enabled = Atual.giroPorPassos;
                    DefinirNumero(p, "turnAmount", Atual.anguloGiro);
                    break;
                case "ContinuousTurnProvider":
                    if (podeTrocar) p.enabled = !Atual.giroPorPassos;
                    DefinirNumero(p, "turnSpeed", Atual.velocidadeGiro);
                    break;
                case "TunnelingVignetteController":
                    p.enabled = Atual.vinhetaConforto;
                    break;
            }
        }
    }

    private static void DefinirNumero(object alvo, string nome, float valor)
    {
        try
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type t = alvo.GetType();
            PropertyInfo prop = t.GetProperty(nome, flags);
            if (prop != null && prop.CanWrite && prop.PropertyType == typeof(float)) { prop.SetValue(alvo, valor); return; }
            FieldInfo campo = t.GetField(nome, flags);
            if (campo != null && campo.FieldType == typeof(float)) campo.SetValue(alvo, valor);
        }
        catch (Exception) { /* membro diferente nesta versao do XRI */ }
    }
}
