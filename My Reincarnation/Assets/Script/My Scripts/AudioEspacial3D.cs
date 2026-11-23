using UnityEngine;

/// <summary>
/// Configuração padrão de áudio 3D do My Reincarnation.
///
/// - Todo AudioSource vira 3D (Spatial Blend = 1) com rolloff Linear, para o som chegar a zero
///   na Max Distance (no rolloff Logarítmico do Unity o som nunca chega a zero).
/// - Min Distance e Max Distance são os do próprio AudioSource: ajuste direto no Inspector,
///   objeto por objeto. Só quando o AudioSource ainda está com o Max Distance padrão do Unity (500)
///   é que recebem o padrão abaixo (5 m e 20 m).
/// </summary>
public static class AudioEspacial3D
{
    public const float DistanciaMinimaPadrao = 5f;
    public const float DistanciaMaximaPadrao = 20f;

    // Max Distance padrão que o Unity coloca em um AudioSource novo, ainda não ajustado.
    private const float DistanciaMaximaPadraoUnity = 500f;

    public static void Configurar(AudioSource fonte)
    {
        if (fonte == null)
            return;

        if (fonte.spatialBlend != 1f)
            fonte.spatialBlend = 1f;

        if (fonte.rolloffMode != AudioRolloffMode.Linear)
            fonte.rolloffMode = AudioRolloffMode.Linear;

        // Não mexe em quem já foi ajustado no Inspector.
        if (fonte.maxDistance >= DistanciaMaximaPadraoUnity)
        {
            fonte.minDistance = DistanciaMinimaPadrao;
            fonte.maxDistance = DistanciaMaximaPadrao;
        }
    }

    /// <summary>
    /// Substitui AudioSource.PlayClipAtPoint, que cria uma fonte 3D com distância máxima de 500 m.
    /// </summary>
    public static void TocarEmPonto(AudioClip clip, Vector3 posicao, float volume = 1f)
    {
        if (clip == null)
            return;

        GameObject objeto = new GameObject("AudioEmPonto3D");
        objeto.transform.position = posicao;

        AudioSource fonte = objeto.AddComponent<AudioSource>();
        fonte.clip = clip;
        fonte.volume = volume;
        fonte.playOnAwake = false;
        fonte.loop = false;
        Configurar(fonte);
        fonte.Play();

        Object.Destroy(objeto, clip.length + 0.1f);
    }
}
