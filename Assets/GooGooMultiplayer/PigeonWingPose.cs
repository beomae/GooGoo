using UnityEngine;

[DefaultExecutionOrder(140)]
[DisallowMultipleComponent]
public sealed class PigeonWingPose : MonoBehaviour
{
    [SerializeField] private Transform leftWing;
    [SerializeField] private Transform rightWing;
    [SerializeField, Min(1f)] private float poseResponse = 14f;

    private PigeonPlayerController player;
    private PigeonHandGrabber hands;
    private Wing left;
    private Wing right;
    private float glideBlend;
    private float carryBlend;

    private struct Wing
    {
        public Transform pivot;
        public Quaternion restRotation;
        public Vector3 restScale;
    }

    private void Awake()
    {
        player = GetComponent<PigeonPlayerController>();
        hands = GetComponent<PigeonHandGrabber>();
        left = Remember(leftWing);
        right = Remember(rightWing);
    }

    private static Wing Remember(Transform pivot) => pivot
        ? new Wing { pivot = pivot, restRotation = pivot.localRotation, restScale = pivot.localScale }
        : default;

    private void LateUpdate()
    {
        NetworkLootItem loot = null;
        bool active = player && player.IsSpawned && !player.IsActionLocked;
        bool carrying = active && hands && hands.TryGetHeldLoot(out loot);
        bool gliding = active && !carrying && player.VisualGliding;
        float step = 1f - Mathf.Exp(-poseResponse * Time.deltaTime);
        glideBlend = Mathf.Lerp(glideBlend, gliding ? 1f : 0f, step);
        carryBlend = Mathf.Lerp(carryBlend, carrying ? 1f : 0f, step);

        PoseWing(left, -1, carrying ? loot : null);
        PoseWing(right, 1, carrying ? loot : null);
    }

    private void PoseWing(Wing wing, int side, NetworkLootItem loot)
    {
        if (!wing.pivot) return;
        var parent = wing.pivot.parent;
        Vector3 raised = new(side * .19f, .68f, .04f);
        if (loot && loot.TryGetCarryBounds(out var bounds))
        {
            float handWidth = Mathf.Clamp(bounds.extents.x * .68f, .10f, .34f);
            Vector3 bottom = new(bounds.center.x, bounds.min.y, bounds.center.z);
            Vector3 grip = bottom + transform.right * (side * handWidth);
            Vector3 shoulderToGrip = parent.InverseTransformPoint(grip) - wing.pivot.localPosition;
            raised = Vector3.ClampMagnitude(shoulderToGrip, .83f);
            raised.y = Mathf.Max(.31f, raised.y);
        }

        Quaternion spreadRotation = GetGlideRotation(side);
        Quaternion raisedRotation = PointWing(wing.restRotation, raised);
        Quaternion rotation = Quaternion.Slerp(wing.restRotation, spreadRotation, glideBlend);
        wing.pivot.localRotation = Quaternion.Slerp(rotation, raisedRotation, carryBlend);

        float stretch = Mathf.Lerp(1f, 2.35f, glideBlend);
        float carryStretch = Mathf.Clamp(raised.magnitude / .25f, 1.25f, 3.2f);
        stretch = Mathf.Lerp(stretch, carryStretch, carryBlend);
        wing.pivot.localScale = Vector3.Scale(wing.restScale, new Vector3(1f, 1f, stretch));
    }

    private static Quaternion GetGlideRotation(int side)
    {
        Vector3 span = new Vector3(side, -.09f, -.16f).normalized;
        // The folded mesh is thin on local X. Lay its wide face flat and keep the underside below.
        Vector3 normal = Vector3.ProjectOnPlane(Vector3.up, span).normalized * side;
        return Quaternion.LookRotation(span, Vector3.Cross(span, normal));
    }

    private static Quaternion PointWing(Quaternion rest, Vector3 direction) =>
        Quaternion.FromToRotation(rest * Vector3.forward, direction.normalized) * rest;
}
