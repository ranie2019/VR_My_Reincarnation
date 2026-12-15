using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Turning;

[DisallowMultipleComponent]
public sealed class MovimentoCapsulaFixaXR : MonoBehaviour, IConstrainedXRBodyManipulator
{
    private CharacterController controlador;

    public XRMovableBody linkedBody { get; private set; }
    public CollisionFlags lastCollisionFlags => controlador != null ? controlador.collisionFlags : CollisionFlags.None;
    public bool isGrounded => controlador == null || controlador.isGrounded;

    public void OnLinkedToBody(XRMovableBody body)
    {
        linkedBody = body;
        controlador = body.originTransform.GetComponent<CharacterController>();
        if (controlador == null) return;

        foreach (var giro in body.originTransform.GetComponentsInChildren<SnapTurnProvider>(true))
            if (giro.transformation.GetType() == typeof(XRBodyYawRotation))
                giro.transformation = new GiroComColisao();
        foreach (var giro in body.originTransform.GetComponentsInChildren<ContinuousTurnProvider>(true))
            if (giro.transformation.GetType() == typeof(XRBodyYawRotation))
                giro.transformation = new GiroComColisao();
    }

    public void OnUnlinkedFromBody()
    {
        linkedBody = null;
        controlador = null;
    }

    public CollisionFlags MoveBody(Vector3 motion)
    {
        if (linkedBody == null || controlador == null)
            return CollisionFlags.None;

        if (controlador.enabled && controlador.gameObject.activeInHierarchy)
            return controlador.Move(motion);

        // Mantém o fallback do XRI quando a cápsula é desligada temporariamente.
        linkedBody.originTransform.position += motion;
        return CollisionFlags.None;
    }

    private sealed class GiroComColisao : XRBodyYawRotation
    {
        public override void Apply(XRMovableBody body)
        {
            if (body.constrainedManipulator is not MovimentoCapsulaFixaXR movimento ||
                movimento.controlador == null || !movimento.controlador.enabled)
            {
                base.Apply(body);
                return;
            }

            Transform origem = body.originTransform;
            Vector3 pivo = body.GetBodyGroundWorldPosition();
            Vector3 centroCapsula = origem.TransformPoint(movimento.controlador.center);
            Quaternion giro = Quaternion.AngleAxis(angleDelta, origem.up);
            Vector3 centroDesejado = pivo + giro * (centroCapsula - pivo);

            // Gira a cápsula no lugar e varre apenas o deslocamento causado pelo pivô XR.
            origem.RotateAround(centroCapsula, origem.up, angleDelta);
            Vector3 deslocamento = centroDesejado - centroCapsula;
            if (deslocamento.sqrMagnitude > 0.00000001f)
                movimento.MoveBody(deslocamento);
        }
    }
}
