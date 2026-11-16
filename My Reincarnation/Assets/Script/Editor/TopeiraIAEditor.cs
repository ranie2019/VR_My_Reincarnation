using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(TopeiraIA), true)]
public class TopeiraIAEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));


        DesenharBloco("Identidade e progressão", "nomeMonstro", "textoNomeMonstro", "nivelMonstro", "textoNivel", "atributosPorNivel");
        DesenharBloco("Vida e barra de vida", "vidaMaxima", "vidaAtual", "tempoAnimacaoDano",
            "tempoParaMorrer", "imagemBarraVida", "canvasVida",
            "buscarBarraVidaAutomaticamente", "esconderCanvasAoMorrer");
        DesenharBloco("Movimento", "rb", "velocidadePatrulha", "velocidadePerseguicao", "ajustarCapsuleAoModelo",
            "velocidadeRotacao", "camadasSolo", "inclinacaoMaxima", "alturaSondaSolo", "toleranciaSolo",
            "quedaMaxima", "distanciaPassoSeguro", "tempoRotaBloqueada", "deslocamentoMinimo", "distanciaParada");
        DesenharBloco("Patrulha", "pontosPatrulha", "distanciaChegadaPonto", "tempoObservando",
            "gerarPontosAutomaticamente", "quantidadePontosAuto", "raioPatrulhaAuto");
        DesenharBloco("Detecção", "tagPlayer", "raioCampoVisao", "anguloCampoVisao", "layersObstaculo",
            "distanciaIniciarPerseguicao", "tempoMemoriaAlvo", "alturaOlhos", "pontoOlhos");
        DesenharBloco("Combate", "distanciaAtaque", "danoAtaque", "pontoOrigemAtaque", "alturaOrigemAtaque",
            "raioAtaque", "alcanceAtaque", "layersAtaque");
        DesenharBloco("Investida", "distanciaInvestida", "alturaInvestida", "duracaoInvestida", "atrasoInvestida",
            "duracaoAnimacaoAtaque", "cooldownAtaque", "raioVerificacaoColisaoInvestida",
            "layersBloqueioInvestida", "margemParedeInvestida");
        if (target is RaposaIA)
            DesenharBloco("Comportamento da raposa", "chanceAtaqueCauda", "chanceSentar");
        DesenharBloco("Animação", "animator");
        DesenharBloco("Áudio", "audioSource", "somAndar", "somAtacar", "somDano", "somMorrer",
            "volumeAndar", "volumeAtacar", "volumeDano", "volumeMorrer");
        DesenharBloco("Respawn", "idRespawnMonstro");

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Drops", EditorStyles.boldLabel);
            MonstroEditorUtil.DesenharDrop(serializedObject, "Chances do drop normal", "prefabsSpawnNormal", "chanceNada");
            MonstroEditorUtil.DesenharDrop(serializedObject, "Chances do drop de missão", "prefabsSpawnMissao", "chanceNadaMissao");
        }
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            EditorGUILayout.LabelField("XP ao morrer", (target is RaposaIA raposa ? raposa.ExperienciaAoMorrer : ((TopeiraIA)target).ExperienciaAoMorrer).ToString());
        DesenharBloco("Recompensa REIN", "darReinAoMorrer", "reinMinimo", "reinMaximo", "casasDecimaisSorteioRein");
        DesenharBloco("Gizmos", "desenharGizmos", "desenharGizmosSempre");

        serializedObject.ApplyModifiedProperties();
    }

    private void DesenharBloco(string titulo, params string[] campos) =>
        FlechaEditor.DesenharBloco(serializedObject, titulo, campos);
}

[CustomEditor(typeof(RaposaIA))]
public sealed class RaposaIAEditor : TopeiraIAEditor { }
