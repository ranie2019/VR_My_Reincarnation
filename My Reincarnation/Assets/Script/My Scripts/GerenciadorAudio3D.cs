using UnityEngine;

/// <summary>
/// Garante que todo AudioSource do jogo (player, monstros, armas, portas, UI, objetos criados em
/// tempo de execução) use o áudio 3D padrão de AudioEspacial3D. Criado automaticamente ao iniciar o jogo.
/// </summary>
public class GerenciadorAudio3D : MonoBehaviour
{
    private const float IntervaloVarredura = 1.5f;

    private static GerenciadorAudio3D instancia;
    private float proximaVarredura;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CriarAutomaticamente()
    {
        if (instancia != null)
            return;

        GameObject objeto = new GameObject("GerenciadorAudio3D");
        DontDestroyOnLoad(objeto);
        instancia = objeto.AddComponent<GerenciadorAudio3D>();
    }

    private void Awake()
    {
        if (instancia != null && instancia != this)
        {
            Destroy(gameObject);
            return;
        }

        instancia = this;
    }

    private void Start()
    {
        Varrer();
        proximaVarredura = Time.unscaledTime + IntervaloVarredura;
    }

    private void Update()
    {
        if (Time.unscaledTime < proximaVarredura)
            return;

        proximaVarredura = Time.unscaledTime + IntervaloVarredura;
        Varrer();
    }

    private static void Varrer()
    {
        AudioSource[] fontes = FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < fontes.Length; i++)
            AudioEspacial3D.Configurar(fontes[i]);
    }
}
