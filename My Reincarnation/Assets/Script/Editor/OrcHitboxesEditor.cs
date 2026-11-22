#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Cria hitboxes primitivas (capsulas/esfera) nos ossos do Orc e um colisor de pes sem exigir Box/Mesh Collider.
// Executa automaticamente uma vez (EditorPrefs) e pode ser refeito pelo menu. Idempotente.
[InitializeOnLoad]
public static class OrcHitboxesEditor
{
    private const string CaminhoPrefab = "Assets/INIMIGOS/Orque Chefe/Orc.prefab";
    private const string ChaveAuto = "MR_OrcHitboxes_v2";
    private const string PrefixoHitbox = "Hitbox_";

    static OrcHitboxesEditor()
    {
        if (EditorPrefs.GetBool(ChaveAuto, false)) return;
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (Aplicar()) EditorPrefs.SetBool(ChaveAuto, true);
        };
    }

    [MenuItem("My Reincarnation/Orc/Criar hitboxes nos ossos")]
    public static void Menu()
    {
        if (Aplicar()) EditorPrefs.SetBool(ChaveAuto, true);
    }

    private struct Parte
    {
        public string osso, filho; public float raio; public bool esfera;
        public Parte(string o, string f, float r, bool e = false) { osso = o; filho = f; raio = r; esfera = e; }
    }

    // raio relativo a altura do corpo
    private static readonly Parte[] Partes =
    {
        new Parte("Bip001 Head", "Bip001 Neck", 0.075f, true),
        new Parte("Bip001 Spine1", "Bip001 Neck", 0.140f),
        new Parte("Bip001 Spine", "Bip001 Spine1", 0.130f),
        new Parte("Bip001 Pelvis", "Bip001 Spine", 0.115f),
        new Parte("Bip001 L UpperArm", "Bip001 L Forearm", 0.050f),
        new Parte("Bip001 L Forearm", "Bip001 L Hand", 0.045f),
        new Parte("Bip001 R UpperArm", "Bip001 R Forearm", 0.050f),
        new Parte("Bip001 R Forearm", "Bip001 R Hand", 0.045f),
        new Parte("Bip001 L Thigh", "Bip001 L Calf", 0.070f),
        new Parte("Bip001 L Calf", "Bip001 L Foot", 0.055f),
        new Parte("Bip001 R Thigh", "Bip001 R Calf", 0.070f),
        new Parte("Bip001 R Calf", "Bip001 R Foot", 0.055f),
    };

    private static string ParteDoOsso(Transform osso)
    {
        for (Transform t = osso; t != null; t = t.parent)
        {
            string n = t.name;
            if (n.Contains("Hand") || n.Contains("Foot")) return null;
            for (int i = 0; i < Partes.Length; i++) if (Partes[i].osso == n) return n;
        }
        return null;
    }

    // Mede a espessura real da malha: distancia dos vertices ao eixo de cada osso.
    private static bool MedirMalha(SkinnedMeshRenderer smr, Dictionary<string, Transform> mapa, float altura,
        Dictionary<string, float> raios, out Vector3 centroCabeca, out float raioCabeca)
    {
        centroCabeca = Vector3.zero; raioCabeca = 0f;
        Mesh baseMesh = smr.sharedMesh;
        if (baseMesh == null) return false;
        BoneWeight[] pesos = baseMesh.boneWeights;
        Transform[] ossos = smr.bones;
        if (pesos == null || pesos.Length != baseMesh.vertexCount || ossos == null) return false;

        Vector3[] mundo = PontosMundo(smr, altura);
        if (mundo == null) return false;

        var listas = new Dictionary<string, List<float>>();
        var cabeca = new List<Vector3>();
        for (int i = 0; i < mundo.Length; i++)
        {
            BoneWeight bw = pesos[i];
            int bi = bw.boneIndex0; float w = bw.weight0;
            if (bw.weight1 > w) { bi = bw.boneIndex1; w = bw.weight1; }
            if (bw.weight2 > w) { bi = bw.boneIndex2; w = bw.weight2; }
            if (bw.weight3 > w) { bi = bw.boneIndex3; }
            if (bi < 0 || bi >= ossos.Length || ossos[bi] == null) continue;
            string parte = ParteDoOsso(ossos[bi]);
            if (parte == null) continue;
            if (parte == "Bip001 Head") { cabeca.Add(mundo[i]); continue; }
            Parte def = default; bool achou = false;
            for (int k = 0; k < Partes.Length; k++) if (Partes[k].osso == parte) { def = Partes[k]; achou = true; break; }
            if (!achou || !mapa.TryGetValue(def.osso, out Transform o) || !mapa.TryGetValue(def.filho, out Transform f)) continue;
            Vector3 a = o.position, ab = f.position - a;
            float len2 = Mathf.Max(0.000001f, ab.sqrMagnitude);
            float tt = Mathf.Clamp01(Vector3.Dot(mundo[i] - a, ab) / len2);
            float d = Vector3.Distance(mundo[i], a + ab * tt);
            if (!listas.TryGetValue(parte, out List<float> l)) { l = new List<float>(); listas[parte] = l; }
            l.Add(d);
        }
        foreach (var kv in listas)
        {
            if (kv.Value.Count < 8) continue;
            kv.Value.Sort();
            raios[kv.Key] = kv.Value[Mathf.Clamp((int)(kv.Value.Count * 0.85f), 0, kv.Value.Count - 1)];
        }
        if (cabeca.Count >= 8)
        {
            Vector3 soma = Vector3.zero; foreach (var v in cabeca) soma += v;
            centroCabeca = soma / cabeca.Count;
            var ds = new List<float>(); foreach (var v in cabeca) ds.Add(Vector3.Distance(v, centroCabeca));
            ds.Sort(); raioCabeca = ds[Mathf.Clamp((int)(ds.Count * 0.9f), 0, ds.Count - 1)];
            return true;
        }
        return false;
    }

    // Retorna os vertices em espaco do mundo, escolhendo a conversao cuja altura bate com a do renderer.
    private static Vector3[] PontosMundo(SkinnedMeshRenderer smr, float altura)
    {
        Vector3[] melhor = null; float melhorErro = float.MaxValue;
        for (int modo = 0; modo < 2; modo++)
        {
            var m = new Mesh();
            smr.BakeMesh(m, modo == 1);
            Vector3[] v = m.vertices;
            var pts = new Vector3[v.Length];
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < v.Length; i++)
            {
                pts[i] = modo == 0 ? smr.transform.TransformPoint(v[i]) : smr.transform.position + smr.transform.rotation * v[i];
                if (pts[i].y < minY) minY = pts[i].y;
                if (pts[i].y > maxY) maxY = pts[i].y;
            }
            Object.DestroyImmediate(m);
            float erro = Mathf.Abs((maxY - minY) - altura);
            if (erro < melhorErro) { melhorErro = erro; melhor = pts; }
        }
        return melhor;
    }

    public static bool Aplicar()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(CaminhoPrefab) == null)
        {
            Debug.LogWarning("[OrcHitboxes] Prefab nao encontrado: " + CaminhoPrefab);
            return false;
        }

        GameObject raiz = PrefabUtility.LoadPrefabContents(CaminhoPrefab);
        try
        {
            var mapa = new Dictionary<string, Transform>();
            foreach (Transform t in raiz.GetComponentsInChildren<Transform>(true))
                if (!mapa.ContainsKey(t.name)) mapa[t.name] = t;

            // altura do corpo
            float altura = 2f; float baseY = 0f;
            var smr = raiz.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (smr != null)
            {
                Bounds b = smr.bounds;
                Vector3 min = raiz.transform.InverseTransformPoint(new Vector3(b.center.x, b.min.y, b.center.z));
                Vector3 max = raiz.transform.InverseTransformPoint(new Vector3(b.center.x, b.max.y, b.center.z));
                altura = Mathf.Max(0.5f, max.y - min.y);
                baseY = min.y;
            }

            // remove colisores antigos e hitboxes anteriores
            foreach (Transform t in new List<Transform>(raiz.GetComponentsInChildren<Transform>(true)))
                if (t != null && t.name.StartsWith(PrefixoHitbox)) Object.DestroyImmediate(t.gameObject);
            foreach (Collider c in raiz.GetComponentsInChildren<Collider>(true))
            {
                try { Object.DestroyImmediate(c); }
                catch { c.enabled = false; }
            }

            Dictionary<string, float> medidos = new Dictionary<string, float>();
            Vector3 centroCabeca = Vector3.zero; float raioCabeca = 0f; bool temCabeca = false;
            if (smr != null) temCabeca = MedirMalha(smr, mapa, altura, medidos, out centroCabeca, out raioCabeca);

            int criados = 0;
            foreach (Parte p in Partes)
            {
                if (!mapa.TryGetValue(p.osso, out Transform osso) || !mapa.TryGetValue(p.filho, out Transform filho))
                {
                    Debug.LogWarning("[OrcHitboxes] Osso ausente: " + p.osso + " / " + p.filho);
                    continue;
                }
                var go = new GameObject(PrefixoHitbox + p.osso.Replace("Bip001 ", ""));
                go.layer = raiz.layer;
                go.transform.SetParent(osso, false);
                float escala = Mathf.Max(0.0001f, (go.transform.lossyScale.x + go.transform.lossyScale.y + go.transform.lossyScale.z) / 3f);
                float raioMundo = p.raio * altura * 1.6f;
                if (!p.esfera && medidos.TryGetValue(p.osso, out float medido)) raioMundo = Mathf.Max(medido, p.raio * altura * 0.8f);
                float raio = raioMundo / escala;

                if (p.esfera)
                {
                    Vector3 dir = (osso.position - filho.position).normalized;
                    go.transform.position = temCabeca ? centroCabeca : osso.position + dir * (p.raio * altura * 1.2f);
                    var sc = go.AddComponent<SphereCollider>();
                    sc.radius = (temCabeca ? Mathf.Max(raioCabeca, p.raio * altura) : p.raio * altura * 1.6f) / escala;
                }
                else
                {
                    Vector3 a = osso.position, bpos = filho.position;
                    Vector3 eixo = bpos - a;
                    float comp = eixo.magnitude;
                    go.transform.position = (a + bpos) * 0.5f;
                    if (comp > 0.0001f) go.transform.rotation = Quaternion.FromToRotation(Vector3.forward, eixo / comp);
                    var cc = go.AddComponent<CapsuleCollider>();
                    cc.direction = 2;
                    cc.radius = raio;
                    cc.height = Mathf.Max(raio * 2f, comp / escala + raio * 2f);
                }
                criados++;
            }

            // colisor de pes: mantem o Rigidbody sobre o chao, perto do solo
            var pes = raiz.AddComponent<CapsuleCollider>();
            float r = 0.12f * altura;
            pes.direction = 1;
            pes.radius = r;
            pes.height = r * 2.2f;
            pes.center = new Vector3(0f, baseY + pes.height * 0.5f, 0f);

            PrefabUtility.SaveAsPrefabAsset(raiz, CaminhoPrefab);
            Debug.Log("[OrcHitboxes] " + criados + " hitboxes criadas + colisor de pes. Altura do corpo: " + altura.ToString("F2") + " m.");
            return true;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(raiz);
        }
    }
}
#endif
