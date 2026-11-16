using System;
using UnityEngine;

/// <summary>Uses the existing fireball VFX, with a single player hit and bounded travel.</summary>
public sealed class OrcFireballFlight : MonoBehaviour
{
    private BolaDeFogo visual;
    private GameObject dono;
    private Transform alvo;
    private Vector3 direcao;
    private float dano, restante, raio;
    private LayerMask camadas;
    private bool terminou;
    private const float Velocidade = 12f;

    public void Iniciar(BolaDeFogo bola, GameObject origem, Transform jogador, Vector3 frente,
        float poder, float alcance, float raioColisao, LayerMask layers)
    {
        visual = bola; dono = origem; alvo = jogador; direcao = frente;
        dano = poder; restante = alcance; raio = raioColisao; camadas = layers;
        var rb = GetComponent<Rigidbody>();
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.useGravity = false;
        rb.constraints = RigidbodyConstraints.FreezeAll;
        // Swept queries own collision and damage; BolaDeFogo owns only the effects.
        foreach (var col in GetComponentsInChildren<Collider>()) col.enabled = false;
    }

    private void FixedUpdate()
    {
        if (terminou || visual == null) return;
        float passo = Mathf.Min(restante, Velocidade * Time.fixedDeltaTime);
        var hits = Physics.SphereCastAll(transform.position, raio, direcao, passo, camadas, QueryTriggerInteraction.Ignore);
        Array.Sort(hits, (a,b) => a.distance.CompareTo(b.distance));
        foreach (var hit in hits)
        {
            if (hit.collider.transform.IsChildOf(transform) ||
                (dono != null && hit.collider.transform.IsChildOf(dono.transform)) ||
                Escudo.IgnorarNoAtaque(hit.collider, alvo)) continue;
            transform.position += direcao * hit.distance;
            if (alvo != null)
            {
                var status = alvo.GetComponentInChildren<StatusPlayer>(true);
                if (Escudo.TentarInterceptarGolpe(hit.collider, dono, alvo, dano, out float restanteDano))
                {
                    if (status != null) status.TentarReceberDano(restanteDano, dono);
                }
                else if (hit.collider.transform.IsChildOf(alvo) && hit.collider.GetComponentInParent<Espada>() == null)
                {
                    if (status != null) status.TentarReceberDano(dano, dono);
                }
            }
            Terminar();
            return;
        }
        transform.position += direcao * passo;
        restante -= passo;
        if (restante <= .001f) Terminar();
    }

    private void Terminar()
    {
        terminou = true;
        visual.Explodir();
        enabled = false;
    }
}
