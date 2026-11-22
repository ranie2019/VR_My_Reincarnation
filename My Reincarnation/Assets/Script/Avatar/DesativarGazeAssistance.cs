using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Gaze;

/// <summary>
/// O Quest 2/3 nao tem eye tracking: o XRGazeAssistance fica sem transform de olhar e gera NullReference
/// a cada frame. Desativa o componente ao iniciar a cena.
/// </summary>
public static class DesativarGazeAssistance
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Desativar()
    {
        XRGazeAssistance[] lista = Object.FindObjectsByType<XRGazeAssistance>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < lista.Length; i++)
            if (lista[i] != null && lista[i].enabled)
                lista[i].enabled = false;
    }
}
