using System;
using UnityEngine;
using UnityEngine.Events;

public class FadeCanvasOnOverlap : MonoBehaviour
{
    [Tooltip("Used for the radius of overlap sphere")]
    public float checkDistance = 0.5f;

    [Tooltip("What layers trigger the overlap?")]
    public LayerMask overlapMask = 0;

    [Serializable] public class ValueChangeEvent : UnityEvent<float> { }
    // Updates when the position of the head changes
    public ValueChangeEvent OnValueChange = new ValueChangeEvent();
    private readonly Collider[] overlapBuffer = new Collider[16];

    private void Update()
    {
        CheckOverlap();
    }

    private void CheckOverlap()
    {
        Vector3 position = transform.position;
        Collider[] results = overlapBuffer;
        int count = Physics.OverlapSphereNonAlloc(position, checkDistance, results, overlapMask, QueryTriggerInteraction.Ignore);
        // A full buffer may omit the closest collider in a dense area.
        if (count == results.Length)
        {
            results = Physics.OverlapSphere(position, checkDistance, overlapMask, QueryTriggerInteraction.Ignore);
            count = results.Length;
        }

        float closestSquared = float.MaxValue;
        for (int i = 0; i < count; i++)
            closestSquared = Mathf.Min(closestSquared, results[i].bounds.SqrDistance(position));

        float percentage = Mathf.InverseLerp(checkDistance / 2.0f, 0.0f, Mathf.Sqrt(closestSquared));
        OnValueChange.Invoke(percentage);
    }

    private void OnDrawGizmos()
    {
        Gizmos.DrawWireSphere(transform.position, checkDistance);
    }
}
