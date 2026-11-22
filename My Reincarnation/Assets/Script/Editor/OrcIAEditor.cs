using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(OrcIA))]
public sealed class OrcIAEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));

        Bloco("Identidade e progressão", "nomeMonstro", "textoNomeMonstro", "nivelMonstro", "textoNivel", "atributosPorNivel");
        Bloco("Vida e barra de vida", "vidaMaxima", "vidaAtual", "tempoAnimacaoDano", "tempoParaMorrer",
            "imagemBarraVida", "canvasVida", "buscarBarraVidaAutomaticamente", "esconderCanvasAoMorrer");
        Bloco("Movimento", "rb", "usarNavMeshAgent", "velocidadePatrulha", "velocidadePerseguicao");
        Bloco("Patrulha", "pontosPatrulha", "distanciaChegadaPonto", "tempoObservando",
            "gerarPontosAutomaticamente", "quantidadePontosAuto", "raioPatrulhaAuto");
        Bloco("Detecção", "tagPlayer", "raioCampoVisao", "anguloCampoVisao", "layersObstaculo",
            "alturaOlhos", "pontoOlhos");
        Bloco("Combate", "distanciaAtaque", "danoAtaque", "pontoOrigemAtaque", "alturaOrigemAtaque",
            "raioAtaque", "alcanceAtaque", "layersAtaque", "atrasoImpactoAtaque", "cooldownAtaque",
            "distanciaMaximaAtaque3", "cooldownAtaque3", "atrasoImpactoAtaque2", "atrasoImpactoAtaque3");
        Bloco("Animação", "animacao");
        Bloco("Animações integradas do Orc", "usarAnimacoesIntegradas", "boca", "cabeca", "machado", "projetil", "pontoBolaDeFogo");
        BotaoCriarPonto();
        Bloco("Áudio", "audioSource", "somAndar", "somAtacar", "somDano", "somMorrer",
            "volumeAndar", "volumeAtacar", "volumeDano", "volumeMorrer");
        Bloco("Respawn", "idRespawnMonstro");
        Bloco("Drops", "prefabsSpawnNormal", "prefabsSpawnMissao");

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Recompensa XP", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("multiplicadorExperienciaChefe"));
            serializedObject.ApplyModifiedProperties();
            EditorGUILayout.LabelField("XP ao morrer", ((OrcIA)target).ExperienciaAoMorrer.ToString());
        }

        Bloco("Recompensa REIN", "darReinAoMorrer", "reinMinimo", "reinMaximo", "casasDecimaisSorteioRein");
        Bloco("Gizmos", "desenharGizmos", "desenharGizmosSempre");
        serializedObject.ApplyModifiedProperties();
    }

    // Cria um filho "PontoBolaDeFogo" no Orc (na boca, se houver) e o liga ao campo. Use no prefab para valer em todos os Orcs.
    private void BotaoCriarPonto()
    {
        SerializedProperty prop = serializedObject.FindProperty("pontoBolaDeFogo");
        if (prop == null || prop.objectReferenceValue != null) return;

        EditorGUILayout.HelpBox("Sem ponto da bola de fogo: usa a Boca (ou um ponto a frente do Orc).", MessageType.Info);
        if (!GUILayout.Button("Criar ponto da bola de fogo")) return;

        OrcIA orc = (OrcIA)target;
        SerializedProperty boca = serializedObject.FindProperty("boca");
        Transform bocaT = boca != null ? boca.objectReferenceValue as Transform : null;

        GameObject ponto = new GameObject("PontoBolaDeFogo");
        Undo.RegisterCreatedObjectUndo(ponto, "Criar ponto da bola de fogo");
        ponto.transform.SetParent(bocaT != null ? bocaT : orc.transform, false);
        if (bocaT == null) ponto.transform.localPosition = new Vector3(0f, 1.4f, 0.6f);

        prop.objectReferenceValue = ponto.transform;
        serializedObject.ApplyModifiedProperties();
        EditorUtility.SetDirty(orc);
    }

    private void Bloco(string titulo, params string[] campos) =>
        FlechaEditor.DesenharBloco(serializedObject, titulo, campos);
}
