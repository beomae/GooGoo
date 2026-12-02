using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public sealed class PigeonOnlyGap : MonoBehaviour
{
    private BoxCollider opening;

    private void Awake() => opening = GetComponent<BoxCollider>();

    internal bool Crossed(Vector3 previous, Vector3 next, float overheadAllowance = 0f)
    {
        Vector3 localStart = transform.InverseTransformPoint(previous) - opening.center;
        Vector3 localEnd = transform.InverseTransformPoint(next) - opening.center;
        Vector3 motion = localEnd - localStart;
        if (Mathf.Abs(motion.z) < 0.0001f) return false;

        Vector3 extent = opening.size * 0.5f;
        float entry = localStart.z > 0 ? extent.z : -extent.z;
        float t = (entry - localStart.z) / motion.z;
        if (t < 0 || t > 1)
        {
            if (Mathf.Abs(localStart.z) > extent.z) return false;
            t = 0;
        }

        Vector3 point = localStart + motion * t;
        return Mathf.Abs(point.x) <= extent.x && point.y >= -extent.y &&
            point.y <= extent.y + overheadAllowance / Mathf.Max(.01f, transform.lossyScale.y);
    }
}
