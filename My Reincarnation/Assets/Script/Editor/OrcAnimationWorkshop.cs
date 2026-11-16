using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class OrcAnimationWorkshop
{
    public const string Source = "Assets/INIMIGOS/Orque Chefe";
    public const string Dest = Source + "/AnimacoesNovas";
    public static void Inspect()
    {
        Directory.CreateDirectory("CodexTemp/Orc");
        var go = PrefabUtility.LoadPrefabContents(Source + "/Orc.prefab");
        var report = new StringBuilder();
        foreach(var t in go.GetComponentsInChildren<Transform>(true))
            report.AppendLine($"{AnimationUtility.CalculateTransformPath(t,go.transform)} | local {t.localPosition:F4} | rot {t.localEulerAngles:F2} | world {go.transform.InverseTransformPoint(t.position):F4}");
        foreach(var r in go.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            report.AppendLine($"MESH {r.name}: vertices {r.sharedMesh.vertexCount}, blendshapes {r.sharedMesh.blendShapeCount}, bones {r.bones.Length}");
            foreach(var b in r.bones) report.AppendLine("WEIGHT BONE " + b.name);
        }
        foreach(var r in go.GetComponentsInChildren<MeshFilter>()) report.AppendLine($"STATIC MESH {r.name} {r.sharedMesh.bounds}");
        foreach(var path in Directory.GetFiles(Source + "/Animacao", "*.anim"))
        {
            var c = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            var bindings = AnimationUtility.GetCurveBindings(c);
            report.AppendLine($"CLIP {c.name} length {c.length}, curves {bindings.Length}, keys {bindings.Sum(b=>AnimationUtility.GetEditorCurve(c,b).length)}");
            foreach(var p in bindings.Select(b=>b.path).Distinct()) report.AppendLine("BIND " + p + " valid=" + (go.transform.Find(p)!=null));
        }
        File.WriteAllText("CodexTemp/Orc/rig.txt",report.ToString());
        PrefabUtility.UnloadPrefabContents(go);
        Debug.Log("Orc rig inspection complete");
        ValidateNew();
    }

    [MenuItem("Tools/My Reincarnation/Validar animacoes novas do Orc")]
    public static void ValidateNew()
    {
        var report = new StringBuilder();
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(Dest + "/Orc_Teste_Novas.prefab");
        if (source == null) throw new InvalidOperationException("Prefab de teste nao importado.");
        var preview = new PreviewRenderUtility();
        try
        {
            var go = UnityEngine.Object.Instantiate(source);
            preview.AddSingleGO(go);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.GetComponent<OrcIA>().enabled = false;
            foreach (var canvas in go.GetComponentsInChildren<Canvas>()) canvas.enabled = false;
            var animator = go.GetComponent<Animator>();
            animator.enabled = false;
            var clips = animator.runtimeAnimatorController.animationClips.Distinct().ToArray();
            if (clips.Length != 10) throw new InvalidOperationException("Esperados dez clipes distintos.");
            Directory.CreateDirectory("CodexTemp/Orc/UnityPreview");
            preview.camera.nearClipPlane = .01f;
            preview.camera.farClipPlane = 30f;
            preview.camera.orthographic = true;
            preview.camera.orthographicSize = 2.2f;
            preview.camera.backgroundColor = new Color(.16f,.18f,.21f);
            preview.camera.clearFlags = CameraClearFlags.Color;
            preview.lights[0].intensity = 1.3f;
            preview.lights[0].transform.rotation = Quaternion.Euler(35,-35,0);
            preview.lights[1].intensity = .8f;
            foreach (var clip in clips)
            {
                if (!AssetDatabase.GetAssetPath(clip).StartsWith(Dest + "/"))
                    throw new InvalidOperationException("Controller referencia clipe antigo: " + clip.name);
                var bindings = AnimationUtility.GetCurveBindings(clip);
                foreach(var binding in bindings)
                    if (go.transform.Find(binding.path) == null)
                        throw new InvalidOperationException("Osso ausente: " + binding.path);
                report.AppendLine($"{clip.name}: {clip.length:F3}s; {bindings.Length} curvas; {bindings.Sum(b=>AnimationUtility.GetEditorCurve(clip,b).length)} chaves escalares; bindings OK");
                for (int frame = 0; frame <= 8; frame++)
                {
                    clip.SampleAnimation(go, clip.length * frame / 8f);
                    foreach (var t in go.GetComponentsInChildren<Transform>())
                        if (!float.IsFinite(t.localRotation.x) || !float.IsFinite(t.localPosition.y))
                            throw new InvalidOperationException("Pose invalida: " + clip.name);
                    for(int side=0;side<2;side++)
                    {
                        preview.BeginStaticPreview(new Rect(0,0,512,512));
                        var target = new Vector3(0,.7f,0);
                        preview.camera.transform.position = target + (side==0 ? Vector3.forward : Vector3.right)*7;
                        preview.camera.transform.LookAt(target);
                        preview.Render(true);
                        var tex=preview.EndStaticPreview();
                        File.WriteAllBytes($"CodexTemp/Orc/UnityPreview/{clip.name}_{frame}_{side}.png",tex.EncodeToPNG());
                        UnityEngine.Object.DestroyImmediate(tex);
                    }
                }
            }
            File.WriteAllText("CodexTemp/Orc/unity_validation.txt",report.ToString());
            Debug.Log("Orc: dez clipes importados, caminhos validados, poses amostradas e previews exportados.");
        }
        finally { preview.Cleanup(); }
    }
}
