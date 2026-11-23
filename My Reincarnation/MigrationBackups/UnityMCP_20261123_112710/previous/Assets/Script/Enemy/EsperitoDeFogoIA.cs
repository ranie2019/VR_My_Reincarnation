using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;
using Random = UnityEngine.Random;


public class EsperitoDeFogoIA : MonoBehaviour, IDano
{
    public enum Estado
    {
        Parado,
        Patrulhando,
        Observando,
        Perseguindo,
        Atacando,
        Morto
    }

    [SerializeField] private float vidaMaxima = 80f;
    [SerializeField, Min(1)] private int nivelMonstro = 1;
    [SerializeField] private bool atributosPorNivel;
    [SerializeField] private string nomeMonstro = "Espírito de Fogo";
    [SerializeField] private TMP_Text textoNomeMonstro;
    [SerializeField] private TMP_Text textoNivel;
    [SerializeField] private float vidaAtual = 80f;
    [SerializeField, InspectorName("Imagem Barra Vida")] private Image barraVida;
    [SerializeField] private GameObject canvasVida;
    [SerializeField] private bool buscarBarraVidaAutomaticamente = true;
    [SerializeField] private bool esconderCanvasAoMorrer = true;

    [SerializeField] private Transform[] pontosPatrulha;
    [SerializeField] private float velocidadePatrulha = 2.0f;
    [SerializeField] private float distanciaChegadaPonto = 0.35f;
    [SerializeField] private float tempoObservando = 2f;

    [SerializeField] private string tagPlayer = "Player";
    [SerializeField] private float distanciaVisao = 10f;
    [SerializeField, Range(1f, 360f)] private float anguloVisao = 120f;
    [SerializeField] private LayerMask layerObstaculos;
    [SerializeField] private float tempoMemoriaJogador = 4f;

    [Tooltip("Dist�ncia em que o Esp�rito para de correr e come�a a atacar")]
    public float distanciaAtaque = 1.6f;

    [SerializeField] private float velocidadePerseguicao = 4.0f;
    [SerializeField] private float cooldownAtaque = 5f;
    [SerializeField] private float danoAtaque = 12f;
    [SerializeField] private float tempoAnimacaoAtaque = 0.85f;

    [SerializeField, InspectorName("Tempo Para Morrer")] private float tempoParaDestruir = 2f;

    [Tooltip("Id usado no RespawnMonstro e nas missoes. Crie uma configuracao com este id no RespawnMonstro.")]
    [SerializeField] private string idRespawnMonstro = "Espirito De Fogo";
    [Tooltip("Se o prefab nao tiver NavMeshAgent, cria um em tempo de execucao para nao atravessar paredes.")]
    [SerializeField] private bool criarNavMeshAgentSeAusente = true;


    [Header("Ataque a distancia")]
    [SerializeField] private Transform pontoSaidaBolaDeFogo;
    [SerializeField] private EspiritoBolaDeFogo prefabBolaDeFogo;
    [SerializeField, Min(0.5f)] private float distanciaMinimaPlayer = 6f;
    [SerializeField, Min(0.1f)] private float margemRecuo = 0.75f;
    [SerializeField, Min(0.1f)] private float velocidadeRecuo = 0.75f;
    [Tooltip("Velocidade da bola no nivel 1, ou velocidade fixa com Atributos Por Nivel desligado.")]
    [SerializeField, Min(0.1f)] private float velocidadeBolaDeFogo = 8f;
    [Tooltip("Acrescimo de velocidade do projetil por nivel acima do primeiro.")]
    [SerializeField, Min(0f)] private float aumentoVelocidadeBolaPorNivel = 0.35f;

    public float DanoBolaDeFogoEfetivo => atributosPorNivel
        ? SlimeIA.CalcularAtributoPorNivel(nivelMonstro, 5, 3)
        : Mathf.Max(0f, danoAtaque);

    public float VelocidadeBolaDeFogoEfetiva => Mathf.Max(0.1f, velocidadeBolaDeFogo) +
        (atributosPorNivel ? (Mathf.Max(1, nivelMonstro) - 1) * Mathf.Max(0f, aumentoVelocidadeBolaPorNivel) : 0f);
    [SerializeField, Min(0f)] private float atrasoDisparo = 0.35f;
    private bool recuando, movendo, projetilDisparado;
    private Vector3 destinoMovimento;
    private float velocidadeMovimento;
    private Rigidbody corpo;
    private SphereCollider esferaCorpo;

    // Internos
    private Transform player;
    private NavMeshAgent agent;
    private Estado estadoAtual = Estado.Parado;
    private int indicePontoAtual = -1;
    private float tempoRestanteObservando;
    private float timerMemoria;
    private float proximoAtaque;
    private float tempoRestanteAtaque;
    private bool viuJogador;
    private Vector3 ultimaPosicaoConhecida;
    private bool morto;
    public bool Morto => morto;
    public float VidaAtual => vidaAtual;
    public float VidaMaxima => vidaMaxima;

    public float ObterDano() => DanoBolaDeFogoEfetivo;
    public GameObject ObterDono() => gameObject;
    public Transform[] ObterPontosPatrulha() => pontosPatrulha;

    public void DefinirPontosPatrulha(Transform[] novosPontos)
    {
        pontosPatrulha = novosPontos;
        indicePontoAtual = -1;
        EscolherProximoPontoAleatorio();
    }

    /// <summary>Restaura o estado inicial depois que o RespawnMonstro instancia um novo Espirito.</summary>
    public void ReiniciarAposRespawn()
    {
        recuando = movendo = projetilDisparado = false;
        recompensa = new RecompensaExperiencia();
        morto = false;
        vidaAtual = vidaMaxima;
        viuJogador = false;
        timerMemoria = 0f;
        proximoAtaque = 0f;
        tempoRestanteAtaque = 0f;
        tempoRestanteObservando = 0f;
        fimAnimacaoDano = 0f;
        animacaoAtual = null;
        estadoAtual = Estado.Parado;

        if (agent != null)
        {
            agent.enabled = true;
            if (agent.isOnNavMesh) agent.isStopped = false;
        }
        if (canvasVida != null) canvasVida.SetActive(true);
        AtualizarBarraVida();

        EscolherProximoPontoAleatorio();
        MudarEstado(QuantidadePontosValidos() > 0 ? Estado.Patrulhando : Estado.Parado);
    }
    private RecompensaExperiencia recompensa = new RecompensaExperiencia();
    private GerenciadorMissoes gerenciadorMissoes;
    private readonly RaycastHit[] hitsAtaque = new RaycastHit[16];
    public int ExperienciaAoMorrer => RecompensaExperiencia.Calcular(nivelMonstro);

    private const float VelocidadeRotacao = 8f;
    private const float AlturaOlhos = 0.7f;

    protected void Awake()
    {
        if (atributosPorNivel)
        {
            vidaMaxima = SlimeIA.CalcularAtributoPorNivel(nivelMonstro, 5, 3);
            danoAtaque = SlimeIA.CalcularAtributoPorNivel(nivelMonstro, 5, 3);
            vidaAtual = vidaMaxima;
        }

        corpo = GetComponent<Rigidbody>();
        esferaCorpo = GetComponent<SphereCollider>();
        agent = GetComponent<NavMeshAgent>();
        if (agent == null && criarNavMeshAgentSeAusente)
            agent = gameObject.AddComponent<NavMeshAgent>();
        ConfigurarAnimacao();

        if (agent != null)
        {
            agent.updateRotation = false;
            agent.speed = velocidadePatrulha;
        }

        ConfigurarUIVida();
    }

    protected void Start()
    {
        vidaAtual = vidaMaxima;
        AtualizarBarraVida();

        GameObject p = GameObject.FindGameObjectWithTag(tagPlayer);
        if (p != null) player = p.transform;

        EscolherProximoPontoAleatorio();
        MudarEstado(QuantidadePontosValidos() > 0 ? Estado.Patrulhando : Estado.Parado);
    }

    protected void Update()
    {
        if (morto) return;
        if (Time.time < fimAnimacaoDano) { PararMovimento(); return; }

        // Mem�ria do jogador
        if (viuJogador)
        {
            timerMemoria -= Time.deltaTime;
            if (timerMemoria <= 0f)
                viuJogador = false;
        }

        // Detec��o pelo Campo de Vis�o
        if (PodeVerJogador())
        {
            viuJogador = true;
            timerMemoria = tempoMemoriaJogador;
            if (player != null)
                ultimaPosicaoConhecida = player.position;
        }

        // M�quina de estados
        switch (estadoAtual)
        {
            case Estado.Parado:      ExecutarParado();      break;
            case Estado.Patrulhando: ExecutarPatrulha();    break;
            case Estado.Observando:  ExecutarObservacao();  break;
            case Estado.Perseguindo: ExecutarPerseguicao(); break;
            case Estado.Atacando:    ExecutarAtaque();      break;
        }

        // Transi��es de combate
        if (estadoAtual != Estado.Perseguindo && estadoAtual != Estado.Atacando && viuJogador)
            MudarEstado(Estado.Perseguindo);
        else if (estadoAtual == Estado.Perseguindo && !viuJogador)
            MudarEstado(QuantidadePontosValidos() > 0 ? Estado.Patrulhando : Estado.Parado);

        // Anima��o de locomo��o
        AtualizarAnimacaoLocomocao();
    }

    #region Estados

    private void ExecutarParado()
    {
        PararMovimento();
    }

    private void ExecutarPatrulha()
    {
        Transform ponto = ObterPontoAtual();
        if (ponto == null)
        {
            MudarEstado(Estado.Parado);
            return;
        }

        if (DistanciaXZ(transform.position, ponto.position) > distanciaChegadaPonto)
        {
            MoverPara(ponto.position, velocidadePatrulha);
        }
        else
        {
            tempoRestanteObservando = tempoObservando;
            MudarEstado(Estado.Observando);
        }
    }

    private void ExecutarObservacao()
    {
        PararMovimento();

        tempoRestanteObservando -= Time.deltaTime;
        if (tempoRestanteObservando <= 0f)
        {
            EscolherProximoPontoAleatorio();
            MudarEstado(QuantidadePontosValidos() > 0 ? Estado.Patrulhando : Estado.Parado);
        }
    }

    // Mantém distância: este estado nunca avança em direção ao jogador.
    private void ExecutarPerseguicao()
    {
        if (player == null) { PararMovimento(); return; }
        Vector3 alvo = PosicaoAlvo();
        float dist = DistanciaXZ(transform.position, alvo);
        recuando = dist < distanciaMinimaPlayer || (recuando && dist < distanciaMinimaPlayer + margemRecuo);
        if (recuando)
        {
            Vector3 afastar = transform.position - alvo; afastar.y = 0f;
            if (afastar.sqrMagnitude < 0.001f) afastar = -transform.forward;
            MoverPara(transform.position + afastar.normalized * 2f, velocidadeRecuo);
            OlharPara(alvo);
            return;
        }
        PararMovimento(); OlharPara(alvo);
        if (dist <= distanciaAtaque && Time.time >= proximoAtaque && PodeVerJogador() && prefabBolaDeFogo != null)
            MudarEstado(Estado.Atacando);
    }

    private void ExecutarAtaque()
    {
        PararMovimento();
        if (player == null || DistanciaXZ(transform.position, PosicaoAlvo()) < distanciaMinimaPlayer)
        {
            proximoAtaque = Time.time + cooldownAtaque;
            MudarEstado(Estado.Perseguindo); return;
        }
        OlharPara(PosicaoAlvo());
        tempoRestanteAtaque -= Time.deltaTime;
        float duracao = DuracaoAtaque();
        if (!projetilDisparado && duracao - tempoRestanteAtaque >= Mathf.Min(atrasoDisparo, duracao))
        {
            projetilDisparado = true;
            LancarBolaDeFogo();
        }
        if (tempoRestanteAtaque <= 0f)
        {
            proximoAtaque = Time.time + cooldownAtaque;
            MudarEstado(Estado.Perseguindo);
        }
    }

    private float DuracaoAtaque()
    {
        if (anim != null && anim.runtimeAnimatorController != null)
            foreach (var clip in anim.runtimeAnimatorController.animationClips)
                if (clip.name == "Ataque") return clip.length / Mathf.Max(0.01f, anim.speed);
        return Mathf.Max(0.1f, tempoAnimacaoAtaque);
    }

    private Vector3 PosicaoAlvo()
    {
        if (player == null) return transform.position;
        var avatar = player.GetComponent<AvatarBody>();
        if (avatar != null && avatar.corpoAvatar != null) return avatar.corpoAvatar.position;
        var camera = player.GetComponentInChildren<Camera>();
        return camera != null ? camera.transform.position - Vector3.up * 0.35f : player.position + Vector3.up;
    }

    private void LancarBolaDeFogo()
    {
        if (morto || player == null || prefabBolaDeFogo == null || !PodeVerJogador()) return;
        Vector3 destino = PosicaoAlvo();
        if (Vector3.Distance(transform.position, destino) > distanciaAtaque) return;
        Vector3 origem = pontoSaidaBolaDeFogo != null ? pontoSaidaBolaDeFogo.position : transform.position + Vector3.up * AlturaOlhos;
        // Confere também o trecho entre o corpo e a boca: não cria o projétil atrás de uma parede.
        Vector3 olho = transform.position + Vector3.up * AlturaOlhos;
        if (LinhaBloqueada(olho, origem)) return;
        var bola = Instantiate(prefabBolaDeFogo, origem, Quaternion.LookRotation(destino - origem));
        bola.Inicializar(gameObject, player, destino, DanoBolaDeFogoEfetivo, VelocidadeBolaDeFogoEfetiva, distanciaAtaque + 2f);
    }

    private void MudarEstado(Estado novoEstado)
    {
        if (morto && novoEstado != Estado.Morto) return;
        if (estadoAtual == novoEstado) return;

        estadoAtual = novoEstado;
        if (novoEstado == Estado.Patrulhando || novoEstado == Estado.Perseguindo)
            TocarSom(somAndar, volumeAndar);

        switch (novoEstado)
        {
            case Estado.Atacando:
                projetilDisparado = false;
                tempoRestanteAtaque = DuracaoAtaque();
                AnimarAtacar();
                TocarSom(somAtacar, volumeAtacar);
                break;

            case Estado.Morto:
                // Tratado no m�todo Morrer()
                break;
        }
    }

    #endregion

    #region Anima��o de Locomo��o

    private void AtualizarAnimacaoLocomocao()
    {
        if (estadoAtual == Estado.Morto || estadoAtual == Estado.Atacando || Time.time < fimAnimacaoDano) return;

        switch (estadoAtual)
        {
            case Estado.Patrulhando:
                AnimarAndar();
                break;

            case Estado.Perseguindo:
                if (movendo) AnimarAndar(); else AnimarParado();
                break;

            case Estado.Observando:
            case Estado.Parado:
            default:
                AnimarParado();
                break;
        }
    }

    #endregion

    #region Combate e Dano

    public void ReceberDano(float dano) => ReceberDano(dano, null);
    public void ReceberDano(int dano, GameObject origem) => ReceberDano((float)dano, origem);

    private void ReceberDano(float dano, GameObject origem)
    {
        if (morto || dano <= 0f || float.IsNaN(dano) || float.IsInfinity(dano)) return;
        recompensa.RegistrarPrimeiroAtacante(origem);

        vidaAtual -= dano;
        vidaAtual = Mathf.Max(0f, vidaAtual);

        AtualizarBarraVida();
        if (vidaAtual > 0f)
        {
            TocarSom(somDano, volumeDano);
            if (estadoAtual == Estado.Atacando)
            {
                proximoAtaque = Time.time + cooldownAtaque;
                MudarEstado(Estado.Perseguindo);
            }
            {
                fimAnimacaoDano = Time.time + tempoAnimacaoDano;
                AnimarTomarDano();
            }
        }

        if (estadoAtual != Estado.Perseguindo && estadoAtual != Estado.Atacando)
        {
            viuJogador = true;
            timerMemoria = tempoMemoriaJogador;

            if (player != null)
                ultimaPosicaoConhecida = player.position;

            MudarEstado(Estado.Perseguindo);
        }

        if (vidaAtual <= 0f)
        {
            Morrer();
        }
    }

    private void NotificarMissaoDeMorte()
    {
        if (string.IsNullOrWhiteSpace(idRespawnMonstro)) return;
        if (gerenciadorMissoes == null)
            gerenciadorMissoes = FindFirstObjectByType<GerenciadorMissoes>();
        if (gerenciadorMissoes != null)
            gerenciadorMissoes.NotificarInimigoMorto(idRespawnMonstro);
    }

    private void Morrer()
    {
        if (morto) return;

        morto = true;
        vidaAtual = 0f;
        AtualizarBarraVida();

        PararMovimento();
        if (agent != null)
            agent.enabled = false;

        AnimarMorrer();
        TocarSom(somMorrer, volumeMorrer);
        recompensa.EntregarExperiencia(ExperienciaAoMorrer);
        NotificarMissaoDeMorte();

        if (RespawnMonstro.Instancia != null)
            RespawnMonstro.Instancia.AgendarRespawn(idRespawnMonstro, transform.position, transform.rotation, pontosPatrulha);

        if (esconderCanvasAoMorrer && canvasVida != null)
            canvasVida.SetActive(false);

        Destroy(gameObject, tempoParaDestruir);
    }

    #endregion

    #region Movimento

    private void MoverPara(Vector3 destino, float velocidade)
    {
        movendo = true; destinoMovimento = destino; velocidadeMovimento = Mathf.Max(0f, velocidade);
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        { agent.isStopped = false; agent.speed = velocidadeMovimento; agent.SetDestination(destino); }
        if (!recuando) OlharPara(destino);
    }

    private void FixedUpdate()
    {
        if (morto || !movendo || (agent != null && agent.enabled && agent.isOnNavMesh)) return;
        Vector3 delta = destinoMovimento - transform.position; delta.y = 0f;
        float passo = Mathf.Min(delta.magnitude, velocidadeMovimento * Time.fixedDeltaTime);
        if (passo < 0.0001f) return;
        Vector3 direcao = delta.normalized;
        Vector3 centro = esferaCorpo != null ? esferaCorpo.bounds.center : transform.position + Vector3.up * AlturaOlhos;
        float raio = esferaCorpo != null ? Mathf.Max(0.05f, esferaCorpo.bounds.extents.x * 0.95f) : 0.4f;
        int n = Physics.SphereCastNonAlloc(centro, raio, direcao, hitsAtaque, passo + 0.05f, ~0, QueryTriggerInteraction.Ignore);
        if (n == hitsAtaque.Length) { PararMovimento(); return; }
        for (int i = 0; i < n; i++)
        {
            var h = hitsAtaque[i];
            if (h.collider.transform.IsChildOf(transform) || h.collider.transform == transform || h.normal.y >= 0.7f) continue;
            PararMovimento(); return;
        }
        Vector3 proxima = transform.position + direcao * passo;
        if (corpo != null) corpo.MovePosition(proxima); else transform.position = proxima;
    }

    private void PararMovimento()
    {
        movendo = false;
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        { agent.isStopped = true; if (agent.hasPath) agent.ResetPath(); }
        if (corpo != null && !corpo.isKinematic) corpo.linearVelocity = new Vector3(0f, corpo.linearVelocity.y, 0f);
    }

    private void OnDisable() { movendo = false; recuando = false; }

    private void OlharPara(Vector3 alvo)
    {
        Vector3 dir = alvo - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;

        Quaternion rot = Quaternion.LookRotation(dir.normalized, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, rot, VelocidadeRotacao * Time.deltaTime);

        Vector3 e = transform.eulerAngles;
        transform.rotation = Quaternion.Euler(0f, e.y, 0f);
    }

    private float DistanciaXZ(Vector3 a, Vector3 b)
    {
        a.y = 0f;
        b.y = 0f;
        return Vector3.Distance(a, b);
    }

    #endregion

    #region Patrulha

    private void EscolherProximoPontoAleatorio()
    {
        int qtd = QuantidadePontosValidos();
        if (qtd == 0) { indicePontoAtual = -1; return; }

        int novo = indicePontoAtual;
        for (int i = 0; i < 16; i++)
        {
            int c = Random.Range(0, pontosPatrulha.Length);
            if (pontosPatrulha[c] == null) continue;
            if (qtd == 1 || c != indicePontoAtual) { novo = c; break; }
        }

        if (novo < 0 || novo >= pontosPatrulha.Length || pontosPatrulha[novo] == null)
            novo = PrimeiroIndicePontoValido();

        indicePontoAtual = novo;
    }

    private Transform ObterPontoAtual()
    {
        if (pontosPatrulha == null || pontosPatrulha.Length == 0) return null;
        if (indicePontoAtual < 0 || indicePontoAtual >= pontosPatrulha.Length || pontosPatrulha[indicePontoAtual] == null)
            EscolherProximoPontoAleatorio();
        return (indicePontoAtual >= 0 && indicePontoAtual < pontosPatrulha.Length) ? pontosPatrulha[indicePontoAtual] : null;
    }

    private int QuantidadePontosValidos()
    {
        if (pontosPatrulha == null) return 0;
        int q = 0;
        for (int i = 0; i < pontosPatrulha.Length; i++)
            if (pontosPatrulha[i] != null) q++;
        return q;
    }

    private int PrimeiroIndicePontoValido()
    {
        if (pontosPatrulha == null) return -1;
        for (int i = 0; i < pontosPatrulha.Length; i++)
            if (pontosPatrulha[i] != null) return i;
        return -1;
    }

    #endregion

    #region Campo de Vis�o

    private bool PodeVerJogador()
    {
        if (player == null) return false;

        Vector3 origem = transform.position + Vector3.up * AlturaOlhos;
        Vector3 dir = PosicaoAlvo() - origem;
        float dist = dir.magnitude;
        if (dist > distanciaVisao) return false;

        Vector3 dirPlano = dir; dirPlano.y = 0f;
        Vector3 frente = transform.forward; frente.y = 0f;

        if (dirPlano.sqrMagnitude > 0.0001f && frente.sqrMagnitude > 0.0001f)
        {
            if (Vector3.Angle(frente.normalized, dirPlano.normalized) > anguloVisao * 0.5f)
                return false;
        }

        return !LinhaBloqueada(origem, PosicaoAlvo());
    }

    private bool LinhaBloqueada(Vector3 origem, Vector3 destino)
    {
        Vector3 delta = destino - origem;
        if (delta.sqrMagnitude < 0.0001f) return false;
        int n = Physics.RaycastNonAlloc(origem, delta.normalized, hitsAtaque, delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
        if (n == hitsAtaque.Length) return true;
        for (int i = 0; i < n; i++)
        {
            var t = hitsAtaque[i].collider.transform;
            if (t == transform || t.IsChildOf(transform)) continue;
            if (player != null && (t == player || t.IsChildOf(player))) continue;
            return true;
        }
        return false;
    }

    #endregion

    #region Vida

    private void ConfigurarUIVida()
    {
        if (buscarBarraVidaAutomaticamente && barraVida == null)
        {
            foreach (var img in GetComponentsInChildren<Image>(true))
            {
                if (img != null && img.name == "Vida Frente")
                {
                    barraVida = img;
                    break;
                }
            }
        }
        if (canvasVida == null)
            canvasVida = GetComponentInChildren<Canvas>(true)?.gameObject;
    }

    private void AtualizarBarraVida()
    {
        if (textoNomeMonstro != null && !string.IsNullOrWhiteSpace(nomeMonstro))
            textoNomeMonstro.text = nomeMonstro;

        if (textoNivel != null)
            textoNivel.text = Mathf.Max(1, nivelMonstro).ToString(CultureInfo.InvariantCulture);

        if (barraVida != null)
            barraVida.fillAmount = vidaMaxima > 0 ? Mathf.Clamp01(vidaAtual / vidaMaxima) : 0f;
    }

    #endregion

    #region Gizmos

    protected void OnDrawGizmosSelected()
    {
        Vector3 origem = transform.position + Vector3.up * AlturaOlhos;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(origem, distanciaVisao);

        Vector3 frente = transform.forward; frente.y = 0f;
        if (frente.sqrMagnitude > 0.0001f)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawRay(origem, Quaternion.Euler(0, -anguloVisao * 0.5f, 0) * frente.normalized * distanciaVisao);
            Gizmos.DrawRay(origem, Quaternion.Euler(0,  anguloVisao * 0.5f, 0) * frente.normalized * distanciaVisao);
        }

        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(transform.position, distanciaAtaque);

        if (pontosPatrulha != null)
        {
            Gizmos.color = Color.cyan;
            for (int i = 0; i < pontosPatrulha.Length; i++)
            {
                if (pontosPatrulha[i] == null) continue;
                Gizmos.DrawSphere(pontosPatrulha[i].position, 0.3f);
                if (i < pontosPatrulha.Length - 1 && pontosPatrulha[i + 1] != null)
                    Gizmos.DrawLine(pontosPatrulha[i].position, pontosPatrulha[i + 1].position);
            }
        }
    }

    #endregion

    #region Animação
    [SerializeField, InspectorName("Animator")] private Animator anim;
    private bool temCorrer;
    private string animacaoAtual;

    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip somAndar, somAtacar, somDano, somMorrer;
    [SerializeField, Range(0f, 1f)] private float volumeAndar = 1f, volumeAtacar = 1f, volumeDano = 1f, volumeMorrer = 1f;
    [SerializeField, Min(0f)] private float tempoAnimacaoDano = 0.35f;
    private float fimAnimacaoDano;

    private bool audio3DConfigurado;

    private void TocarSom(AudioClip clip, float volume)
    {
        if (clip == null) return;
        if (audioSource == null) audioSource = GetComponentInChildren<AudioSource>(true);
        if (!audio3DConfigurado && audioSource != null)
        {
            AudioEspacial3D.Configurar(audioSource);
            audio3DConfigurado = true;
        }
        if (audioSource != null) audioSource.PlayOneShot(clip, volume);
    }

    private void ConfigurarAnimacao()
    {
        if (anim == null) anim = GetComponentInChildren<Animator>(true);
        if (anim == null || anim.runtimeAnimatorController == null)
            return;

        foreach (AnimatorControllerParameter parametro in anim.parameters)
            if (parametro.type == AnimatorControllerParameterType.Bool && parametro.name == "Correr")
                temCorrer = true;
    }

    private void AnimarParado() => AplicarAnimacao("Parado");
    private void AnimarAndar() => AplicarAnimacao("Andar");
    private void AnimarCorrer() => AplicarAnimacao(temCorrer ? "Correr" : "Andar");
    private void AnimarAtacar() => AplicarAnimacao("Ataque");
    private void AnimarMorrer() => AplicarAnimacao("Morto");

    private void AnimarTomarDano() => AplicarAnimacao("Dano");

    private void AplicarAnimacao(string estado)
    {
        if (anim == null || animacaoAtual == estado)
            return;

        animacaoAtual = estado;
        int hash = Animator.StringToHash("Base Layer." + estado);
        if (anim.HasState(0, hash)) anim.Play(hash, 0, 0f);
        anim.SetBool("Andar", estado == "Andar");
        if (temCorrer)
            anim.SetBool("Correr", estado == "Correr");
        anim.SetBool("Ataque", estado == "Ataque");
        anim.SetBool("Morto", estado == "Morto");
        foreach (var parametro in anim.parameters)
            if (parametro.type == AnimatorControllerParameterType.Bool && parametro.name == "Dano")
                anim.SetBool(parametro.nameHash, estado == "Dano");
    }
    #endregion

    private sealed class RecompensaExperiencia
    {
        public StatusPlayer PrimeiroAtacante { get; private set; }
        private bool entregue;

        public static int Calcular(int nivel)
        {
            return (int)System.Math.Min(int.MaxValue, 3L + (Mathf.Max(1, nivel) - 1L) * 2L);
        }

        public void RegistrarPrimeiroAtacante(GameObject origem)
        {
            if (PrimeiroAtacante != null || origem == null) return;

            PrimeiroAtacante = origem.GetComponentInParent<StatusPlayer>()
                ?? origem.transform.root.GetComponentInChildren<StatusPlayer>();
            if (PrimeiroAtacante != null) return;

            foreach (var componente in origem.GetComponentsInParent<MonoBehaviour>(true))
            {
                PrimeiroAtacante = EncontrarDono(componente);
                if (PrimeiroAtacante != null) return;
            }

            foreach (var componente in origem.GetComponentsInChildren<MonoBehaviour>(true))
            {
                PrimeiroAtacante = EncontrarDono(componente);
                if (PrimeiroAtacante != null) return;
            }

            var agarravel = origem.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
            if (agarravel == null) return;
            foreach (var mao in agarravel.interactorsSelecting)
            {
                PrimeiroAtacante = mao.transform.GetComponentInParent<StatusPlayer>();
                if (PrimeiroAtacante != null) return;
            }
        }

        private static readonly string[] MetodosDono =
        {
            "GetStatusPlayerDonoAtual", "GetStatusPlayerDono", "GetStatusPlayerOwner",
            "GetDonoAtual", "GetDono", "GetOwner", "ObterDonoAtual"
        };

        private static readonly string[] PropriedadesDono =
        {
            "DonoAtual", "Dono", "Owner", "StatusPlayerDonoAtual"
        };

        private static StatusPlayer EncontrarDono(MonoBehaviour componente)
        {
            if (componente == null) return null;
            var tipo = componente.GetType();

            foreach (string nome in MetodosDono)
            {
                var metodo = tipo.GetMethod(nome, System.Type.EmptyTypes);
                if (metodo == null) continue;
                var dono = ResolverStatus(metodo.Invoke(componente, null));
                if (dono != null) return dono;
            }

            foreach (string nome in PropriedadesDono)
            {
                var propriedade = tipo.GetProperty(nome);
                if (propriedade == null || !propriedade.CanRead || propriedade.GetIndexParameters().Length != 0) continue;
                var dono = ResolverStatus(propriedade.GetValue(componente));
                if (dono != null) return dono;
            }

            return null;
        }

        private static StatusPlayer ResolverStatus(object dono)
        {
            if (dono is Component componente && componente != null)
                return componente.GetComponentInParent<StatusPlayer>();
            if (dono is GameObject objeto && objeto != null)
                return objeto.GetComponentInParent<StatusPlayer>();
            return null;
        }

        public void EntregarExperiencia(int xp)
        {
            if (entregue || xp <= 0) return;
            var jogador = PrimeiroAtacante;
            if (jogador == null)
                jogador = GameObject.FindWithTag("Player")?.GetComponentInChildren<StatusPlayer>()
                    ?? UnityEngine.Object.FindFirstObjectByType<StatusPlayer>();
            if (jogador == null) return;

            entregue = true;
            var grupo = jogador.GetComponentInParent<GrupoPlayer>();
            if (grupo == null || !grupo.TemGrupoValido())
            {
                jogador.ReceberExperiencia(xp);
                return;
            }

            var membros = grupo.GetMembrosValidos();
            if (!membros.Contains(jogador)) membros.Add(jogador);
            int parcela = xp / membros.Count;
            int resto = xp % membros.Count;
            foreach (var membro in membros)
            {
                int ganho = parcela + (membro == jogador ? resto : 0);
                if (ganho > 0) membro.ReceberExperiencia(ganho);
            }
        }
    }
}
