using UnityEngine;

[DisallowMultipleComponent]
public sealed class PigeonHeadBob : MonoBehaviour
{
    [SerializeField] private Transform head;
    [SerializeField] private Transform beak;
    [SerializeField] private LayerMask groundMask = (1 << 0) | (1 << 9);

    [Min(0.05f)] public float strideLength = 0.30f;
    [Min(0f)] public float bobHeight = 0.023f;
    [Min(0f)] public float backwardStretchLimit = 0.20f;
    [Min(0f)] public float forwardStretchLimit = 0.09f;

    private const float HoldFraction = 0.6f;
    private PigeonPlayerController player;
    private PigeonHandGrabber hands;
    private CharacterController motor;
    private Vector3 headRest;
    private Vector3 beakRest;
    private Vector3 previousBody;
    private Vector3 previousForward;
    private Vector3 previousNeutral;
    private Vector3 plantedHead;
    private float distanceInStride;
    private bool inStride;

    private void Awake()
    {
        player = GetComponent<PigeonPlayerController>();
        hands = GetComponent<PigeonHandGrabber>();
        motor = GetComponent<CharacterController>();
        if (head) headRest = head.localPosition;
        if (beak) beakRest = beak.localPosition;
    }

    private void OnEnable()
    {
        previousBody = transform.position;
        previousForward = transform.forward;
        if (head) previousNeutral = head.parent.TransformPoint(headRest);
        inStride = false;
    }

    private void OnDisable()
    {
        if (head) head.localPosition = headRest;
        if (beak) beak.localPosition = beakRest;
    }

    private void LateUpdate()
    {
        if (!head) return;

        Vector3 body = transform.position;
        Vector3 travel = body - previousBody;
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        float distance = Mathf.Max(0f, Vector3.Dot(travel, forward));
        bool turned = Vector3.Dot(previousForward, forward) < 0.65f;
        previousBody = body;
        previousForward = forward;

        Vector3 neutral = head.parent.TransformPoint(headRest);
        bool playable = !player || (player.IsSpawned && !player.IsActionLocked);
        bool grounded = playable && (player && !player.IsOwner
            ? Physics.Raycast(body + Vector3.up * 0.12f, Vector3.down, 0.30f, groundMask, QueryTriggerInteraction.Ignore)
            : !motor || motor.isGrounded);
        float stride = Mathf.Max(0.05f, strideLength);
        if (!grounded || !head.gameObject.activeInHierarchy || turned || travel.sqrMagnitude > 1f ||
            distance < Mathf.Max(0.00001f, 0.02f * Time.deltaTime))
        {
            inStride = false;
            distanceInStride = 0f;
            previousNeutral = neutral;
            SetHeadPosition(neutral, neutral);
            return;
        }

        if (!inStride)
        {
            inStride = true;
            plantedHead = previousNeutral;
        }

        float nextDistance = distanceInStride + distance;
        if (nextDistance >= stride)
        {
            distanceInStride = nextDistance % stride;
            float crossing = Mathf.Clamp01(1f - distanceInStride / distance);
            plantedHead = Vector3.Lerp(previousNeutral, neutral, crossing);
        }
        else distanceInStride = nextDistance;
        previousNeutral = neutral;

        float phase = distanceInStride / stride;
        Vector3 pose = plantedHead;
        if (phase >= HoldFraction)
        {
            float thrust = (phase - HoldFraction) / (1f - HoldFraction);
            pose = Vector3.Lerp(plantedHead, neutral, Mathf.SmoothStep(0f, 1f, thrust));
            pose += Vector3.up * (Mathf.Sin(thrust * Mathf.PI) * bobHeight);
        }

        float extension = Vector3.Dot(pose - neutral, forward);
        pose += forward * (Mathf.Clamp(extension, -backwardStretchLimit, forwardStretchLimit) - extension);
        if (hands && hands.TryGetHeldLoot(out _)) pose = Vector3.Lerp(neutral, pose, .33f);
        SetHeadPosition(pose, neutral);
    }

    private void SetHeadPosition(Vector3 position, Vector3 neutral)
    {
        head.position = position;
        if (beak && !beak.IsChildOf(head))
            beak.position = beak.parent.TransformPoint(beakRest) + (position - neutral);
    }
}
