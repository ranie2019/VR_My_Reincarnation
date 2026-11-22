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


public class EsperitoDeFogoIA : MonoBehaviour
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
    [SerializeField] private float cooldownAtaque = 1.3f;
    [SerializeField] private float danoAtaque = 12f;
    [SerializeField] private float tempoAnimacaoAtaque = 0.85f;

    [SerializeField, InspectorName("Tempo Para Morrer")] private float tempoParaDestruir = 2f;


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
    private readonly RecompensaExperiencia recompensa = new RecompensaExperiencia();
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

        agent = GetComponent<NavMeshAgent>();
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

    private void ExecutarPerseguicao()
    {
        if (player == null) return;

        float dist = DistanciaXZ(transform.position, player.position);

        if (dist <= distanciaAtaque && Time.time >= proximoAtaque)
        {
            MudarEstado(Estado.Atacando);
            return;
        }

        Vector3 destino = viuJogador ? player.position : ultimaPosicaoConhecida;
        MoverPara(destino, velocidadePerseguicao);
    }

    private void ExecutarAtaque()
    {
        PararMovimento();

        if (player != null)
            OlharPara(player.position);

        tempoRestanteAtaque -= Time.deltaTime;

        if (tempoRestanteAtaque <= 0f)
        {
            TentarAplicarDanoNoPlayer();
            proximoAtaque = Time.time + cooldownAtaque;
            MudarEstado(Estado.Perseguindo);
        }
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
                tempoRestanteAtaque = tempoAnimacaoAtaque;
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
                AnimarCorrer();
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
            if (estadoAtual != Estado.Atacando)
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

    private void TentarAplicarDanoNoPlayer()
    {
        if (player == null) return;
        if (DistanciaXZ(transform.position, player.position) > distanciaAtaque + 0.4f) return;

        // Coloque aqui a chamada real do sistema de dano do player
        // Ex: player.GetComponent<StatusPlayer>()?.ReceberDano(danoAtaque);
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

        if (esconderCanvasAoMorrer && canvasVida != null)
            canvasVida.SetActive(false);

        Destroy(gameObject, tempoParaDestruir);
    }

    #endregion

    #region Movimento

    private void MoverPara(Vector3 destino, float velocidade)
    {
        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.speed = velocidade;
            agent.SetDestination(destino);
            OlharPara(destino);
            return;
        }

        Vector3 pos = transform.position;
        Vector3 dest = new Vector3(destino.x, pos.y, destino.z);
        transform.position = Vector3.MoveTowards(pos, dest, velocidade * Time.deltaTime);
        OlharPara(dest);
    }

    private void PararMovimento()
    {
        if (agent != null && agent.enabled)
        {
            agent.isStopped = true;
            if (agent.hasPath) agent.ResetPath();
        }
    }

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
        Vector3 dir = player.position - origem;
        float dist = dir.magnitude;
        if (dist > distanciaVisao) return false;

        Vector3 dirPlano = dir; dirPlano.y = 0f;
        Vector3 frente = transform.forward; frente.y = 0f;

        if (dirPlano.sqrMagnitude > 0.0001f && frente.sqrMagnitude > 0.0001f)
        {
            if (Vector3.Angle(frente.normalized, dirPlano.normalized) > anguloVisao * 0.5f)
                return false;
        }

        if (Physics.Raycast(origem, dir.normalized, out RaycastHit hit, dist, layerObstaculos))
        {
            if (hit.transform != player && !hit.collider.CompareTag(tagPlayer))
                return false;
        }
        return true;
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

    private void TocarSom(AudioClip clip, float volume)
    {
        if (clip == null) return;
        if (audioSource == null) audioSource = GetComponentInChildren<AudioSource>(true);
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
