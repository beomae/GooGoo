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
    private Quaternion headRestRotation;
    private Transform torso;
    private Transform jaw;
    private Quaternion torsoRestRotation;
    private Quaternion jawRestRotation;
    private Vector3 currentPeckPosition;
    private Quaternion currentPeckRotation;
    private float peckWeight;
    private float peckStrike;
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
        if (head)
        {
            headRest = head.localPosition;
            headRestRotation = head.localRotation;
            currentPeckRotation = headRestRotation;
            torso = head.parent.Find("Torso");
            jaw = head.Find("JawPivot");
            if (torso) torsoRestRotation = torso.localRotation;
            if (jaw) jawRestRotation = jaw.localRotation;
        }
        if (beak) beakRest = beak.localPosition;
    }

    private void OnEnable()
    {
        previousBody = transform.position;
        previousForward = player ? player.ModelForward : transform.forward;
        if (head) previousNeutral = head.parent.TransformPoint(headRest);
        inStride = false;
    }

    private void OnDisable()
    {
        if (head) head.SetLocalPositionAndRotation(headRest, headRestRotation);
        if (torso) torso.localRotation = torsoRestRotation;
        if (jaw) jaw.localRotation = jawRestRotation;
        peckWeight = 0f;
        if (beak) beak.localPosition = beakRest;
    }

    private void LateUpdate()
    {
        if (!head) return;

        Vector3 body = transform.position;
        Vector3 travel = body - previousBody;
        Vector3 forward = Vector3.ProjectOnPlane(player ? player.ModelForward : transform.forward, Vector3.up).normalized;
        bool carrying = hands && hands.TryGetHeldLoot(out _);
        if (carrying && Vector3.Dot(travel, forward) < 0f) forward = -forward;
        float distance = Mathf.Max(0f, Vector3.Dot(travel, forward));
        bool turned = Vector3.Dot(previousForward, forward) < 0.65f;
        previousBody = body;
        previousForward = forward;

        Vector3 neutral = head.parent.TransformPoint(headRest);
        if (UpdatePeck(neutral))
        {
            inStride = false;
            distanceInStride = 0f;
            previousNeutral = neutral;
            return;
        }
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
        if (carrying) pose = Vector3.Lerp(neutral, pose, .24f);
        SetHeadPosition(pose, neutral);
    }

    private bool UpdatePeck(Vector3 neutral)
    {
        if (hands && hands.TryGetPeckPose(out var food, out var progress))
        {
            Vector3 target = head.parent.InverseTransformPoint(food);
            var planar = new Vector2(target.x, target.z);
            float alignment = planar.sqrMagnitude > .0025f ? planar.normalized.y : 1f;
            float peckProgress = Mathf.InverseLerp(.09f, 1f, progress);
            float weight = Mathf.Min(peckProgress * 9f, (1f - peckProgress) * 8f) *
                Mathf.InverseLerp(.75f, .98f, alignment);
            peckWeight = Mathf.SmoothStep(0f, 1f, weight);
            float cycle = Mathf.Repeat(peckProgress * 4f, 1f);
            peckStrike = Mathf.Pow(Mathf.Sin(cycle * Mathf.PI), 2f);

            // Keep the neck in front of the chest while the body finishes turning.
            target = new Vector3(Mathf.Clamp(planar.x, -.14f, .14f),
                Mathf.Clamp(target.y, .06f, 1.1f), Mathf.Clamp(planar.y, .14f, .79f));
            float yaw = Mathf.Clamp(Mathf.Atan2(target.x, target.z) * Mathf.Rad2Deg, -22f, 22f);
            float pitch = Mathf.Lerp(Mathf.Clamp((headRest.y - target.y) * 74f, 8f, 59f), 70f, peckStrike * .42f);
            currentPeckRotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(pitch, 0f, 0f) * headRestRotation;
            currentPeckPosition = target + Vector3.up * Mathf.Lerp(.20f, .015f, peckStrike) -
                currentPeckRotation * new Vector3(0f, -.025f, .32f);
            currentPeckPosition.x = Mathf.Clamp(currentPeckPosition.x, headRest.x - .12f, headRest.x + .12f);
            currentPeckPosition.z = Mathf.Max(.035f, currentPeckPosition.z);
        }
        else
            peckWeight = Mathf.MoveTowards(peckWeight, 0f, Time.deltaTime * 8f);

        head.localRotation = Quaternion.Slerp(headRestRotation, currentPeckRotation, peckWeight);
        if (torso) torso.localRotation = torsoRestRotation * Quaternion.Euler(20f * peckWeight, 0f, 0f);
        if (jaw) jaw.localRotation = jawRestRotation * Quaternion.Euler(18f * peckStrike * peckWeight, 0f, 0f);
        if (peckWeight <= 0f) return false;
        SetHeadPosition(head.parent.TransformPoint(Vector3.Lerp(headRest, currentPeckPosition, peckWeight)), neutral);
        return true;
    }

    private void SetHeadPosition(Vector3 position, Vector3 neutral)
    {
        head.position = position;
        if (beak && !beak.IsChildOf(head))
            beak.position = beak.parent.TransformPoint(beakRest) + (position - neutral);
    }
}
