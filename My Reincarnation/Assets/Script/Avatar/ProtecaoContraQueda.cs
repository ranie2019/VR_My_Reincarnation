using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
[DefaultExecutionOrder(10000)]
public sealed class ProtecaoContraQueda : MonoBehaviour
{
    private const float MargemSolo = 0.12f;
    private const float PenetracaoMaxima = 0.4f;
    private const float QuedaForaDoMapa = 12f;
    private static readonly List<Terrain> terrenos = new List<Terrain>();
    private static int quadroDosTerrenos = -1;

    private readonly RaycastHit[] contatos = new RaycastHit[16];
    private CharacterController controlador;
    private Rigidbody corpo;
    private Collider volume;
    private NavMeshAgent agente;
    private Func<bool> estaMorto;
    private Vector3 origem;
    private Vector3 ultimoApoio;
    private bool temApoio;
    private float proximaSondagem;

    internal static void Instalar(GameObject ator, Rigidbody corpo = null, Func<bool> estaMorto = null)
    {
        if (!ator.TryGetComponent(out ProtecaoContraQueda protecao))
            protecao = ator.AddComponent<ProtecaoContraQueda>();

        protecao.controlador = ator.GetComponent<CharacterController>();
        protecao.corpo = corpo;
        protecao.agente = ator.GetComponent<NavMeshAgent>();
        protecao.estaMorto = estaMorto;
        protecao.volume = protecao.controlador;
        if (protecao.volume == null)
        {
            foreach (Collider candidato in ator.GetComponentsInChildren<Collider>(true))
            {
                if (candidato.isTrigger || candidato.attachedRigidbody != corpo) continue;
                protecao.volume = candidato;
                break;
            }
        }
    }

    private void OnEnable()
    {
        origem = transform.position;
        temApoio = false;
        proximaSondagem = 0f;
    }

    private void LateUpdate()
    {
        if (estaMorto?.Invoke() == true || (controlador != null && !controlador.enabled)) return;

        Vector3 posicao = corpo != null ? corpo.position : transform.position;
        float offsetPe = volume != null && volume.enabled
            ? volume.bounds.min.y - transform.position.y : 0f;
        float pe = posicao.y + offsetPe;
        bool temTerreno = TentarAlturaTerreno(posicao, out float alturaTerreno);

        if (temTerreno && pe < alturaTerreno - PenetracaoMaxima)
        {
            Vector3 retorno = temApoio ? ultimoApoio : posicao;
            if (TentarAlturaTerreno(retorno, out float alturaRetorno))
                retorno.y = Mathf.Max(retorno.y, alturaRetorno - offsetPe + MargemSolo);
            MoverPara(retorno);
            return;
        }

        float alturaReferencia = temApoio ? ultimoApoio.y : origem.y;
        if (!temTerreno && posicao.y < alturaReferencia - QuedaForaDoMapa &&
            !SondarApoio(new Vector3(posicao.x, pe + 0.25f, posicao.z), QuedaForaDoMapa * 2f, out _))
        {
            if (temApoio)
                MoverPara(ultimoApoio);
            else if (TentarAlturaTerreno(origem, out float alturaOrigem))
                MoverPara(new Vector3(origem.x, alturaOrigem - offsetPe + MargemSolo, origem.z));
            else if (SondarApoio(origem + Vector3.up * 2f, 8f, out float alturaSolo))
                MoverPara(new Vector3(origem.x, alturaSolo - offsetPe + MargemSolo, origem.z));
            return;
        }

        if (temTerreno && pe >= alturaTerreno - MargemSolo && pe <= alturaTerreno + MargemSolo)
        {
            SalvarApoio(posicao);
        }
        else if (Time.time >= proximaSondagem)
        {
            proximaSondagem = Time.time + 0.2f;
            if (SondarApoio(new Vector3(posicao.x, pe + 0.25f, posicao.z), 0.4f, out _))
                SalvarApoio(posicao);
        }
    }

    private void SalvarApoio(Vector3 posicao)
    {
        ultimoApoio = posicao;
        temApoio = true;
    }

    private static bool TentarAlturaTerreno(Vector3 posicao, out float altura)
    {
        if (quadroDosTerrenos != Time.frameCount)
        {
            terrenos.Clear();
            Terrain.GetActiveTerrains(terrenos);
            quadroDosTerrenos = Time.frameCount;
        }

        altura = float.NegativeInfinity;
        foreach (Terrain terreno in terrenos)
        {
            TerrainData dados = terreno.terrainData;
            if (dados == null || !terreno.TryGetComponent(out TerrainCollider colisao) || !colisao.enabled)
                continue;

            Vector3 local = posicao - terreno.transform.position;
            Vector3 tamanho = dados.size;
            if (local.x < 0f || local.x > tamanho.x || local.z < 0f || local.z > tamanho.z)
                continue;

            int resolucao = dados.holesResolution;
            int x = Mathf.Min((int)(local.x / tamanho.x * resolucao), resolucao - 1);
            int z = Mathf.Min((int)(local.z / tamanho.z * resolucao), resolucao - 1);
            if (resolucao > 0 && dados.IsHole(x, z)) continue;

            altura = Mathf.Max(altura, terreno.SampleHeight(posicao) + terreno.transform.position.y);
        }

        return !float.IsNegativeInfinity(altura);
    }

    private bool SondarApoio(Vector3 de, float distancia, out float altura)
    {
        altura = float.NegativeInfinity;
        int quantidade = Physics.RaycastNonAlloc(de, Vector3.down, contatos, distancia, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < quantidade; i++)
        {
            RaycastHit contato = contatos[i];
            Collider hit = contato.collider;
            if (hit == null || hit.attachedRigidbody != null || hit is CharacterController ||
                hit.transform.IsChildOf(transform) || contato.normal.y < 0.5f ||
                Physics.GetIgnoreLayerCollision(gameObject.layer, hit.gameObject.layer))
                continue;
            altura = Mathf.Max(altura, contato.point.y);
        }
        return !float.IsNegativeInfinity(altura);
    }

    private void MoverPara(Vector3 posicao)
    {
        if (agente != null && agente.isActiveAndEnabled && agente.isOnNavMesh && !agente.Warp(posicao))
            agente.enabled = false;

        // Desliga a cápsula durante o reposicionamento, mantendo as dimensões definidas no Inspector.
        if (controlador != null) controlador.enabled = false;
        transform.position = posicao;
        if (corpo != null)
        {
            corpo.position = posicao;
            if (!corpo.isKinematic)
            {
                Vector3 velocidade = corpo.linearVelocity;
                velocidade.y = 0f;
                corpo.linearVelocity = velocidade;
            }
        }
        if (controlador != null) controlador.enabled = true;
    }
}
