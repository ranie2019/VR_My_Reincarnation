using UnityEditor;

[CustomEditor(typeof(EsperitoDeFogoIA))]
public sealed class EsperitoDeFogoIAEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));

        Bloco("Identidade e progressão", "nomeMonstro", "textoNomeMonstro", "nivelMonstro", "textoNivel", "atributosPorNivel");
        Bloco("Vida e barra de vida", "vidaMaxima", "vidaAtual", "tempoAnimacaoDano", "tempoParaDestruir",
            "barraVida", "canvasVida", "buscarBarraVidaAutomaticamente", "esconderCanvasAoMorrer");
        Bloco("Movimento", "velocidadePatrulha", "velocidadeRecuo", "distanciaMinimaPlayer", "margemRecuo");
        Bloco("Patrulha", "pontosPatrulha", "distanciaChegadaPonto", "tempoObservando");
        Bloco("Detecção", "tagPlayer", "distanciaVisao", "anguloVisao", "layerObstaculos", "tempoMemoriaJogador");
        Bloco("Combate", "distanciaAtaque", "cooldownAtaque", "danoAtaque", "tempoAnimacaoAtaque");
        Bloco("Bola de fogo", "pontoSaidaBolaDeFogo", "prefabBolaDeFogo", "velocidadeBolaDeFogo", "aumentoVelocidadeBolaPorNivel", "atrasoDisparo");
        var espirito = (EsperitoDeFogoIA)target;
        EditorGUILayout.LabelField("Dano efetivo da bola", espirito.DanoBolaDeFogoEfetivo.ToString("0.##"));
        EditorGUILayout.LabelField("Velocidade efetiva da bola", espirito.VelocidadeBolaDeFogoEfetiva.ToString("0.##") + " u/s");
        Bloco("Animação", "anim");
        Bloco("Áudio", "audioSource", "somAndar", "somAtacar", "somDano", "somMorrer",
            "volumeAndar", "volumeAtacar", "volumeDano", "volumeMorrer");

        serializedObject.ApplyModifiedProperties();
        EditorGUILayout.LabelField("XP ao morrer", ((EsperitoDeFogoIA)target).ExperienciaAoMorrer.ToString());
    }

    private void Bloco(string titulo, params string[] campos) =>
        FlechaEditor.DesenharBloco(serializedObject, titulo, campos);
}
