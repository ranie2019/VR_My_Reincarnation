using UnityEngine;
using UnityEngine.Serialization;

public class AvatarVRIKController : MonoBehaviour
{
    [Header("Fontes XR")]
    [FormerlySerializedAs("cameraVR")]
    public Transform cameraCabeca;

    [Tooltip("Objeto que deve receber o ajuste da visao. Normalmente e o Camera Offset do XR Origin.")]
    public Transform cameraOffsetRoot;

    [FormerlySerializedAs("maoEsquerdaVR")]
    public Transform controleEsquerdo;

    [FormerlySerializedAs("maoDireitaVR")]
    public Transform controleDireito;

    [Header("Alvos do Avatar")]
    [FormerlySerializedAs("ossoCabeca")]
    public Transform cabecaAvatar;

    [FormerlySerializedAs("maoEsquerdaOsso")]
    public Transform maoEsquerdaAvatar;

    [FormerlySerializedAs("maoDireitaOsso")]
    public Transform maoDireitaAvatar;

    [FormerlySerializedAs("raizAvatar")]
    public Transform corpoAvatar;

    [Header("Alvos dos Bracos")]
    public Transform ombroEsquerdoAvatar;
    public Transform bracoEsquerdoAvatar;
    public Transform antebracoEsquerdoAvatar;
    public Transform ombroDireitoAvatar;
    public Transform bracoDireitoAvatar;
    public Transform antebracoDireitoAvatar;

    [Header("Ajustes da Visao")]
    public bool ajustarPosicaoCamera = true;
    public bool cameraSegueCabecaAvatar = true;
    public Vector3 offsetLocalCamera = Vector3.zero;

    [Header("Ajustes da Cabeca")]
    public bool suavizarCabeca = true;
    public Vector3 offsetRotacaoCabeca = Vector3.zero;

    [Header("Ajustes do Corpo")]
    public Vector3 offsetCorpo = new Vector3(0f, -0.9f, 0f);
    public bool moverCorpo = true;
    public bool corpoGiraNoY = true;

    [Header("Ajustes das Maos")]
    public bool moverMaos = true;
    public bool suavizarMaos;
    public Vector3 offsetPosicaoMaoEsquerda = Vector3.zero;
    public Vector3 offsetRotacaoMaoEsquerda = Vector3.zero;
    public Vector3 offsetPosicaoMaoDireita = Vector3.zero;
    public Vector3 offsetRotacaoMaoDireita = Vector3.zero;
    public bool alinharDedosComMira;
    [Range(-180f, 180f)] public float giroPalmaEsquerda;
    [Range(-180f, 180f)] public float giroPalmaDireita;
    private Quaternion baseMiraEsquerda, baseMiraDireita;
    private bool temBaseEsquerda, temBaseDireita;

#if UNITY_EDITOR
    [Header("Diagnóstico das mãos no Editor")]
    [SerializeField] private bool mostrarEixosDasMaos;
#endif

    [Header("Ajustes dos Bracos")]
    public bool moverBracos = true;
    public bool suavizarBracos = true;
    [Range(0f, 1f)] public float pesoOmbro = 0.35f;
    [Range(0f, 1f)] public float pesoBraco = 0.75f;
    [Range(0f, 1f)] public float pesoAntebraco = 1f;
    public bool acompanharOmbros = true;
    public bool travarPosicaoOmbros = true;
    [Range(0f, 45f)] public float limiteRotacaoOmbroGraus = 20f;

    [Header("IK exclusivo do Player Corpo Inteiro")]
    public bool usarIKBracoCorpoInteiro = false;
    [Range(0f, 1f)] public float pesoTorcaoAntebraco = 0.6f;
    [Range(0f, 1f)] public float pesoTorcaoBraco = 0.25f;
    [Range(0f, 180f)] public float limiteTorcaoAntebracoGraus = 90f;
    [Range(0f, 180f)] public float limiteTorcaoBracoGraus = 45f;
    [Range(0f, 0.99f)] public float inicioAcompanhamentoOmbro = 0.85f;
    [Range(0f, 90f)] public float limiteOmbroAlcanceGraus = 25f;
    [Min(0f)] public float velocidadeOmbro = 10f;
    [Range(1f, 1.5f)] public float alongamentoMaximo = 1.1f;
    [Tooltip("Limita o pulso ao alcance do braço quando o controle passa do comprimento do modelo.")]
    public bool limitarPosicaoMaoAoAlcance;
    public Vector3 direcaoCotoveloLocal = new Vector3(0.35f, -1f, -0.4f);

    [Header("Suavizacao")]
    [Tooltip("0 = instantaneo.")]
    public float suavizacao = 16f;

    private Vector3 posicaoLocalInicialCameraOffset;
    private bool posicaoLocalInicialCameraOffsetCapturada;
    private Vector3 deslocamentoCameraMundoAtual;
    private Vector3 eixoLocalOmbroEsquerdo = Vector3.forward;
    private Vector3 eixoLocalBracoEsquerdo = Vector3.forward;
    private Vector3 eixoLocalAntebracoEsquerdo = Vector3.forward;
    private Vector3 eixoLocalOmbroDireito = Vector3.forward;
    private Vector3 eixoLocalBracoDireito = Vector3.forward;
    private Vector3 eixoLocalAntebracoDireito = Vector3.forward;
    private bool eixoOmbroEsquerdoValido;
    private bool eixoBracoEsquerdoValido;
    private bool eixoAntebracoEsquerdoValido;
    private bool eixoOmbroDireitoValido;
    private bool eixoBracoDireitoValido;
    private bool eixoAntebracoDireitoValido;
    private bool eixosNaturaisBracosCapturados;
    private Vector3 localOmbroEsquerdoNatural;
    private Vector3 localBracoEsquerdoNatural;
    private Vector3 localAntebracoEsquerdoNatural;
    private Vector3 localMaoEsquerdaNatural;
    private Vector3 localOmbroDireitoNatural;
    private Vector3 localBracoDireitoNatural;
    private Vector3 localAntebracoDireitoNatural;
    private Vector3 localMaoDireitaNatural;
    private Quaternion rotacaoLocalOmbroEsquerdoNatural = Quaternion.identity;
    private Quaternion rotacaoLocalOmbroDireitoNatural = Quaternion.identity;
    private float comprimentoBracoEsquerdoSuperior;
    private float comprimentoBracoEsquerdoInferior;
    private float comprimentoBracoDireitoSuperior;
    private float comprimentoBracoDireitoInferior;
    private bool poseNaturalBracoEsquerdoCapturada;
    private bool poseNaturalBracoDireitoCapturada;

    // Separate rest-pose state keeps the legacy solver and its serialized fields unchanged.
    private sealed class PoseBracoCompleto
    {
        public readonly Transform ombro, braco, antebraco, mao;
        public readonly Vector3 posOmbro, posBraco, posAntebraco, posMao;
        public readonly Quaternion rotOmbro, rotBraco, rotAntebraco, rotMao;
        public Quaternion ombroSuavizado;

        public PoseBracoCompleto(Transform o, Transform b, Transform a, Transform m)
        {
            ombro = o; braco = b; antebraco = a; mao = m;
            posOmbro = o != null ? o.localPosition : Vector3.zero;
            rotOmbro = o != null ? o.localRotation : Quaternion.identity;
            posBraco = b.localPosition; posAntebraco = a.localPosition; posMao = m.localPosition;
            rotBraco = b.localRotation; rotAntebraco = a.localRotation; rotMao = m.localRotation;
            ombroSuavizado = rotOmbro;
        }

        public void Restaurar()
        {
            if (ombro != null) { ombro.localPosition = posOmbro; ombro.localRotation = rotOmbro; }
            braco.localPosition = posBraco; braco.localRotation = rotBraco;
            antebraco.localPosition = posAntebraco; antebraco.localRotation = rotAntebraco;
            mao.localPosition = posMao; mao.localRotation = rotMao;
        }
    }

    private PoseBracoCompleto poseCompletaEsquerda, poseCompletaDireita;
    private Transform raizXR;
    public bool animarPassosVR;
    [Range(0.3f, 1f)] public float larguraBasePassosVR = 1f;
    [Tooltip("Fração da largura em repouso usada durante a caminhada.")]
    [Range(0.5f, 1f)] public float larguraAoAndarVR = 1f;
    private PassosAvatarVR passos;
    internal Transform CanelaEsquerda { get; private set; }
    internal Transform CanelaDireita { get; private set; }
    internal Transform Quadril { get; private set; }
    [SerializeField] private GameObject modeloArmaduraVestida;
    [SerializeField] private GameObject modeloAvatarReferencia;
    internal GameObject ModeloArmaduraVestida => modeloArmaduraVestida;
    internal GameObject ModeloAvatarReferencia => modeloAvatarReferencia;
    private Vector3 olhosLocaisDoModelo;
    private Quaternion rotacaoInicialCabecaNoModelo = Quaternion.identity;

    private void Awake()
    {
        if (usarIKBracoCorpoInteiro)
            ConfigurarRigCorpoInteiro();
        if (usarIKBracoCorpoInteiro && corpoAvatar != null)
        {
            Transform ce = ProcurarFilhoPorNome(corpoAvatar, "Coxa E", "LeftUpLeg");
            Transform cd = ProcurarFilhoPorNome(corpoAvatar, "Coxa D", "RightUpLeg");
            if (ce != null && cd != null)
            {
                for (Transform ancestral = ce.parent; ancestral != null && ancestral != corpoAvatar; ancestral = ancestral.parent)
                {
                    if (!cd.IsChildOf(ancestral)) continue;
                    Quadril = ancestral;
                    break;
                }
            }
            Transform je = ProcurarFilhoPorNome(ce, "Canela E", "LeftLeg");
            Transform jd = ProcurarFilhoPorNome(cd, "Canela D", "RightLeg");
            CanelaEsquerda = je;
            CanelaDireita = jd;
            Transform pe = ProcurarFilhoPorNome(je, "Pe E", "LeftFoot");
            Transform pd = ProcurarFilhoPorNome(jd, "Pe D", "RightFoot");
            if (animarPassosVR && pe != null && pd != null)
                passos = new PassosAvatarVR(corpoAvatar, ce, je, pe, cd, jd, pd, larguraBasePassosVR, larguraAoAndarVR);
            else if (animarPassosVR)
                Debug.LogWarning("Passos VR: confira os ossos de coxa, canela e pé dos dois lados.", this);
        }
        CapturarPosicaoInicialCameraOffset();
        ConfigurarBracosAutomaticamente();
        if (usarIKBracoCorpoInteiro && alinharDedosComMira)
        {
            temBaseEsquerda = CapturarBaseMao(maoEsquerdaAvatar, true, out baseMiraEsquerda);
            temBaseDireita = CapturarBaseMao(maoDireitaAvatar, false, out baseMiraDireita);
        }
        CapturarPoseNaturalBracos();
        CapturarEixosNaturaisBracos();
    }

    private void LateUpdate()
    {
        if (cameraCabeca == null)
            return;

        AtualizarDeslocamentoCameraAtual();

        if (moverCorpo)
            AtualizarCorpo();

        passos?.Atualizar(Time.deltaTime);

        AtualizarCabecaComOffsetOlhos();
        AtualizarOffsetCamera();

        if (moverBracos && usarIKBracoCorpoInteiro)
        {
            AtualizarBracoCompleto(poseCompletaEsquerda, controleEsquerdo, offsetPosicaoMaoEsquerda, offsetRotacaoMaoEsquerda, true);
            AtualizarBracoCompleto(poseCompletaDireita, controleDireito, offsetPosicaoMaoDireita, offsetRotacaoMaoDireita, false);
        }
        else if (moverBracos)
        {
            AtualizarBracos();

            if (moverMaos)
                AtualizarRotacaoMaos();
        }
        else if (moverMaos)
        {
            AtualizarMaos();
        }
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!mostrarEixosDasMaos || !usarIKBracoCorpoInteiro)
            return;

        DesenharDiagnosticoMao(controleEsquerdo, maoEsquerdaAvatar, offsetPosicaoMaoEsquerda, offsetRotacaoMaoEsquerda);
        DesenharDiagnosticoMao(controleDireito, maoDireitaAvatar, offsetPosicaoMaoDireita, offsetRotacaoMaoDireita);
    }

    private void DesenharDiagnosticoMao(Transform controle, Transform mao, Vector3 offsetPosicao, Vector3 offsetRotacao)
    {
        if (controle == null)
            return;

        Color corAnterior = Gizmos.color;
        DesenharEixos(controle.position, controle.rotation, 0.18f);
        Vector3 alvo = ObterPosicaoComOffset(controle, offsetPosicao);
        DesenharEixos(alvo, RotacaoPulso(controle, offsetRotacao, controle == controleEsquerdo), 0.12f);
        if (mao != null)
        {
            DesenharEixos(mao.position, mao.rotation, 0.07f);
            Gizmos.color = Color.white;
            Gizmos.DrawLine(alvo, mao.position);
        }
        Gizmos.color = corAnterior;
    }

    private static void DesenharEixos(Vector3 posicao, Quaternion rotacao, float comprimento)
    {
        Gizmos.color = Color.red;
        Gizmos.DrawRay(posicao, rotacao * Vector3.right * comprimento);
        Gizmos.color = Color.green;
        Gizmos.DrawRay(posicao, rotacao * Vector3.up * comprimento);
        Gizmos.color = Color.blue;
        Gizmos.DrawRay(posicao, rotacao * Vector3.forward * comprimento);
    }
#endif

    public void OffsetVisao(Vector3 novoOffsetCamera)
    {
        offsetLocalCamera = novoOffsetCamera;
    }

    [ContextMenu("Capturar Posicao Atual da Camera Como Base")]
    public void CapturarPosicaoInicialCameraOffset()
    {
        Transform alvoOffset = ObterAlvoOffsetCamera();
        if (alvoOffset == null)
            return;

        posicaoLocalInicialCameraOffset = alvoOffset.localPosition;
        posicaoLocalInicialCameraOffsetCapturada = true;
    }

    private void AtualizarOffsetCamera()
    {
        if (usarIKBracoCorpoInteiro || !ajustarPosicaoCamera)
            return;

        Transform alvoOffset = ObterAlvoOffsetCamera();
        if (alvoOffset == null)
            return;

        if (!posicaoLocalInicialCameraOffsetCapturada)
            CapturarPosicaoInicialCameraOffset();

        if (cameraSegueCabecaAvatar && cabecaAvatar != null)
        {
            Vector3 posicaoCameraDesejada = cabecaAvatar.TransformPoint(offsetLocalCamera);
            alvoOffset.position += posicaoCameraDesejada - cameraCabeca.position;
        }
        else
        {
            alvoOffset.localPosition = posicaoLocalInicialCameraOffset + offsetLocalCamera;
        }

        AtualizarDeslocamentoCameraAtual();
    }

    private void AtualizarDeslocamentoCameraAtual()
    {
        deslocamentoCameraMundoAtual = Vector3.zero;

        Transform alvoOffset = ObterAlvoOffsetCamera();
        if (alvoOffset == null)
            return;

        if (!posicaoLocalInicialCameraOffsetCapturada)
            CapturarPosicaoInicialCameraOffset();

        Vector3 offsetLocalAplicado = alvoOffset.localPosition - posicaoLocalInicialCameraOffset;

        deslocamentoCameraMundoAtual = alvoOffset.parent != null
            ? alvoOffset.parent.TransformVector(offsetLocalAplicado)
            : offsetLocalAplicado;
    }

    private Transform ObterAlvoOffsetCamera()
    {
        if (cameraOffsetRoot != null)
            return cameraOffsetRoot;

        return cameraCabeca != null ? cameraCabeca.parent : null;
    }

    private void AtualizarCabecaComOffsetOlhos()
    {
        if (cabecaAvatar == null)
            return;

        Quaternion alvoRot = cameraCabeca.rotation * Quaternion.Euler(offsetRotacaoCabeca);
        if (usarIKBracoCorpoInteiro)
            alvoRot *= rotacaoInicialCabecaNoModelo;
        AplicarRotacao(cabecaAvatar, alvoRot, suavizarCabeca);
    }

    private void AtualizarMaos()
    {
        if (maoEsquerdaAvatar != null && controleEsquerdo != null)
        {
            Vector3 alvoPos = ObterPosicaoComOffset(controleEsquerdo, offsetPosicaoMaoEsquerda);
            Quaternion alvoRot = controleEsquerdo.rotation * Quaternion.Euler(offsetRotacaoMaoEsquerda);
            AplicarPose(maoEsquerdaAvatar, alvoPos, alvoRot, suavizarMaos);
        }

        if (maoDireitaAvatar != null && controleDireito != null)
        {
            Vector3 alvoPos = ObterPosicaoComOffset(controleDireito, offsetPosicaoMaoDireita);
            Quaternion alvoRot = controleDireito.rotation * Quaternion.Euler(offsetRotacaoMaoDireita);
            AplicarPose(maoDireitaAvatar, alvoPos, alvoRot, suavizarMaos);
        }
    }

    private void AtualizarRotacaoMaos()
    {
        if (maoEsquerdaAvatar != null && controleEsquerdo != null)
        {
            Quaternion alvoRot = controleEsquerdo.rotation * Quaternion.Euler(offsetRotacaoMaoEsquerda);
            AplicarRotacao(maoEsquerdaAvatar, alvoRot, suavizarMaos);
        }

        if (maoDireitaAvatar != null && controleDireito != null)
        {
            Quaternion alvoRot = controleDireito.rotation * Quaternion.Euler(offsetRotacaoMaoDireita);
            AplicarRotacao(maoDireitaAvatar, alvoRot, suavizarMaos);
        }
    }

    private void AtualizarBracos()
    {
        if (!eixosNaturaisBracosCapturados)
            CapturarEixosNaturaisBracos();

        if (!poseNaturalBracoEsquerdoCapturada || !poseNaturalBracoDireitoCapturada)
            CapturarPoseNaturalBracos();

        bool esquerdoAtualizado = AtualizarBracoIKLado(
            ombroEsquerdoAvatar,
            bracoEsquerdoAvatar,
            antebracoEsquerdoAvatar,
            maoEsquerdaAvatar,
            controleEsquerdo,
            offsetPosicaoMaoEsquerda,
            localOmbroEsquerdoNatural,
            localBracoEsquerdoNatural,
            localAntebracoEsquerdoNatural,
            localMaoEsquerdaNatural,
            rotacaoLocalOmbroEsquerdoNatural,
            comprimentoBracoEsquerdoSuperior,
            comprimentoBracoEsquerdoInferior,
            poseNaturalBracoEsquerdoCapturada,
            eixoLocalOmbroEsquerdo,
            eixoLocalBracoEsquerdo,
            eixoLocalAntebracoEsquerdo,
            eixoOmbroEsquerdoValido,
            eixoBracoEsquerdoValido,
            eixoAntebracoEsquerdoValido
        );

        bool direitoAtualizado = AtualizarBracoIKLado(
            ombroDireitoAvatar,
            bracoDireitoAvatar,
            antebracoDireitoAvatar,
            maoDireitaAvatar,
            controleDireito,
            offsetPosicaoMaoDireita,
            localOmbroDireitoNatural,
            localBracoDireitoNatural,
            localAntebracoDireitoNatural,
            localMaoDireitaNatural,
            rotacaoLocalOmbroDireitoNatural,
            comprimentoBracoDireitoSuperior,
            comprimentoBracoDireitoInferior,
            poseNaturalBracoDireitoCapturada,
            eixoLocalOmbroDireito,
            eixoLocalBracoDireito,
            eixoLocalAntebracoDireito,
            eixoOmbroDireitoValido,
            eixoBracoDireitoValido,
            eixoAntebracoDireitoValido
        );

        if (moverMaos)
        {
            if (!esquerdoAtualizado && maoEsquerdaAvatar != null && controleEsquerdo != null)
            {
                Vector3 alvoPos = ObterPosicaoComOffset(controleEsquerdo, offsetPosicaoMaoEsquerda);
                Quaternion alvoRot = controleEsquerdo.rotation * Quaternion.Euler(offsetRotacaoMaoEsquerda);
                AplicarPose(maoEsquerdaAvatar, alvoPos, alvoRot, suavizarMaos);
            }

            if (!direitoAtualizado && maoDireitaAvatar != null && controleDireito != null)
            {
                Vector3 alvoPos = ObterPosicaoComOffset(controleDireito, offsetPosicaoMaoDireita);
                Quaternion alvoRot = controleDireito.rotation * Quaternion.Euler(offsetRotacaoMaoDireita);
                AplicarPose(maoDireitaAvatar, alvoPos, alvoRot, suavizarMaos);
            }
        }
    }

    private bool CapturarBaseMao(Transform mao, bool esquerda, out Quaternion baseMira)
    {
        baseMira = Quaternion.identity;
        if (mao == null) return false;
        string lado = esquerda ? "LeftHand" : "RightHand";
        Transform indicador = ProcurarFilhoPorNome(mao, lado + "Index1");
        Transform ponta = ProcurarFilhoPorNome(mao, lado + "Index3", lado + "Index2");
        Transform minimo = ProcurarFilhoPorNome(mao, lado + "Pinky1");
        Transform dedos = ponta != null ? ponta : ProcurarFilhoPorNome(mao, esquerda ? "Dedos E" : "Dedo D", lado + "Middle1");
        if (dedos == null) return false;
        Vector3 frente = mao.InverseTransformDirection(dedos.position - (indicador != null && ponta != null ? indicador.position : mao.position));
        if (frente.sqrMagnitude < 0.00000001f) return false;
        Quaternion original = Quaternion.Euler(esquerda ? offsetRotacaoMaoEsquerda : offsetRotacaoMaoDireita);
        baseMira = Quaternion.FromToRotation(original * frente, Vector3.forward) * original;
        if (indicador != null && minimo != null)
        {
            Vector3 acima = mao.InverseTransformDirection(indicador.position - minimo.position);
            if (Vector3.Cross(frente.normalized, acima).sqrMagnitude > 0.00000001f)
                baseMira = Quaternion.Inverse(Quaternion.LookRotation(frente, acima));
        }
        return true;
    }

    private Quaternion RotacaoPulso(Transform controle, Vector3 offset, bool esquerda)
    {
        Quaternion baseLocal = Quaternion.Euler(offset);
        if (alinharDedosComMira && (esquerda ? temBaseEsquerda : temBaseDireita))
            baseLocal = esquerda ? baseMiraEsquerda : baseMiraDireita;
        float giro = esquerda ? giroPalmaEsquerda : giroPalmaDireita;
        return controle.rotation * Quaternion.AngleAxis(giro, Vector3.forward) * baseLocal;
    }

    private void AtualizarBracoCompleto(PoseBracoCompleto pose, Transform controle,
        Vector3 offsetPosicao, Vector3 offsetRotacao, bool esquerdo)
    {
        if (pose == null || controle == null || !controle.gameObject.activeInHierarchy) return;
        Vector3 alvo = ObterPosicaoComOffset(controle, offsetPosicao);
        Quaternion rotacaoAlvo = RotacaoPulso(controle, offsetRotacao, esquerdo);
        pose.Restaurar();

        float superior = Vector3.Distance(pose.braco.position, pose.antebraco.position);
        float inferior = Vector3.Distance(pose.antebraco.position, pose.mao.position);
        float alcance = superior + inferior;
        if (superior < 0.0001f || inferior < 0.0001f) return;

        if (pose.ombro != null)
        {
            Quaternion desejada = pose.rotOmbro;
            Vector3 eixo = pose.braco.position - pose.ombro.position;
            Vector3 direcao = alvo - pose.ombro.position;
            if (acompanharOmbros && eixo.sqrMagnitude > 0.000001f && direcao.sqrMagnitude > 0.000001f)
            {
                float t = Mathf.InverseLerp(Mathf.Clamp(inicioAcompanhamentoOmbro, 0f, 0.99f) * alcance,
                    alcance, Vector3.Distance(pose.braco.position, alvo));
                float limite = Mathf.Max(0f, limiteOmbroAlcanceGraus) * Mathf.Clamp01(pesoOmbro) * Mathf.SmoothStep(0f, 1f, t);
                Quaternion mundo = Quaternion.RotateTowards(pose.ombro.rotation,
                    Quaternion.FromToRotation(eixo, direcao) * pose.ombro.rotation, limite);
                desejada = pose.ombro.parent != null ? Quaternion.Inverse(pose.ombro.parent.rotation) * mundo : mundo;
            }
            float fator = velocidadeOmbro <= 0f ? 1f : 1f - Mathf.Exp(-velocidadeOmbro * Time.deltaTime);
            pose.ombroSuavizado = Quaternion.Slerp(pose.ombroSuavizado, desejada, fator);
            pose.ombro.localRotation = pose.ombroSuavizado;
        }

        Vector3 raiz = pose.braco.position;
        Vector3 delta = alvo - raiz;
        float distancia = delta.magnitude;
        Vector3 direcaoMao = distancia > 0.000001f ? delta / distancia : pose.braco.right;
        float escala = Mathf.Clamp(distancia / alcance, 1f, Mathf.Clamp(alongamentoMaximo, 1f, 1.5f));
        pose.antebraco.localPosition = pose.posAntebraco * escala;
        pose.mao.localPosition = pose.posMao * escala;
        superior *= escala; inferior *= escala;

        float resolvida = Mathf.Clamp(distancia, Mathf.Abs(superior - inferior) + 0.000001f, superior + inferior);
        Vector3 alvoPulso = limitarPosicaoMaoAoAlcance ? raiz + direcaoMao * resolvida : alvo;
        Vector3 polo = direcaoCotoveloLocal;
        if (esquerdo) polo.x = -polo.x;
        Transform referencia = corpoAvatar != null ? corpoAvatar : transform;
        Vector3 dobra = Vector3.ProjectOnPlane(referencia.TransformDirection(polo), direcaoMao);
        if (dobra.sqrMagnitude < 0.000001f)
            dobra = Vector3.ProjectOnPlane(referencia.forward, direcaoMao);
        if (dobra.sqrMagnitude < 0.000001f)
            dobra = Vector3.ProjectOnPlane(referencia.right, direcaoMao);
        dobra.Normalize();
        float x = (superior * superior - inferior * inferior + resolvida * resolvida) / (2f * resolvida);
        Vector3 cotovelo = raiz + direcaoMao * x + dobra * Mathf.Sqrt(Mathf.Max(0f, superior * superior - x * x));
        ApontarSegmento(pose.braco, pose.antebraco, cotovelo);
        ApontarSegmento(pose.antebraco, pose.mao, alvoPulso);

        if (!moverMaos) return;

        // Measure wrist twist relative to the solved rest pose, including calibration.
        Vector3 eixoAntebraco = (pose.mao.position - pose.antebraco.position).normalized;
        Quaternion diferenca = rotacaoAlvo * Quaternion.Inverse(pose.mao.rotation);
        float projecao = Vector3.Dot(new Vector3(diferenca.x, diferenca.y, diferenca.z), eixoAntebraco);
        float torcao = projecao * projecao + diferenca.w * diferenca.w < 0.000001f
            ? 0f : Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(projecao, diferenca.w) * Mathf.Rad2Deg);
        float torcaoBraco = Mathf.Clamp(torcao * Mathf.Clamp01(pesoTorcaoBraco),
            -Mathf.Max(0f, limiteTorcaoBracoGraus), Mathf.Max(0f, limiteTorcaoBracoGraus));
        float torcaoAntebraco = Mathf.Clamp(torcao * Mathf.Clamp01(pesoTorcaoAntebraco),
            -Mathf.Max(0f, limiteTorcaoAntebracoGraus), Mathf.Max(0f, limiteTorcaoAntebracoGraus));
        Quaternion baseAntebraco = pose.antebraco.rotation;
        Vector3 eixoBraco = (pose.antebraco.position - pose.braco.position).normalized;
        pose.braco.rotation = Quaternion.AngleAxis(torcaoBraco, eixoBraco) * pose.braco.rotation;
        // Cancel inherited upper-arm twist so the two configured shares are independent.
        pose.antebraco.rotation = Quaternion.AngleAxis(torcaoAntebraco, eixoAntebraco) * baseAntebraco;
        pose.mao.SetPositionAndRotation(alvoPulso, rotacaoAlvo);
    }

    private static void ApontarSegmento(Transform osso, Transform ponta, Vector3 alvo)
    {
        Vector3 atual = ponta.position - osso.position;
        Vector3 desejada = alvo - osso.position;
        if (atual.sqrMagnitude > 0.00000001f && desejada.sqrMagnitude > 0.00000001f)
            osso.rotation = Quaternion.FromToRotation(atual, desejada) * osso.rotation;
    }

    private bool AtualizarBracoIKLado(
        Transform ombro,
        Transform braco,
        Transform antebraco,
        Transform mao,
        Transform controle,
        Vector3 offsetPosicaoMao,
        Vector3 localOmbroNatural,
        Vector3 localBracoNatural,
        Vector3 localAntebracoNatural,
        Vector3 localMaoNatural,
        Quaternion rotacaoLocalOmbroNatural,
        float comprimentoSuperior,
        float comprimentoInferior,
        bool poseNaturalCapturada,
        Vector3 eixoOmbro,
        Vector3 eixoBraco,
        Vector3 eixoAntebraco,
        bool eixoOmbroValido,
        bool eixoBracoValido,
        bool eixoAntebracoValido
    )
    {
        if (braco == null || antebraco == null || mao == null || controle == null || !poseNaturalCapturada)
            return false;

        RestaurarPoseNaturalBraco(braco, antebraco, mao, localBracoNatural, localAntebracoNatural, localMaoNatural);

        Vector3 posicaoAlvoMao = ObterPosicaoComOffset(controle, offsetPosicaoMao);

        AplicarAcompanhamentoOmbroLimitado(ombro, posicaoAlvoMao, eixoOmbro, eixoOmbroValido, localOmbroNatural, rotacaoLocalOmbroNatural);

        Vector3 raizBraco = braco.position;
        Vector3 direcaoAlvo = posicaoAlvoMao - raizBraco;
        float distanciaAlvo = direcaoAlvo.magnitude;
        float alcanceTotal = comprimentoSuperior + comprimentoInferior;

        if (distanciaAlvo < 0.0001f || alcanceTotal < 0.0001f)
            return false;

        Vector3 direcaoMao = direcaoAlvo / distanciaAlvo;
        float distanciaResolvida = Mathf.Clamp(distanciaAlvo, 0.0001f, alcanceTotal * 0.999f);
        Vector3 direcaoDobra = CalcularDirecaoDobraCotovelo(raizBraco, posicaoAlvoMao, antebraco.position);

        float x = (comprimentoSuperior * comprimentoSuperior - comprimentoInferior * comprimentoInferior + distanciaResolvida * distanciaResolvida) / (2f * distanciaResolvida);
        float yQuadrado = Mathf.Max(0f, comprimentoSuperior * comprimentoSuperior - x * x);
        float y = Mathf.Sqrt(yQuadrado);
        Vector3 posicaoCotoveloAlvo = raizBraco + direcaoMao * x + direcaoDobra * y;

        AplicarDirecionamentoOsso(braco, posicaoCotoveloAlvo, eixoBraco, eixoBracoValido, pesoBraco);
        AplicarDirecionamentoOsso(antebraco, posicaoAlvoMao, eixoAntebraco, eixoAntebracoValido, pesoAntebraco);

        return true;
    }

    private void AplicarAcompanhamentoOmbroLimitado(
        Transform ombro,
        Vector3 posicaoAlvoMao,
        Vector3 eixoLocalNatural,
        bool eixoValido,
        Vector3 localOmbroNatural,
        Quaternion rotacaoLocalOmbroNatural
    )
    {
        if (ombro == null)
            return;

        if (travarPosicaoOmbros)
            ombro.localPosition = localOmbroNatural;

        if (!acompanharOmbros || !eixoValido || pesoOmbro <= 0f || limiteRotacaoOmbroGraus <= 0f)
        {
            AplicarRotacaoLocal(ombro, rotacaoLocalOmbroNatural, suavizarBracos);
            return;
        }

        Vector3 direcaoAlvo = posicaoAlvoMao - ombro.position;
        if (direcaoAlvo.sqrMagnitude < 0.000001f)
            return;

        Quaternion rotacaoMundoNatural = ombro.parent != null
            ? ombro.parent.rotation * rotacaoLocalOmbroNatural
            : rotacaoLocalOmbroNatural;

        Vector3 eixoNaturalMundo = rotacaoMundoNatural * eixoLocalNatural;
        if (eixoNaturalMundo.sqrMagnitude < 0.000001f)
            return;

        Quaternion delta = Quaternion.FromToRotation(eixoNaturalMundo.normalized, direcaoAlvo.normalized);
        Quaternion rotacaoMundoDesejada = delta * rotacaoMundoNatural;
        Quaternion rotacaoMundoLimitada = Quaternion.RotateTowards(rotacaoMundoNatural, rotacaoMundoDesejada, limiteRotacaoOmbroGraus);
        Quaternion rotacaoMundoComPeso = Quaternion.Slerp(rotacaoMundoNatural, rotacaoMundoLimitada, Mathf.Clamp01(pesoOmbro));
        Quaternion rotacaoLocalAlvo = ombro.parent != null
            ? Quaternion.Inverse(ombro.parent.rotation) * rotacaoMundoComPeso
            : rotacaoMundoComPeso;

        AplicarRotacaoLocal(ombro, rotacaoLocalAlvo, suavizarBracos);
    }

    private void AplicarDirecionamentoOsso(Transform osso, Vector3 posicaoAlvo, Vector3 eixoLocalNatural, bool eixoValido, float peso)
    {
        if (osso == null || !eixoValido || peso <= 0f)
            return;

        Vector3 direcaoAlvo = posicaoAlvo - osso.position;
        if (direcaoAlvo.sqrMagnitude < 0.000001f)
            return;

        Vector3 eixoAtual = osso.TransformDirection(eixoLocalNatural);
        if (eixoAtual.sqrMagnitude < 0.000001f)
            return;

        Quaternion delta = Quaternion.FromToRotation(eixoAtual.normalized, direcaoAlvo.normalized);
        Quaternion rotacaoAlvo = delta * osso.rotation;
        Quaternion rotacaoComPeso = Quaternion.Slerp(osso.rotation, rotacaoAlvo, Mathf.Clamp01(peso));

        AplicarRotacao(osso, rotacaoComPeso, suavizarBracos);
    }

    private void AtualizarCorpo()
    {
        if (corpoAvatar == null)
            return;

        if (usarIKBracoCorpoInteiro && raizXR != null)
        {
            AtualizarModeloCorpoInteiro();
            return;
        }

        Vector3 posicaoCameraSemOffsetVisual = cameraCabeca.position - deslocamentoCameraMundoAtual;
        Vector3 alvoPos = posicaoCameraSemOffsetVisual + offsetCorpo;
        Quaternion alvoRot = corpoAvatar.rotation;

        if (corpoGiraNoY)
        {
            Vector3 forward = cameraCabeca.forward;
            forward.y = 0f;

            if (forward.sqrMagnitude > 0.0001f)
                alvoRot = Quaternion.LookRotation(forward.normalized, Vector3.up);
        }

        AplicarPose(corpoAvatar, alvoPos, alvoRot, true);
    }

    private void AtualizarModeloCorpoInteiro()
    {
        // O HMD controla a direcao e a posicao horizontal do modelo. O piso vem do XR Origin.
        if (cameraCabeca.position.y - raizXR.position.y < 0.3f) return;

        Quaternion rotacao = corpoAvatar.rotation;
        Vector3 frente = Vector3.ProjectOnPlane(cameraCabeca.forward, Vector3.up);
        if (corpoGiraNoY && frente.sqrMagnitude > 0.0001f)
            rotacao = Quaternion.LookRotation(frente, Vector3.up);

        Vector3 olhos = corpoAvatar.TransformVector(olhosLocaisDoModelo);
        olhos = rotacao * (Quaternion.Inverse(corpoAvatar.rotation) * olhos);
        Vector3 posicao = cameraCabeca.position - olhos;
        posicao.y = raizXR.position.y;
        AplicarPose(corpoAvatar, posicao, rotacao, true);
    }

    private Vector3 ObterPosicaoComOffset(Transform fonte, Vector3 offsetLocal)
    {
        return offsetLocal.sqrMagnitude > 0.0000001f
            ? fonte.TransformPoint(offsetLocal)
            : fonte.position;
    }

    [ContextMenu("Recapturar Pose Natural dos Bracos")]
    public void CapturarPoseNaturalBracos()
    {
        poseCompletaEsquerda = bracoEsquerdoAvatar != null && antebracoEsquerdoAvatar != null && maoEsquerdaAvatar != null
            ? new PoseBracoCompleto(ombroEsquerdoAvatar, bracoEsquerdoAvatar, antebracoEsquerdoAvatar, maoEsquerdaAvatar) : null;
        poseCompletaDireita = bracoDireitoAvatar != null && antebracoDireitoAvatar != null && maoDireitaAvatar != null
            ? new PoseBracoCompleto(ombroDireitoAvatar, bracoDireitoAvatar, antebracoDireitoAvatar, maoDireitaAvatar) : null;
        poseNaturalBracoEsquerdoCapturada = CapturarPoseNaturalBracoLado(
            ombroEsquerdoAvatar,
            bracoEsquerdoAvatar,
            antebracoEsquerdoAvatar,
            maoEsquerdaAvatar,
            out localOmbroEsquerdoNatural,
            out localBracoEsquerdoNatural,
            out localAntebracoEsquerdoNatural,
            out localMaoEsquerdaNatural,
            out rotacaoLocalOmbroEsquerdoNatural,
            out comprimentoBracoEsquerdoSuperior,
            out comprimentoBracoEsquerdoInferior
        );

        poseNaturalBracoDireitoCapturada = CapturarPoseNaturalBracoLado(
            ombroDireitoAvatar,
            bracoDireitoAvatar,
            antebracoDireitoAvatar,
            maoDireitaAvatar,
            out localOmbroDireitoNatural,
            out localBracoDireitoNatural,
            out localAntebracoDireitoNatural,
            out localMaoDireitaNatural,
            out rotacaoLocalOmbroDireitoNatural,
            out comprimentoBracoDireitoSuperior,
            out comprimentoBracoDireitoInferior
        );
    }

    private bool CapturarPoseNaturalBracoLado(
        Transform ombro,
        Transform braco,
        Transform antebraco,
        Transform mao,
        out Vector3 localOmbroNatural,
        out Vector3 localBracoNatural,
        out Vector3 localAntebracoNatural,
        out Vector3 localMaoNatural,
        out Quaternion rotacaoLocalOmbroNatural,
        out float comprimentoSuperior,
        out float comprimentoInferior
    )
    {
        localOmbroNatural = ombro != null ? ombro.localPosition : Vector3.zero;
        localBracoNatural = braco != null ? braco.localPosition : Vector3.zero;
        localAntebracoNatural = antebraco != null ? antebraco.localPosition : Vector3.zero;
        localMaoNatural = mao != null ? mao.localPosition : Vector3.zero;
        rotacaoLocalOmbroNatural = ombro != null ? ombro.localRotation : Quaternion.identity;
        comprimentoSuperior = 0f;
        comprimentoInferior = 0f;

        if (braco == null || antebraco == null || mao == null)
            return false;

        comprimentoSuperior = Vector3.Distance(braco.position, antebraco.position);
        comprimentoInferior = Vector3.Distance(antebraco.position, mao.position);

        return comprimentoSuperior > 0.0001f && comprimentoInferior > 0.0001f;
    }

    private void RestaurarPoseNaturalBraco(
        Transform braco,
        Transform antebraco,
        Transform mao,
        Vector3 localBracoNatural,
        Vector3 localAntebracoNatural,
        Vector3 localMaoNatural
    )
    {
        braco.localPosition = localBracoNatural;
        antebraco.localPosition = localAntebracoNatural;
        mao.localPosition = localMaoNatural;
    }

    private Vector3 CalcularDirecaoDobraCotovelo(Vector3 raizBraco, Vector3 posicaoAlvoMao, Vector3 posicaoAntebraco)
    {
        Vector3 direcaoMao = posicaoAlvoMao - raizBraco;
        if (direcaoMao.sqrMagnitude < 0.000001f)
            return Vector3.down;

        Vector3 direcaoNormalizada = direcaoMao.normalized;
        Vector3 direcaoDobra = Vector3.ProjectOnPlane(posicaoAntebraco - raizBraco, direcaoNormalizada);

        if (direcaoDobra.sqrMagnitude < 0.000001f)
        {
            Vector3 referenciaBaixo = corpoAvatar != null ? -corpoAvatar.up : Vector3.down;
            direcaoDobra = Vector3.ProjectOnPlane(referenciaBaixo, direcaoNormalizada);
        }

        if (direcaoDobra.sqrMagnitude < 0.000001f)
            direcaoDobra = Vector3.ProjectOnPlane(Vector3.forward, direcaoNormalizada);

        return direcaoDobra.sqrMagnitude > 0.000001f ? direcaoDobra.normalized : Vector3.down;
    }

    [ContextMenu("Recapturar Eixos Naturais dos Bracos")]
    public void CapturarEixosNaturaisBracos()
    {
        eixoOmbroEsquerdoValido = CapturarEixoLocalOsso(ombroEsquerdoAvatar, bracoEsquerdoAvatar, out eixoLocalOmbroEsquerdo);
        eixoBracoEsquerdoValido = CapturarEixoLocalOsso(bracoEsquerdoAvatar, antebracoEsquerdoAvatar, out eixoLocalBracoEsquerdo);
        eixoAntebracoEsquerdoValido = CapturarEixoLocalOsso(antebracoEsquerdoAvatar, maoEsquerdaAvatar, out eixoLocalAntebracoEsquerdo);

        eixoOmbroDireitoValido = CapturarEixoLocalOsso(ombroDireitoAvatar, bracoDireitoAvatar, out eixoLocalOmbroDireito);
        eixoBracoDireitoValido = CapturarEixoLocalOsso(bracoDireitoAvatar, antebracoDireitoAvatar, out eixoLocalBracoDireito);
        eixoAntebracoDireitoValido = CapturarEixoLocalOsso(antebracoDireitoAvatar, maoDireitaAvatar, out eixoLocalAntebracoDireito);

        eixosNaturaisBracosCapturados = true;
    }

    private bool CapturarEixoLocalOsso(Transform osso, Transform referencia, out Vector3 eixoLocal)
    {
        eixoLocal = Vector3.forward;

        if (osso == null || referencia == null)
            return false;

        Vector3 direcaoMundo = referencia.position - osso.position;
        if (direcaoMundo.sqrMagnitude < 0.000001f)
            return false;

        eixoLocal = osso.InverseTransformDirection(direcaoMundo.normalized);
        return eixoLocal.sqrMagnitude > 0.000001f;
    }

    private void ConfigurarRigCorpoInteiro()
    {
        var origem = GetComponentInParent<Unity.XR.CoreUtils.XROrigin>();
        if (origem == null) return;
        raizXR = origem.transform;
        if (cameraCabeca == null && origem.Camera != null)
            cameraCabeca = origem.Camera.transform;

        if (corpoAvatar == null) corpoAvatar = transform;
        if (cabecaAvatar == null) cabecaAvatar = ProcurarFilhoPorNome(corpoAvatar, "Head", "Cabeca");
        if (maoEsquerdaAvatar == null) maoEsquerdaAvatar = ProcurarFilhoPorNome(corpoAvatar, "Mao E", "LeftHand", "Mao Esquerda");
        if (maoDireitaAvatar == null) maoDireitaAvatar = ProcurarFilhoPorNome(corpoAvatar, "Mao D", "RightHand", "Mao Direita");

        // O prefab renomeia os ossos principais do modelo importado.
        if (ombroEsquerdoAvatar == null) ombroEsquerdoAvatar = ProcurarFilhoPorNome(corpoAvatar, "Ombro E");
        if (bracoEsquerdoAvatar == null) bracoEsquerdoAvatar = ProcurarFilhoPorNome(corpoAvatar, "Braco E");
        if (antebracoEsquerdoAvatar == null) antebracoEsquerdoAvatar = ProcurarFilhoPorNome(corpoAvatar, "AnteBraco E");
        if (ombroDireitoAvatar == null) ombroDireitoAvatar = ProcurarFilhoPorNome(corpoAvatar, "Ombro D");
        if (bracoDireitoAvatar == null) bracoDireitoAvatar = ProcurarFilhoPorNome(corpoAvatar, "Braco D");
        if (antebracoDireitoAvatar == null) antebracoDireitoAvatar = ProcurarFilhoPorNome(corpoAvatar, "AnteBraco D");

        Transform olhoEsq = ProcurarFilhoPorNome(corpoAvatar, "LeftEye");
        Transform olhoDir = ProcurarFilhoPorNome(corpoAvatar, "RightEye");
        if (cabecaAvatar != null)
        {
            Vector3 olhos = olhoEsq != null && olhoDir != null
                ? (olhoEsq.position + olhoDir.position) * 0.5f : cabecaAvatar.position;
            olhosLocaisDoModelo = corpoAvatar.InverseTransformPoint(olhos);
            rotacaoInicialCabecaNoModelo = Quaternion.Inverse(corpoAvatar.rotation) * cabecaAvatar.rotation;
        }

        if (origem.TryGetComponent(out AvatarBody avatar))
        {
            avatar.cabecaAvatar = cabecaAvatar;
            avatar.maoEsquerdaAvatar = maoEsquerdaAvatar;
            avatar.maoDireitaAvatar = maoDireitaAvatar;
            Transform peito = ProcurarFilhoPorNome(corpoAvatar, "Peitoral", "Spine2", "UpperChest", "Peito");
            avatar.corpoAvatar = peito != null ? peito : corpoAvatar;
        }
    }

    private void ConfigurarBracosAutomaticamente()
    {
        Transform raiz = corpoAvatar != null ? corpoAvatar : transform;

        if (ombroEsquerdoAvatar == null)
            ombroEsquerdoAvatar = ProcurarFilhoPorNome(raiz, "Ombro Esquerdo", "ombro esquerdo", "ombro_l", "ombrol", "leftshoulder", "leftclavicle");

        if (bracoEsquerdoAvatar == null)
            bracoEsquerdoAvatar = ProcurarFilhoPorNome(raiz, "Braco Esquerdo", "braco esquerdo", "LeftArm", "UpperArm_L");

        if (antebracoEsquerdoAvatar == null)
            antebracoEsquerdoAvatar = ProcurarFilhoPorNome(raiz, "Antebraco Esquerdo", "Ante braco Esquerdo", "antebraco esquerdo", "LeftForeArm", "ForeArm_L");

        if (ombroDireitoAvatar == null)
            ombroDireitoAvatar = ProcurarFilhoPorNome(raiz, "Ombro Direito", "ombro direito", "ombro_r", "ombror", "rightshoulder", "rightclavicle");

        if (bracoDireitoAvatar == null)
            bracoDireitoAvatar = ProcurarFilhoPorNome(raiz, "Braco Direito", "braco direito", "RightArm", "UpperArm_R");

        if (antebracoDireitoAvatar == null)
            antebracoDireitoAvatar = ProcurarFilhoPorNome(raiz, "Antebraco Direito", "Ante braco Direito", "antebraco direito", "RightForeArm", "ForeArm_R");
    }

    private Transform ProcurarFilhoPorNome(Transform raiz, params string[] nomes)
    {
        if (raiz == null || nomes == null)
            return null;

        foreach (Transform filho in raiz.GetComponentsInChildren<Transform>(true))
        {
            foreach (string nome in nomes)
            {
                if (string.Equals(filho.name, nome, System.StringComparison.OrdinalIgnoreCase))
                    return filho;
                if (usarIKBracoCorpoInteiro &&
                    filho.name.StartsWith("mixamorig", System.StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(filho.name.Substring("mixamorig".Length).TrimStart(':', '_', ' '),
                        nome, System.StringComparison.OrdinalIgnoreCase))
                    return filho;
            }
        }

        return null;
    }

    private void AplicarPose(Transform alvo, Vector3 posicao, Quaternion rotacao, bool suavizar)
    {
        if (!suavizar || suavizacao <= 0f)
        {
            alvo.SetPositionAndRotation(posicao, rotacao);
            return;
        }

        float fator = Time.deltaTime * suavizacao;
        alvo.position = Vector3.Lerp(alvo.position, posicao, fator);
        alvo.rotation = Quaternion.Slerp(alvo.rotation, rotacao, fator);
    }

    private void AplicarRotacao(Transform alvo, Quaternion rotacao, bool suavizar)
    {
        if (!suavizar || suavizacao <= 0f)
        {
            alvo.rotation = rotacao;
            return;
        }

        alvo.rotation = Quaternion.Slerp(alvo.rotation, rotacao, Time.deltaTime * suavizacao);
    }

    private void AplicarRotacaoLocal(Transform alvo, Quaternion rotacaoLocal, bool suavizar)
    {
        if (!suavizar || suavizacao <= 0f)
        {
            alvo.localRotation = rotacaoLocal;
            return;
        }

        alvo.localRotation = Quaternion.Slerp(alvo.localRotation, rotacaoLocal, Time.deltaTime * suavizacao);
    }
}
