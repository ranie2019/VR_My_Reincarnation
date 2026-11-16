using UnityEngine;

public sealed class GoblinAnimacao : MonoBehaviour
{
    [SerializeField] private Animator animator;

    public void Parado() => Aplicar("");
    public void Andar() => Aplicar("Andar");
    public void Correr() => Aplicar("Correr");
    public void Atacar() => Aplicar("Ataque");
    public void TomarDano() => Aplicar("Dano");
    public void Morrer() => Aplicar("Morto");

    private void Aplicar(string estado)
    {
        if (animator == null) animator = GetComponentInChildren<Animator>(true);
        if (animator == null || animator.runtimeAnimatorController == null) return;

        foreach (var parametro in animator.parameters)
        {
            if (parametro.type != AnimatorControllerParameterType.Bool) continue;
            switch (parametro.name)
            {
                case "Andar":
                case "Correr":
                case "Ataque":
                case "Dano":
                case "Morto":
                    animator.SetBool(parametro.nameHash, parametro.name == estado);
                    break;
            }
        }
    }
}
