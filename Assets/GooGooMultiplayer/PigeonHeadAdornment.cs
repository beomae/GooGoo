using UnityEngine;

[DefaultExecutionOrder(150)]
public sealed class PigeonHeadAdornment : MonoBehaviour
{
    [SerializeField] private Transform headPivot;
    private Vector3 headRest;

    private void Awake()
    {
        if (headPivot) headRest = transform.parent.InverseTransformPoint(headPivot.position);
    }

    private void LateUpdate()
    {
        if (headPivot) transform.localPosition = transform.parent.InverseTransformPoint(headPivot.position) - headRest;
    }
}
