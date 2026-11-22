using UnityEngine;

/// <summary>
/// IA da Tartaruga. Reaproveita toda a logica do SlimeIA (patrulha, deteccao, perseguicao, vida,
/// respawn, drops, audio) e muda apenas o que e especifico da tartaruga.
/// Ataque: investida no chao, em linha reta, girando para a frente (sem arco de pulo como o Slime).
/// Os campos do Inspector sao os mesmos do SlimeIA, entao os valores antigos continuam valendo.
/// </summary>
[DisallowMultipleComponent]
public class TartarugaIA : SlimeIA
{
    // A tartaruga nao pula: a investida desliza no chao enquanto a animacao de giro e tocada.
    protected override float AlturaInvestidaEfetiva => 0f;
}
