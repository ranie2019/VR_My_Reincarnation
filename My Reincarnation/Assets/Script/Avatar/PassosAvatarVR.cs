using UnityEngine;

// Passos alternados em espaço de mundo. Somente a perna em balanço recebe um novo apoio.
internal sealed class PassosAvatarVR
{
    private sealed class Perna
    {
        public readonly Transform coxa, canela, pe;
        public readonly Quaternion coxaLocal, canelaLocal, peLocal, orientacaoPe;
        public readonly Vector3 apoioLocal;
        public Vector3 apoio;
        public Quaternion rotacao;

        public Perna(Transform corpo, Transform coxa, Transform canela, Transform pe, Vector3 apoioLocal)
        {
            this.coxa = coxa;
            this.canela = canela;
            this.pe = pe;
            coxaLocal = coxa.localRotation;
            canelaLocal = canela.localRotation;
            peLocal = pe.localRotation;
            this.apoioLocal = apoioLocal;
            orientacaoPe = Quaternion.Inverse(corpo.rotation) * pe.rotation;
            apoio = corpo.TransformPoint(apoioLocal);
            rotacao = pe.rotation;
        }

        public void Restaurar()
        {
            coxa.localRotation = coxaLocal;
            canela.localRotation = canelaLocal;
            pe.localRotation = peLocal;
        }

        public void Posar(Vector3 alvo, Quaternion orientacao, Vector3 frente)
        {
            Restaurar();
            if ((pe.position - alvo).sqrMagnitude < .00000001f)
            {
                pe.rotation = orientacao;
                return;
            }
            Vector3 raiz = coxa.position;
            float a = Vector3.Distance(raiz, canela.position);
            float b = Vector3.Distance(canela.position, pe.position);
            Vector3 delta = alvo - raiz;
            if (a < .001f || b < .001f || delta.sqrMagnitude < .000001f) return;
            Vector3 eixo = delta.normalized;
            Vector3 polo = Vector3.ProjectOnPlane(frente, eixo).normalized;
            if (polo.sqrMagnitude < .001f) return;
            float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + .0001f, a + b);
            float x = (a * a - b * b + d * d) / (2f * d);
            Vector3 joelho = raiz + eixo * x + polo * Mathf.Sqrt(Mathf.Max(0f, a * a - x * x));
            coxa.rotation = Quaternion.FromToRotation(canela.position - raiz, joelho - raiz) * coxa.rotation;
            canela.rotation = Quaternion.FromToRotation(pe.position - canela.position,
                raiz + eixo * d - canela.position) * canela.rotation;
            pe.rotation = orientacao;
        }
    }

    private readonly Transform corpo;
    private readonly Perna esquerda, direita;
    private Perna emPasso, ultima;
    private Vector3 posicaoAnterior, velocidade, destino;
    private Quaternion rotacaoDestino;
    private float fase, duracao;
    private readonly float centro, larguraAoAndar;
    private float proporcaoAndando;

    public PassosAvatarVR(Transform corpo, Transform ce, Transform je, Transform pe,
        Transform cd, Transform jd, Transform pd, float larguraBase, float larguraAoAndar = 1f)
    {
        this.corpo = corpo;
        Vector3 apoioEsquerdo = corpo.InverseTransformPoint(pe.position);
        Vector3 apoioDireito = corpo.InverseTransformPoint(pd.position);
        centro = (apoioEsquerdo.x + apoioDireito.x) * .5f;
        this.larguraAoAndar = larguraAoAndar;
        apoioEsquerdo.x = Mathf.Lerp(centro, apoioEsquerdo.x, larguraBase);
        apoioDireito.x = Mathf.Lerp(centro, apoioDireito.x, larguraBase);
        esquerda = new Perna(corpo, ce, je, pe, apoioEsquerdo);
        direita = new Perna(corpo, cd, jd, pd, apoioDireito);
        posicaoAnterior = corpo.position;
    }

    public void Atualizar(float dt)
    {
        if (dt <= 0f) return;
        Vector3 delta = corpo.position - posicaoAnterior;
        posicaoAnterior = corpo.position;
        if (delta.magnitude > .8f || dt > .4f)
        {
            Reposicionar(esquerda);
            Reposicionar(direita);
            emPasso = ultima = null;
            velocidade = Vector3.zero;
            proporcaoAndando = 0f;
            return;
        }
        velocidade = Vector3.Lerp(velocidade, Vector3.ProjectOnPlane(delta, Vector3.up) / dt,
            1f - Mathf.Exp(-12f * dt));
        proporcaoAndando = Mathf.MoveTowards(proporcaoAndando,
            Mathf.InverseLerp(.12f, .55f, velocidade.magnitude), dt * 4f);
        if (emPasso == null)
        {
            float e = Erro(esquerda), d = Erro(direita);
            // Ao parar, deixa o pé de trás voltar à base sem reagir ao ruído do headset.
            float limite = velocidade.magnitude < .12f ? .055f : .14f;
            if (Mathf.Max(e, d) > limite)
            {
                emPasso = e >= d ? esquerda : direita;
                if (e > limite && d > limite && ultima != null)
                    emPasso = ultima == esquerda ? direita : esquerda;
                duracao = Mathf.Clamp(.30f / (1f + .45f * velocidade.magnitude), .13f, .30f);
                destino = ApoioDesejado(emPasso)
                    + Vector3.ClampMagnitude(velocidade * duracao, .32f);
                rotacaoDestino = corpo.rotation * emPasso.orientacaoPe;
                fase = 0f;
            }
        }
        fase += emPasso != null ? dt / duracao : 0f;
        Aplicar(esquerda);
        Aplicar(direita);
        if (emPasso != null && fase >= 1f)
        {
            emPasso.apoio = destino;
            emPasso.rotacao = rotacaoDestino;
            ultima = emPasso;
            emPasso = null;
        }
    }

    private float Erro(Perna perna)
    {
        float giro = Quaternion.Angle(perna.rotacao, corpo.rotation * perna.orientacaoPe);
        Vector3 diferenca = ApoioDesejado(perna) - perna.apoio;
        float erro = Mathf.Max(diferenca.magnitude, giro * .0035f);
        if (velocidade.magnitude < .12f && larguraAoAndar < 1f)
        {
            float lateral = Mathf.Abs(Vector3.Dot(diferenca, corpo.right));
            erro = Mathf.Max(erro, lateral * 2.5f);
        }
        return erro;
    }

    private Vector3 ApoioDesejado(Perna perna)
    {
        Vector3 local = perna.apoioLocal;
        float fator = Mathf.Lerp(1f, larguraAoAndar, proporcaoAndando);
        local.x = Mathf.Lerp(centro, local.x, fator);
        return corpo.TransformPoint(local);
    }

    private void Reposicionar(Perna perna)
    {
        perna.Restaurar();
        perna.apoio = corpo.TransformPoint(perna.apoioLocal);
        perna.rotacao = corpo.rotation * perna.orientacaoPe;
    }

    private void Aplicar(Perna perna)
    {
        Vector3 alvo = perna.apoio;
        Quaternion rotacao = perna.rotacao;
        if (perna == emPasso)
        {
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(fase));
            float altura = Mathf.Clamp(Vector3.Distance(alvo, destino) * .24f, .035f, .10f);
            alvo = Vector3.Lerp(alvo, destino, t) + Vector3.up * (4f * altura * t * (1f - t));
            rotacao = Quaternion.Slerp(rotacao, rotacaoDestino, t);
        }
        perna.Posar(alvo, rotacao, corpo.forward);
    }
}
