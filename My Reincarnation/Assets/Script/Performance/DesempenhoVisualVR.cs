using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.XR;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;
#endif

// Otimizacoes visuais reversiveis. Nunca desativa GameObjects, colisores, IA ou animadores.
public sealed class DesempenhoVisualVR : MonoBehaviour
{
    [Serializable] public sealed class Perfil
    {
        public bool ativo = true;
        public bool reduzirDecoracaoDistante = true;
        public bool ajustarTerreno = true;
        public float tamanhoMaximoDecoracao = 2f;
        public float distanciaDecoracao = 100f;
        public float distanciaDecoracaoPequena = 55f;
        public float distanciaArvoresIndividuais = 160f;
        public float distanciaBarrasInimigos;
        public float nivelFoveacaoAndroid;
        public float margemRetorno = 15f;
        public float distanciaDetalhesTerreno = 50f;
        public float distanciaArvores = 200f;
        public float erroPixelsTerreno = 8f;
        public int objetosPorFrame = 128;
    }
    private sealed class Decoracao
    {
        public MeshRenderer renderer;
        public float distanciaLimite;
        public bool ocultado;
    }
    private sealed class Terreno
    {
        public Terrain terrain;
        public float detalhes, arvores, erro;
    }
    private static DesempenhoVisualVR instancia;
    private readonly List<Decoracao> decoracoes = new List<Decoracao>();
    private readonly List<Terreno> terrenos = new List<Terreno>();
    private Perfil perfil;
    private Camera cameraJogador;
    private Camera[] cameras = new Camera[4];
    private int indice;
    private float proximaBuscaCamera;
    private bool podeOcultar;
    private bool configurado;
#if UNITY_ANDROID && !UNITY_EDITOR
    private XRDisplaySubsystem telaFoveada;
    private float nivelFoveacaoOriginal;
    private float proximaBuscaTelaXR;
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reiniciar() { instancia = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Iniciar()
    {
        if (instancia != null) return;
        TextAsset arquivo = Resources.Load<TextAsset>("DesempenhoVR");
        if (arquivo == null) return;
        Perfil config;
        try { config = JsonUtility.FromJson<Perfil>(arquivo.text); }
        catch (Exception e) { Debug.LogWarning("Perfil de desempenho invalido: " + e.Message); return; }
        if (config == null || !config.ativo) return;
        // Reutiliza a instancia quando Domain/Scene Reload estao desativados no Editor.
        instancia = FindFirstObjectByType<DesempenhoVisualVR>();
        if (instancia == null)
        {
            var objeto = new GameObject("Desempenho Visual VR");
            DontDestroyOnLoad(objeto);
            instancia = objeto.AddComponent<DesempenhoVisualVR>();
        }
        instancia.Configurar(config);
    }

    private void Configurar(Perfil config)
    {
        Restaurar();
        perfil = config;
        configurado = true;
        SceneManager.sceneLoaded -= CenaCarregada;
        SceneManager.sceneLoaded += CenaCarregada;
        SceneManager.sceneUnloaded -= CenaDescarregada;
        SceneManager.sceneUnloaded += CenaDescarregada;
        for (int i = 0; i < SceneManager.sceneCount; i++) RegistrarCena(SceneManager.GetSceneAt(i));
    }
    private void CenaCarregada(Scene cena, LoadSceneMode modo) { RegistrarCena(cena); }
    private void CenaDescarregada(Scene cena)
    {
        decoracoes.RemoveAll(decoracao => decoracao.renderer == null || decoracao.renderer.gameObject.scene == cena);
        terrenos.RemoveAll(terreno => terreno.terrain == null || terreno.terrain.gameObject.scene == cena);
        indice = 0;
    }
    private void RegistrarCena(Scene cena)
    {
        if (!cena.isLoaded) return;
        foreach (GameObject raiz in cena.GetRootGameObjects())
        {
            if (perfil.reduzirDecoracaoDistante)
            foreach (MeshRenderer renderer in raiz.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.gameObject.layer != 0 || renderer.forceRenderingOff) continue;
                // LODs existentes continuam sendo controlados pelo Unity.
                if (renderer.GetComponentInParent<LODGroup>() != null
                    || renderer.GetComponentInParent<Animator>() != null || renderer.GetComponentInParent<Canvas>() != null) continue;
                // Arvores interativas perdem apenas a malha distante. Colisor e script de coleta continuam ativos.
                if (renderer.GetComponentInParent<VidaArvore>(true) != null)
                {
                    decoracoes.Add(new Decoracao { renderer = renderer, distanciaLimite = perfil.distanciaArvoresIndividuais });
                    continue;
                }
                if (!renderer.gameObject.isStatic || renderer.GetComponentInParent<Rigidbody>() != null) continue;
                Vector3 tamanho = renderer.bounds.size;
                float maiorDimensao = Mathf.Max(tamanho.x, Mathf.Max(tamanho.y, tamanho.z));
                if (maiorDimensao > Mathf.Max(.1f, perfil.tamanhoMaximoDecoracao)) continue;
                // Objetos interativos/programados nao recebem culling adicional.
                if (renderer.GetComponentInParent<MonoBehaviour>(true) != null) continue;
                float limite = Mathf.Lerp(perfil.distanciaDecoracaoPequena, perfil.distanciaDecoracao,
                    Mathf.InverseLerp(0.5f, Mathf.Max(0.51f, perfil.tamanhoMaximoDecoracao), maiorDimensao));
                decoracoes.Add(new Decoracao { renderer = renderer, distanciaLimite = limite });
            }
            if (perfil.ajustarTerreno)
            foreach (Terrain terrain in raiz.GetComponentsInChildren<Terrain>(true))
            {
                terrenos.Add(new Terreno { terrain = terrain, detalhes = terrain.detailObjectDistance,
                    arvores = terrain.treeDistance, erro = terrain.heightmapPixelError });
                terrain.detailObjectDistance = Mathf.Min(terrain.detailObjectDistance, Mathf.Max(10f, perfil.distanciaDetalhesTerreno));
                terrain.treeDistance = Mathf.Min(terrain.treeDistance, Mathf.Max(50f, perfil.distanciaArvores));
                terrain.heightmapPixelError = Mathf.Max(terrain.heightmapPixelError, Mathf.Clamp(perfil.erroPixelsTerreno, 1f, 20f));
            }
        }
    }

    public static bool DeveOcultar(float distanciaQuadrada, bool ocultado, float limite, float margem)
    {
        float distancia = Mathf.Max(10f, limite);
        float retorno = Mathf.Max(1f, distancia - Mathf.Clamp(margem, 0f, distancia - 1f));
        return distanciaQuadrada > (ocultado ? retorno * retorno : distancia * distancia);
    }

    internal static bool OcultarBarraInimigo(Camera cameraAlvo, Vector3 posicao, bool ocultada)
    {
        var visual = instancia;
        if (visual == null || !visual.isActiveAndEnabled || !visual.podeOcultar ||
            visual.perfil.distanciaBarrasInimigos <= 0f || cameraAlvo != visual.cameraJogador ||
            cameraAlvo == null || !cameraAlvo.isActiveAndEnabled)
            return false;

        float distancia = (posicao - cameraAlvo.transform.position).sqrMagnitude;
        return DeveOcultar(distancia, ocultada, visual.perfil.distanciaBarrasInimigos, visual.perfil.margemRetorno);
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    private void AtualizarFoveacaoAndroid()
    {
        if (perfil.nivelFoveacaoAndroid <= 0f || (telaFoveada != null && telaFoveada.running) ||
            Time.unscaledTime < proximaBuscaTelaXR)
            return;

        proximaBuscaTelaXR = Time.unscaledTime + 1f;
        var loader = XRGeneralSettings.Instance?.Manager?.activeLoader;
        if (!(loader is OpenXRLoader) || OpenXRSettings.Instance?.GetFeature<FoveatedRenderingFeature>()?.enabled != true)
            return;

        var tela = loader.GetLoadedSubsystem<XRDisplaySubsystem>();
        if (tela == null || !tela.running) return;
        if (telaFoveada != tela) nivelFoveacaoOriginal = tela.foveatedRenderingLevel;
        tela.foveatedRenderingLevel = Mathf.Clamp01(perfil.nivelFoveacaoAndroid);
        telaFoveada = tela;
    }
#endif

    private void Update()
    {
        if (!configurado) return;
#if UNITY_ANDROID && !UNITY_EDITOR
        AtualizarFoveacaoAndroid();
#endif
        if (Time.unscaledTime >= proximaBuscaCamera)
        {
            proximaBuscaCamera = Time.unscaledTime + .5f;
            cameraJogador = Camera.main;
            int quantidade = Camera.allCamerasCount;
            if (cameras.Length < quantidade) cameras = new Camera[quantidade];
            int encontradas = Camera.GetAllCameras(cameras);
            int telas = 0;
            for (int i = 0; i < encontradas; i++) if (cameras[i].targetTexture == null && cameras[i].cameraType == CameraType.Game) telas++;
            bool permitido = cameraJogador != null && cameraJogador.isActiveAndEnabled &&
                cameraJogador.targetTexture == null && cameraJogador.cameraType == CameraType.Game && telas == 1;
            if (!permitido && podeOcultar) MostrarDecoracoes();
            podeOcultar = permitido;
        }
        if (!podeOcultar || cameraJogador == null || !cameraJogador.isActiveAndEnabled || decoracoes.Count == 0) return;
        Vector3 posicaoCamera = cameraJogador.transform.position;
        int quantidadeFrame = Mathf.Min(decoracoes.Count, Mathf.Clamp(perfil.objetosPorFrame, 16, 2048));
        for (int i = 0; i < quantidadeFrame; i++)
        {
            if (indice >= decoracoes.Count) indice = 0;
            Decoracao decoracao = decoracoes[indice++];
            if (decoracao.renderer == null) continue;
            float distancia = decoracao.renderer.bounds.SqrDistance(posicaoCamera);
            bool ocultar = DeveOcultar(distancia, decoracao.ocultado, decoracao.distanciaLimite, perfil.margemRetorno);
            if (ocultar == decoracao.ocultado) continue;
            decoracao.renderer.forceRenderingOff = ocultar;
            decoracao.ocultado = ocultar;
        }
    }
    private void MostrarDecoracoes()
    {
        foreach (Decoracao decoracao in decoracoes)
        {
            if (decoracao.renderer != null && decoracao.ocultado) decoracao.renderer.forceRenderingOff = false;
            decoracao.ocultado = false;
        }
    }
    private void Restaurar()
    {
        MostrarDecoracoes();
        foreach (Terreno terreno in terrenos) if (terreno.terrain != null)
        {
            terreno.terrain.detailObjectDistance = terreno.detalhes;
            terreno.terrain.treeDistance = terreno.arvores;
            terreno.terrain.heightmapPixelError = terreno.erro;
        }
        decoracoes.Clear(); terrenos.Clear(); indice = 0;
    }
    private void OnEnable() { if (configurado) Configurar(perfil); }
    private void OnDisable()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (telaFoveada != null && telaFoveada.running)
            telaFoveada.foveatedRenderingLevel = nivelFoveacaoOriginal;
        telaFoveada = null;
        proximaBuscaTelaXR = 0f;
#endif
        SceneManager.sceneLoaded -= CenaCarregada;
        SceneManager.sceneUnloaded -= CenaDescarregada;
        Restaurar();
    }
    private void OnDestroy() { if (instancia == this) instancia = null; }
}
