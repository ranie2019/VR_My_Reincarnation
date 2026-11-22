using UnityEngine;
using UnityEngine.SceneManagement;

// Projétil do inimigo: voo reto, sem perseguição e sem a lógica de magia do cajado.
public sealed class EspiritoBolaDeFogo : MonoBehaviour, IDano
{
    private GameObject dono;
    private Transform alvo;
    private Vector3 direcao;
    private float dano, velocidade, restante, vida;
    private bool iniciado, finalizado;
    private readonly RaycastHit[] hits = new RaycastHit[64];
    private readonly Collider[] overlaps = new Collider[32];
    private const float Raio = 0.16f;
    public float ObterDano() => dano;
    public GameObject ObterDono() => dono != null ? dono : gameObject;

    public void Inicializar(GameObject origem, Transform jogador, Vector3 destino, float valorDano, float rapidez, float alcance)
    {
        dono = origem; alvo = jogador; dano = Mathf.Max(0f, valorDano);
        velocidade = Mathf.Max(0.1f, rapidez); restante = Mathf.Max(0.1f, alcance);
        vida = restante / velocidade + 1f;
        direcao = (destino - transform.position).normalized;
        if (direcao.sqrMagnitude < 0.001f) direcao = transform.forward;
        transform.rotation = Quaternion.LookRotation(direcao);
        iniciado = true;
    }

    private void Update() { if (iniciado && !finalizado) Avancar(Time.deltaTime); }
    private bool Ignorar(Collider c)
    {
        if (c == null || c.transform.IsChildOf(transform) || c.transform == transform) return true;
        if (dono != null && (c.transform == dono.transform || c.transform.IsChildOf(dono.transform))) return true;
        if (Escudo.IgnorarNoAtaque(c, alvo)) return true;
        return c.isTrigger && c.GetComponentInParent<StatusPlayer>() == null && c.GetComponentInParent<Escudo>() == null;
    }

    private void Avancar(float dt)
    {
        if (finalizado || !iniciado) return;
        vida -= dt;
        if (vida <= 0f || restante <= 0f) { Finalizar(); return; }
        float passo = Mathf.Min(restante, velocidade * Mathf.Max(0f, dt));
        var fisica = gameObject.scene.GetPhysicsScene();
        int n = fisica.OverlapSphere(transform.position, Raio, overlaps, ~0, QueryTriggerInteraction.Collide);
        if (n == overlaps.Length) { Finalizar(); return; }
        // Em contato inicial, obstáculos/escudos têm prioridade sobre o corpo do jogador.
        Collider contato = null;
        int prioridade = 0;
        for (int i = 0; i < n; i++)
        {
            var c = overlaps[i]; if (Ignorar(c)) continue;
            int atual = c.GetComponentInParent<Escudo>() != null ? 2 : c.GetComponentInParent<StatusPlayer>() != null ? 1 : 3;
            if (atual > prioridade) { contato = c; prioridade = atual; }
        }
        if (contato != null) { Impactar(contato); return; }
        n = fisica.SphereCast(transform.position, Raio, direcao, hits, passo, ~0, QueryTriggerInteraction.Collide);
        if (n == hits.Length) { Finalizar(); return; }
        float menor = float.PositiveInfinity;
        for (int i = 0; i < n; i++)
        {
            if (Ignorar(hits[i].collider) || hits[i].distance >= menor) continue;
            menor = hits[i].distance; contato = hits[i].collider;
        }
        if (contato != null) { transform.position += direcao * Mathf.Max(0f, menor); Impactar(contato); return; }
        transform.position += direcao * passo; restante -= passo;
    }

    private void Impactar(Collider contato)
    {
        if (finalizado) return;
        finalizado = true; // Evita dano repetido por vários colliders do mesmo jogador.
        var status = contato.GetComponentInParent<StatusPlayer>();
        if (alvo != null && Escudo.TentarInterceptarGolpe(contato, ObterDono(), alvo, dano, out float restanteDano))
        {
            status = alvo.GetComponentInParent<StatusPlayer>() ?? alvo.GetComponentInChildren<StatusPlayer>(true);
            if (status != null && restanteDano > 0f) status.ReceberDano(restanteDano, ObterDono());
        }
        else if (status != null) status.ReceberDano(dano, ObterDono());
        Finalizar();
    }

    private void Finalizar()
    {
        finalizado = true;
        gameObject.SetActive(false);
        if (Application.isPlaying) Destroy(gameObject);
    }
}
