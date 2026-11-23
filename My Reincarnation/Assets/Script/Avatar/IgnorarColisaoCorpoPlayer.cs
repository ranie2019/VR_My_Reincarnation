using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Impede que o CharacterController do player colida com colisores que fazem parte dele
/// (slots do inventario, areas de retirada por laser, equipamentos e itens segurados).
///
/// Problema que corrige: o CharacterController empurrava o proprio corpo para cima ("subida infinita"),
/// porque colisores solidos filhos do player (ex.: "AreaRetiradaLaserSlot", criada com isTrigger = false
/// em SlotInventario) ficam sempre sobrepostos a capsula e se movem junto com ela.
///
/// Nao altera nenhum outro script, prefab ou cena: se adiciona sozinho no CharacterController do XR Origin
/// ao carregar a cena. Raycasts dos lasers continuam acertando os colisores normalmente.
/// </summary>
[DefaultExecutionOrder(-50)]
[DisallowMultipleComponent]
public class IgnorarColisaoCorpoPlayer : MonoBehaviour
{
    [Header("Varredura")]
    [Tooltip("Intervalo, em segundos, para reaplicar a regra em colisores criados/ativados em tempo de execucao.")]
    [SerializeField] private float intervaloVarredura = 0.2f;

    [Tooltip("Tambem ignora colisores de itens segurados ou guardados em sockets (espada, escudo, itens nos slots).")]
    [SerializeField] private bool incluirItensSegurados = true;

    private CharacterController controlador;
    private float proximaVarredura;

    private readonly List<Collider> colisoresTemp = new List<Collider>(128);
    private readonly List<XRBaseInteractor> interactorsTemp = new List<XRBaseInteractor>(16);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CriarNoPlayer()
    {
        XROrigin[] origens = FindObjectsByType<XROrigin>(FindObjectsSortMode.None);
        for (int i = 0; i < origens.Length; i++)
        {
            XROrigin origem = origens[i];
            if (origem == null)
                continue;

            CharacterController cc = origem.GetComponentInParent<CharacterController>();
            if (cc == null)
                cc = origem.GetComponentInChildren<CharacterController>(true);
            if (cc == null)
                continue;

            if (cc.GetComponent<IgnorarColisaoCorpoPlayer>() == null)
                cc.gameObject.AddComponent<IgnorarColisaoCorpoPlayer>();
        }
    }

    private void OnEnable()
    {
        controlador = GetComponent<CharacterController>();
        proximaVarredura = 0f;
    }

    private void LateUpdate()
    {
        if (controlador == null)
            return;

        if (Time.unscaledTime < proximaVarredura)
            return;

        proximaVarredura = Time.unscaledTime + Mathf.Max(0.05f, intervaloVarredura);
        Varrer();
    }

    private void Varrer()
    {
        // 1) Todos os colisores solidos que sao filhos do player.
        transform.GetComponentsInChildren(true, colisoresTemp);
        IgnorarLista();

        if (!incluirItensSegurados)
            return;

        // 2) Itens segurados pelas maos ou guardados em sockets (nao sao filhos do player).
        transform.GetComponentsInChildren(true, interactorsTemp);
        for (int i = 0; i < interactorsTemp.Count; i++)
        {
            XRBaseInteractor interactor = interactorsTemp[i];
            if (interactor == null)
                continue;

            var selecionados = interactor.interactablesSelected;
            for (int j = 0; j < selecionados.Count; j++)
            {
                var item = selecionados[j];
                if (item == null || item.transform == null)
                    continue;

                item.transform.GetComponentsInChildren(true, colisoresTemp);
                IgnorarLista();
            }
        }
    }

    private void IgnorarLista()
    {
        for (int i = 0; i < colisoresTemp.Count; i++)
        {
            Collider alvo = colisoresTemp[i];
            if (alvo == null || alvo == controlador || alvo.isTrigger || !alvo.gameObject.activeInHierarchy)
                continue;

            Physics.IgnoreCollision(controlador, alvo, true);
        }
    }
}
