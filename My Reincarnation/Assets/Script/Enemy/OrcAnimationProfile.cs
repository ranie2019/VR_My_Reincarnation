using UnityEngine;

/// <summary>Optional integration used only by Orc_Teste_Novas. Original prefabs keep their behaviour.</summary>
[DisallowMultipleComponent]
public sealed class OrcAnimationProfile : MonoBehaviour
{
    [SerializeField] private Transform boca;
    [SerializeField] private Transform cabeca;
    [SerializeField] private Transform machado;
    [SerializeField] private BolaDeFogo projetil;
    private OrcIA ia;
    private Transform alvo;
    private string ataque;
    private float fimAtaque;
    private bool soproPendente;
    private bool soltouMachado;
    private Transform paiMachado;
    private Vector3 posicaoMachado, escalaMachado;
    private Quaternion rotacaoMachado;
    private Rigidbody corpoMachado;

    public bool BloquearOlhar => ataque == "Ataque2" && Time.time < fimAtaque;
    public bool EmAtaque => Time.time < fimAtaque;

    private void Awake()
    {
        ia = GetComponent<OrcIA>();
        if (machado == null) return;
        paiMachado = machado.parent;
        posicaoMachado = machado.localPosition;
        rotacaoMachado = machado.localRotation;
        escalaMachado = machado.localScale;
    }

    public void PrepararAtaque(string estado, Transform jogador, float duracao)
    {
        ataque = estado;
        alvo = jogador;
        fimAtaque = Time.time + duracao;
        soproPendente = estado == "Ataque3";
    }

    public void CancelarAtaque()
    {
        soproPendente = false;
        ataque = null;
        alvo = null;
        fimAtaque = 0f;
    }

    // AnimationEvent at the authored release pose. The guard consumes the event exactly once.
    public void EventoSoproOrc()
    {
        if (!soproPendente || ia == null || ia.Morto) return;
        soproPendente = false;
        ia.DispararSoproAnimado();
    }

    public void Disparar(Transform jogador, float alturaAlvo, float dano, float alcance, float raio, LayerMask camadas)
    {
        if (projetil == null || boca == null || jogador == null) return;
        Vector3 direcao = (jogador.position + Vector3.up * alturaAlvo - boca.position).normalized;
        var bola = Instantiate(projetil, boca.position, Quaternion.LookRotation(direcao));
        bola.Lancar(direcao, gameObject);
        bola.gameObject.AddComponent<OrcFireballFlight>().Iniciar(bola, gameObject, jogador,
            direcao, dano, alcance, raio, camadas);
    }

    private void LateUpdate()
    {
        if (ataque != "Ataque3" || !EmAtaque || alvo == null || cabeca == null || boca == null) return;
        Vector3 direcao = alvo.position + Vector3.up * 1.1f - boca.position;
        float pitch = -Mathf.Atan2(direcao.y, new Vector2(direcao.x, direcao.z).magnitude) * Mathf.Rad2Deg;
        cabeca.rotation = Quaternion.AngleAxis(Mathf.Clamp(pitch, -20f, 20f), transform.right) * cabeca.rotation;
    }

    public void EventoSoltarMachadoOrc()
    {
        if (ia == null || !ia.Morto || soltouMachado || machado == null) return;
        soltouMachado = true;
        machado.SetParent(null, true);
        corpoMachado = machado.GetComponent<Rigidbody>();
        if (corpoMachado == null) corpoMachado = machado.gameObject.AddComponent<Rigidbody>();
        corpoMachado.isKinematic = false;
        corpoMachado.useGravity = true;
        corpoMachado.mass = 5f;
        corpoMachado.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        foreach (var col in machado.GetComponentsInChildren<Collider>())
            foreach (var proprio in GetComponentsInChildren<Collider>())
                Physics.IgnoreCollision(col, proprio);
        corpoMachado.linearVelocity = transform.right * .45f;
        corpoMachado.angularVelocity = transform.forward * 1.8f;
    }

    public void Reiniciar()
    {
        CancelarAtaque();
        if (!soltouMachado || machado == null) return;
        corpoMachado.linearVelocity = Vector3.zero;
        corpoMachado.angularVelocity = Vector3.zero;
        corpoMachado.isKinematic = true;
        machado.SetParent(paiMachado, false);
        machado.localPosition = posicaoMachado;
        machado.localRotation = rotacaoMachado;
        machado.localScale = escalaMachado;
        soltouMachado = false;
    }

    private void OnDisable() => CancelarAtaque();
    private void OnDestroy()
    {
        // A brief debris lifetime avoids accumulating physics objects after repeated respawns.
        if (soltouMachado && machado != null) Destroy(machado.gameObject, 6f);
    }
}
