using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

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
        public float margemRetorno = 15f;
        public float distanciaDetalhesTerreno = 50f;
        public float distanciaArvores = 200f;
        public float erroPixelsTerreno = 8f;
        public int objetosPorFrame = 128;
    }
    private sealed class Decoracao { public MeshRenderer renderer; public bool ocultado; }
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
        for (int i = 0; i < SceneManager.sceneCount; i++) RegistrarCena(SceneManager.GetSceneAt(i));
    }
    private void CenaCarregada(Scene cena, LoadSceneMode modo) { RegistrarCena(cena); }
    private void RegistrarCena(Scene cena)
    {
        if (!cena.isLoaded) return;
        foreach (GameObject raiz in cena.GetRootGameObjects())
        {
            if (perfil.reduzirDecoracaoDistante)
            foreach (MeshRenderer renderer in raiz.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.gameObject.isStatic || renderer.gameObject.layer != 0 || renderer.forceRenderingOff) continue;
                // LODs existentes continuam sendo controlados pelo Unity.
                if (renderer.GetComponentInParent<LODGroup>() != null || renderer.GetComponentInParent<Rigidbody>() != null
                    || renderer.GetComponentInParent<Animator>() != null || renderer.GetComponentInParent<Canvas>() != null) continue;
                Vector3 tamanho = renderer.bounds.size;
                if (Mathf.Max(tamanho.x, Mathf.Max(tamanho.y, tamanho.z)) > Mathf.Max(.1f, perfil.tamanhoMaximoDecoracao)) continue;
                // Objetos interativos/programados nao recebem culling adicional.
                if (renderer.GetComponentsInParent<MonoBehaviour>(true).Length != 0) continue;
                decoracoes.Add(new Decoracao { renderer = renderer });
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

    private void Update()
    {
        if (!configurado) return;
        if (Time.unscaledTime >= proximaBuscaCamera)
        {
            proximaBuscaCamera = Time.unscaledTime + .5f;
            cameraJogador = Camera.main;
            int quantidade = Camera.allCamerasCount;
            if (cameras.Length < quantidade) cameras = new Camera[quantidade];
            int encontradas = Camera.GetAllCameras(cameras);
            int telas = 0;
            for (int i = 0; i < encontradas; i++) if (cameras[i].targetTexture == null && cameras[i].cameraType == CameraType.Game) telas++;
            bool permitido = cameraJogador != null && cameraJogador.isActiveAndEnabled && telas == 1;
            if (!permitido && podeOcultar) MostrarDecoracoes();
            podeOcultar = permitido;
        }
        if (!podeOcultar || cameraJogador == null || !cameraJogador.isActiveAndEnabled || decoracoes.Count == 0) return;
        int quantidadeFrame = Mathf.Min(decoracoes.Count, Mathf.Clamp(perfil.objetosPorFrame, 16, 2048));
        for (int i = 0; i < quantidadeFrame; i++)
        {
            if (indice >= decoracoes.Count) indice = 0;
            Decoracao decoracao = decoracoes[indice++];
            if (decoracao.renderer == null) continue;
            float distancia = decoracao.renderer.bounds.SqrDistance(cameraJogador.transform.position);
            bool ocultar = DeveOcultar(distancia, decoracao.ocultado, perfil.distanciaDecoracao, perfil.margemRetorno);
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
    private void OnDisable() { SceneManager.sceneLoaded -= CenaCarregada; Restaurar(); }
    private void OnDestroy() { if (instancia == this) instancia = null; }
}
