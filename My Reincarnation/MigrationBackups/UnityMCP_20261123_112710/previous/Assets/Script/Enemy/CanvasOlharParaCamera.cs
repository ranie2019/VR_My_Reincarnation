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

    private void Awake()
    {
        cameraAtribuidaNoInspector = cameraAlvo != null;
        if (cameraAlvo == null && buscarCameraAutomaticamente)
            BuscarCameraLocal();
    }

    private void OnEnable()
    {
        if (cameraAlvo == null && buscarCameraAutomaticamente)
            BuscarCameraLocal();
    }

    private void LateUpdate()
    {
        if (!olharParaCamera)
            return;

        if (buscarCameraAutomaticamente && !cameraAtribuidaNoInspector)
            AtualizarCameraAlvo();

        if (cameraAlvo == null)
            return;

        RotacionarParaCamera();
        CorrigirEspelhamento();
    }

    // Usa sempre a MainCamera atual (a camera do jogador). Evita ficar preso a uma camera errada
    // escolhida no inicio, quando a camera do XR ainda nao estava pronta.
    private void AtualizarCameraAlvo()
    {
        Camera principal = Camera.main;
        if (principal != null && principal.isActiveAndEnabled)
        {
            cameraAlvo = principal;
            return;
        }

        if (cameraAlvo != null && cameraAlvo.isActiveAndEnabled)
            return;

        if (Time.unscaledTime < proximaBusca)
            return;

        proximaBusca = Time.unscaledTime + 0.5f;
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

        cameraAlvo = Camera.main;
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
