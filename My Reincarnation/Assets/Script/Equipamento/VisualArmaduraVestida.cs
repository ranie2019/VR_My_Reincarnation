using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class VisualArmaduraVestida : MonoBehaviour
{
    [SerializeField] private string nomeMalha;
    [SerializeField] private MeshRenderer visualSolto;

    [Header("Ajuste manual da armadura vestida")]
    [SerializeField] private Transform poseEquipe;
    [SerializeField, HideInInspector] private Vector3 posicaoOriginalPoseEquipe;
    [SerializeField, HideInInspector] private Quaternion rotacaoOriginalPoseEquipe = Quaternion.identity;
    [SerializeField, Tooltip("Deslocamento em metros nos eixos locais do encaixe.")]
    private Vector3 ajustePosicao;
    [SerializeField, Tooltip("Rotação em graus nos eixos locais do encaixe.")]
    private Vector3 ajusteRotacao;

    private EquiparManoplas manopla;
    private EquiparPeitoral peitoral;
    private EquiparElmo elmo;
    private SkinnedMeshRenderer visualVestido;
    private AvatarVRIKController rigMontado;
    private Transform encaixeMontado;
    private Mesh malhaOriginal;
    private Mesh malhaAjustada;
    private Matrix4x4[] vinculosOriginais;
    private Matrix4x4[] vinculosAjustados;
    private Matrix4x4 quadroDoEncaixeNaMalha;
    private Vector3 escalaDoItemNoEncaixe;
    private Matrix4x4 ultimoAjuste = Matrix4x4.identity;
    private bool equipado;
    private bool meshSoltaEstavaVisivel;

    private void Awake()
    {
        manopla = GetComponent<EquiparManoplas>();
        peitoral = GetComponent<EquiparPeitoral>();
        elmo = GetComponent<EquiparElmo>();
    }

    private void LateUpdate()
    {
        bool vestir = (manopla != null && manopla.JaEquipado) ||
            (peitoral != null && peitoral.JaEquipado) || (elmo != null && elmo.JaEquipado);
        if (vestir == equipado)
        {
            if (vestir && visualVestido != null) AtualizarAjusteManual();
            return;
        }
        equipado = vestir;
        if (!vestir)
        {
            RestaurarVisualSolto();
            return;
        }

        var rig = GetComponentInParent<AvatarVRIKController>();
        if (rig == null || !rig.usarIKBracoCorpoInteiro || visualSolto == null) return;
        if (rig != rigMontado || transform.parent != encaixeMontado || visualVestido == null)
        {
            if (visualVestido != null) Destroy(visualVestido.gameObject);
            LiberarMalhaAjustada();
            visualVestido = MontarVisual(rig);
            rigMontado = rig;
            encaixeMontado = transform.parent;
        }
        if (visualVestido == null)
        {
            Debug.LogWarning($"Armadura: não foi possível ligar {nomeMalha} ao esqueleto do avatar.", this);
            return;
        }

        meshSoltaEstavaVisivel = visualSolto.enabled;
        visualSolto.enabled = false;
        AtualizarAjusteManual();
        // O inventario pode ter ocultado os renderers dos filhos inativos.
        visualVestido.enabled = true;
        visualVestido.gameObject.SetActive(true);
    }

    private void OnDisable() => PrepararVisualSolto();

    internal void PrepararVisualSolto()
    {
        RestaurarVisualSolto();
        equipado = false;
    }

    private void OnDestroy() => LiberarMalhaAjustada();

    private void RestaurarVisualSolto()
    {
        if (visualVestido == null || !visualVestido.gameObject.activeSelf) return;
        visualVestido.gameObject.SetActive(false);
        if (visualSolto != null) visualSolto.enabled = meshSoltaEstavaVisivel;
    }

    private SkinnedMeshRenderer MontarVisual(AvatarVRIKController rig)
    {
        if (rig.ModeloArmaduraVestida == null || rig.ModeloAvatarReferencia == null) return null;
        SkinnedMeshRenderer fonte = null;
        foreach (var malha in rig.ModeloArmaduraVestida.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (malha.name != nomeMalha) continue;
            fonte = malha;
            break;
        }
        if (fonte == null || fonte.sharedMesh == null) return null;

        var destinos = new Dictionary<string, Transform>(System.StringComparer.OrdinalIgnoreCase);
        // A malha do corpo preserva a ordem dos ossos quando a cena renomeia os Transforms.
        var origens = rig.ModeloAvatarReferencia.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach (var atual in rig.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            foreach (var original in origens)
            {
                if (original.sharedMesh != atual.sharedMesh) continue;
                Transform[] ossosOriginais = original.bones;
                Transform[] ossosAtuais = atual.bones;
                if (ossosOriginais.Length != ossosAtuais.Length) continue;
                for (int i = 0; i < ossosOriginais.Length; i++)
                {
                    if (ossosOriginais[i] != null && ossosAtuais[i] != null)
                        destinos[ChaveOsso(ossosOriginais[i].name)] = ossosAtuais[i];
                }
                if (original.rootBone != null && atual.rootBone != null)
                    destinos[ChaveOsso(original.rootBone.name)] = atual.rootBone;
                break;
            }
        }
        foreach (var osso in rig.GetComponentsInChildren<Transform>(true))
            destinos.TryAdd(ChaveOsso(osso.name), osso);
        Transform[] ossosFonte = fonte.bones;
        if (ossosFonte.Length == 0) return null;
        var ossosVestidos = new Transform[ossosFonte.Length];
        for (int i = 0; i < ossosFonte.Length; i++)
        {
            if (ossosFonte[i] == null || !destinos.TryGetValue(ChaveOsso(ossosFonte[i].name), out ossosVestidos[i]))
                return null;
        }
        Transform raiz = fonte.rootBone != null && destinos.TryGetValue(ChaveOsso(fonte.rootBone.name), out var ossoRaiz)
            ? ossoRaiz : rig.transform;

        var visual = new GameObject("Armadura vestida");
        visual.SetActive(false);
        visual.layer = visualSolto.gameObject.layer;
        visual.transform.SetParent(transform, false);
        var renderer = visual.AddComponent<SkinnedMeshRenderer>();
        renderer.sharedMesh = fonte.sharedMesh;
        renderer.bones = ossosVestidos;
        renderer.rootBone = raiz;
        renderer.sharedMaterials = MateriaisVestidos(fonte);
        Bounds limites = fonte.localBounds;
        limites.Expand(2f);
        renderer.localBounds = limites;
        renderer.shadowCastingMode = visualSolto.shadowCastingMode;
        renderer.receiveShadows = visualSolto.receiveShadows;
        PrepararAjusteManual(fonte, ossosVestidos, raiz);
        return renderer;
    }

    private void PrepararAjusteManual(SkinnedMeshRenderer fonte, Transform[] ossos, Transform raiz)
    {
        malhaOriginal = fonte.sharedMesh;
        vinculosOriginais = malhaOriginal.bindposes;
        ultimoAjuste = Matrix4x4.identity;
        escalaDoItemNoEncaixe = transform.lossyScale;

        Transform encaixe = transform.parent;
        Transform osso = encaixe;
        int indice = -1;
        while (osso != null && (indice = System.Array.IndexOf(ossos, osso)) < 0)
            osso = osso.parent;

        Matrix4x4 encaixeNaMalha;
        if (indice >= 0)
        {
            Matrix4x4 encaixeNoOsso = osso == encaixe
                ? Matrix4x4.identity : osso.worldToLocalMatrix * encaixe.localToWorldMatrix;
            encaixeNaMalha = vinculosOriginais[indice].inverse * encaixeNoOsso;
        }
        else
        {
            indice = System.Array.IndexOf(ossos, raiz);
            encaixeNaMalha = indice >= 0 ? vinculosOriginais[indice].inverse : Matrix4x4.identity;
        }

        // A escala do FBX pode diferir da unidade dos ajustes no Inspector.
        Matrix4x4 encaixeNoModelo = fonte.transform.localToWorldMatrix * encaixeNaMalha;
        Matrix4x4 semEscala = Matrix4x4.TRS(encaixeNoModelo.GetColumn(3), encaixeNoModelo.rotation, Vector3.one);
        quadroDoEncaixeNaMalha = fonte.transform.worldToLocalMatrix * semEscala;
    }

    private void AtualizarAjusteManual()
    {
        Matrix4x4 ajuste = Matrix4x4.TRS(ajustePosicao, Quaternion.Euler(ajusteRotacao), Vector3.one);
        if (poseEquipe != null && (!poseEquipe.localPosition.Equals(posicaoOriginalPoseEquipe) ||
            !poseEquipe.localRotation.Equals(rotacaoOriginalPoseEquipe)))
        {
            // Assim como no encaixe original, a peça é movida para alinhar o marcador ao osso.
            Quaternion inversa = Quaternion.Inverse(poseEquipe.localRotation);
            Vector3 diferenca = Vector3.Scale(posicaoOriginalPoseEquipe - poseEquipe.localPosition, escalaDoItemNoEncaixe);
            ajuste *= Matrix4x4.TRS(inversa * diferenca, inversa * rotacaoOriginalPoseEquipe, Vector3.one);
        }

        if (ultimoAjuste.Equals(ajuste)) return;
        ultimoAjuste = ajuste;
        if (ajuste.Equals(Matrix4x4.identity))
        {
            visualVestido.sharedMesh = malhaOriginal;
            return;
        }

        if (malhaAjustada == null)
        {
            malhaAjustada = Instantiate(malhaOriginal);
            vinculosAjustados = new Matrix4x4[vinculosOriginais.Length];
        }

        Matrix4x4 ajusteNaMalha = quadroDoEncaixeNaMalha * ajuste * quadroDoEncaixeNaMalha.inverse;
        for (int i = 0; i < vinculosOriginais.Length; i++)
            vinculosAjustados[i] = vinculosOriginais[i] * ajusteNaMalha;
        malhaAjustada.bindposes = vinculosAjustados;
        visualVestido.sharedMesh = malhaAjustada;
    }

    private void LiberarMalhaAjustada()
    {
        if (malhaAjustada == null) return;
        Destroy(malhaAjustada);
        malhaAjustada = null;
    }

    private Material[] MateriaisVestidos(SkinnedMeshRenderer fonte)
    {
        Material[] materiais = fonte.sharedMaterials;
        Material[] originais = visualSolto.sharedMaterials;
        for (int i = 0; i < materiais.Length; i++)
        {
            var materialFonte = materiais[i];
            if (materialFonte == null) continue;
            Material escolhido = null;
            foreach (var original in originais)
            {
                if (original == null || original.name != materialFonte.name) continue;
                escolhido = original;
                break;
            }
            if (escolhido == null && materiais.Length == originais.Length)
                escolhido = originais[i];
            if (escolhido != null) materiais[i] = escolhido;
        }
        return materiais;
    }

    private static string ChaveOsso(string nome) =>
        nome.StartsWith("mixamorig", System.StringComparison.OrdinalIgnoreCase)
            ? nome.Substring("mixamorig".Length).TrimStart(':', '_', ' ')
            : nome;
}
