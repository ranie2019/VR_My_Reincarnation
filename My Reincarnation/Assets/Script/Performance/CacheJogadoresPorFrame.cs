using System.Collections.Generic;
using UnityEngine;

// Snapshot compartilhado somente durante um frame. Nao altera IA, fisica ou cooldowns.
public static class CacheJogadoresPorFrame
{
    private sealed class Entrada { public int frame = -1; public GameObject[] objetos; }
    private static readonly Dictionary<string, Entrada> entradas = new Dictionary<string, Entrada>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reiniciar() { entradas.Clear(); }

    public static GameObject[] Buscar(string tag)
    {
        // Gizmos no Editor nao podem manter um snapshot indefinidamente.
        if (!Application.isPlaying) return GameObject.FindGameObjectsWithTag(tag);
        if (!entradas.TryGetValue(tag, out Entrada entrada))
        {
            entrada = new Entrada();
            entradas.Add(tag, entrada);
        }
        if (entrada.frame != Time.frameCount)
        {
            // Se a tag for invalida, a excecao continua sendo tratada pelo chamador.
            entrada.objetos = GameObject.FindGameObjectsWithTag(tag);
            entrada.frame = Time.frameCount;
        }
        return entrada.objetos;
    }
}
