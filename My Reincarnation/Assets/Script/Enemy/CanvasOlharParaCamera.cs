using UnityEngine;

[DisallowMultipleComponent]
public class CanvasOlharParaCamera : MonoBehaviour
{
    [Header("Referencia")]
    [SerializeField] private Camera cameraAlvo;

    [Header("Busca Automatica")]
    [SerializeField] private bool buscarCameraAutomaticamente = true;
    [SerializeField] private bool buscarCameraLocalMultiplayer = true;
    [SerializeField] private string tagCameraLocal = "MainCamera";

    [Header("Configuracao")]
    [SerializeField] private bool olharParaCamera = true;
    [SerializeField] private bool inverterDirecao = false;
    [SerializeField] private bool manterVertical = true;

    private bool cameraAtribuidaNoInspector;
    private float proximaBusca;
    private Canvas canvasMundo;
    private bool ocultadoPorDistancia;

    private static Camera cameraPrincipal;
    private static int frameCameraPrincipal = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ReiniciarCameraPrincipal()
    {
        cameraPrincipal = null;
        frameCameraPrincipal = -1;
    }

    private void Awake()
    {
        if (TryGetComponent(out Canvas canvas) && canvas.renderMode == RenderMode.WorldSpace)
            canvasMundo = canvas;
        cameraAtribuidaNoInspector = cameraAlvo != null;
        if (cameraAlvo == null && buscarCameraAutomaticamente)
            BuscarCameraLocal();
    }

    private void OnEnable()
    {
        if (cameraAlvo == null && buscarCameraAutomaticamente)
            BuscarCameraLocal();
    }

    private void OnDisable() => RestaurarCanvas();

    private void LateUpdate()
    {
        if (!olharParaCamera)
        {
            RestaurarCanvas();
            return;
        }

        if (buscarCameraAutomaticamente && !cameraAtribuidaNoInspector)
            AtualizarCameraAlvo();

        if (canvasMundo != null && (ocultadoPorDistancia || canvasMundo.enabled) &&
            DesempenhoVisualVR.OcultarBarraInimigo(cameraAlvo, transform.position, ocultadoPorDistancia))
        {
            if (!ocultadoPorDistancia)
            {
                canvasMundo.enabled = false;
                ocultadoPorDistancia = true;
            }
            return;
        }

        if (cameraAlvo != null)
        {
            RotacionarParaCamera();
            CorrigirEspelhamento();
        }

        RestaurarCanvas();
    }

    private void RestaurarCanvas()
    {
        if (!ocultadoPorDistancia) return;
        if (canvasMundo != null) canvasMundo.enabled = true;
        ocultadoPorDistancia = false;
    }

    private static Camera ObterCameraPrincipal()
    {
        if (frameCameraPrincipal != Time.frameCount)
        {
            frameCameraPrincipal = Time.frameCount;
            cameraPrincipal = Camera.main;
        }
        return cameraPrincipal;
    }

    // Usa sempre a MainCamera atual (a camera do jogador). Evita ficar preso a uma camera errada
    // escolhida no inicio, quando a camera do XR ainda nao estava pronta.
    private void AtualizarCameraAlvo()
    {
        if (Time.unscaledTime < proximaBusca)
            return;
        proximaBusca = Time.unscaledTime + 0.5f;
        Camera principal = ObterCameraPrincipal();
        if (principal != null && principal.isActiveAndEnabled)
        {
            cameraAlvo = principal;
            return;
        }

        if (cameraAlvo != null && cameraAlvo.isActiveAndEnabled)
            return;

        BuscarCameraLocal();
    }

    // Se algum pai tiver escala negativa, o Canvas aparece espelhado: compensa invertendo o X local.
    private void CorrigirEspelhamento()
    {
        if (transform.localToWorldMatrix.determinant >= 0f)
            return;

        Vector3 escala = transform.localScale;
        escala.x = -escala.x;
        transform.localScale = escala;
    }

    private void BuscarCameraLocal()
    {
        if (buscarCameraLocalMultiplayer)
        {
            // Futuro multiplayer: atribua aqui, ou pelo Inspector, a camera local do cliente.
            // Este script deve rodar localmente em cada cliente; a rotacao visual do Canvas
            // nao deve ser sincronizada pela rede. Sincronize apenas vida/nivel do inimigo.
        }

        cameraAlvo = ObterCameraPrincipal();
        if (cameraAlvo != null)
            return;

        if (!string.IsNullOrWhiteSpace(tagCameraLocal))
        {
            GameObject cameraPorTag = ProcurarCameraPorTag();
            if (cameraPorTag != null && cameraPorTag.TryGetComponent(out Camera cameraEncontrada))
            {
                cameraAlvo = cameraEncontrada;
                return;
            }
        }

        // Fallback: qualquer camera ativa que renderize na tela (ignora cameras de espelho/RenderTexture).
        Camera[] cameras = Camera.allCameras;
        cameraAlvo = null;
        for (int i = 0; i < cameras.Length; i++)
        {
            if (cameras[i] != null && cameras[i].targetTexture == null)
            {
                cameraAlvo = cameras[i];
                break;
            }
        }
    }

    private GameObject ProcurarCameraPorTag()
    {
        try
        {
            return GameObject.FindGameObjectWithTag(tagCameraLocal);
        }
        catch (UnityException)
        {
            return null;
        }
    }

    private void RotacionarParaCamera()
    {
        Transform cameraTransform = cameraAlvo.transform;

        if (manterVertical)
        {
            Vector3 direcao = transform.position - cameraTransform.position;
            direcao.y = 0f;

            if (inverterDirecao)
                direcao = -direcao;

            if (direcao.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(direcao);

            return;
        }

        Vector3 forward = cameraTransform.rotation * Vector3.forward;
        if (inverterDirecao)
            forward = -forward;

        transform.LookAt(
            transform.position + forward,
            cameraTransform.rotation * Vector3.up);
    }
}
