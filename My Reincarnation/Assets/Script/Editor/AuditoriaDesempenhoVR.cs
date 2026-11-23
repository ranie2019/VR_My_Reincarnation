#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class AuditoriaDesempenhoVR
{
    [Serializable] private class Relatorio
    {
        public string cena, data, observacao;
        public int renderers, renderersAtivos, gruposLOD, luzesAtivas, luzesRealtime, luzesBaked,
            luzesMixed, luzesComSombras, rigidbodies, animators, canvases, testesAprovados;
        public long memoriaUnityBytes;
        public bool emPlay;
    }
    [InitializeOnLoadMethod] private static void AoCompilar() { EditorApplication.delayCall += Exportar; }

    [MenuItem("My Reincarnation/Desempenho/Exportar auditoria visual")]
    public static void Exportar()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += Exportar; return; }
        var cena = SceneManager.GetActiveScene();
        if (!cena.IsValid() || !cena.isLoaded) return;
        // Apenas leitura: nao troca cena, nao salva e nao modifica os objetos do usuario.
        var roots = cena.GetRootGameObjects();
        var renderers = roots.SelectMany(x => x.GetComponentsInChildren<Renderer>(true)).ToArray();
        var lights = roots.SelectMany(x => x.GetComponentsInChildren<Light>(true)).Where(x => x.isActiveAndEnabled).ToArray();
        int testes = 0;
        Verificar(!DesempenhoVisualVR.DeveOcultar(99f * 99f, false, 100f, 15f), ref testes);
        Verificar(DesempenhoVisualVR.DeveOcultar(101f * 101f, false, 100f, 15f), ref testes);
        Verificar(DesempenhoVisualVR.DeveOcultar(90f * 90f, true, 100f, 15f), ref testes);
        Verificar(!DesempenhoVisualVR.DeveOcultar(84f * 84f, true, 100f, 15f), ref testes);
        Verificar(!DesempenhoVisualVR.DeveOcultar(0f, true, -1f, 500f), ref testes);
        var relatorio = new Relatorio {
            cena = cena.path, data = DateTime.Now.ToString("O"), emPlay = EditorApplication.isPlaying,
            renderers = renderers.Length, renderersAtivos = renderers.Count(x => x.enabled && x.gameObject.activeInHierarchy),
            gruposLOD = roots.Sum(x => x.GetComponentsInChildren<LODGroup>(true).Length),
            luzesAtivas = lights.Length, luzesRealtime = lights.Count(x => x.lightmapBakeType == LightmapBakeType.Realtime),
            luzesBaked = lights.Count(x => x.lightmapBakeType == LightmapBakeType.Baked),
            luzesMixed = lights.Count(x => x.lightmapBakeType == LightmapBakeType.Mixed),
            luzesComSombras = lights.Count(x => x.shadows != LightShadows.None),
            rigidbodies = roots.Sum(x => x.GetComponentsInChildren<Rigidbody>(true).Length),
            animators = roots.Sum(x => x.GetComponentsInChildren<Animator>(true).Length),
            canvases = roots.Sum(x => x.GetComponentsInChildren<Canvas>(true).Length),
            memoriaUnityBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong(), testesAprovados = testes,
            observacao = "Contagem da cena carregada. Nao mede FPS/GPU nem comprova ganho de desempenho."
        };
        string pasta = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Temp");
        Directory.CreateDirectory(pasta);
        File.WriteAllText(Path.Combine(pasta, "DesempenhoVR-auditoria.json"), JsonUtility.ToJson(relatorio, true));
    }
    private static void Verificar(bool resultado, ref int total)
    {
        if (!resultado) throw new InvalidOperationException("Falha na regressao de distancia/histerese do culling.");
        total++;
    }
}
#endif
