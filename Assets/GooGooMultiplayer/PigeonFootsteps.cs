using UnityEngine;

[DefaultExecutionOrder(145)]
[DisallowMultipleComponent]
public sealed class PigeonFootsteps : MonoBehaviour
{
    [SerializeField] private Transform model;
    [SerializeField, Min(.15f)] private float strideLength = .60f;
    [SerializeField, Min(0f)] private float stepHeight = .077f;
    [SerializeField, Min(0f)] private float forwardReach = .16f;
    [SerializeField, Min(1f)] private float poseResponse = 22f;
    [SerializeField] private LayerMask groundMask = (1 << 0) | (1 << 1) | (1 << 9);

    private const float StanceFraction = .54f;

    private struct Part
    {
        public Transform joint;
        public Vector3 position;
        public Quaternion rotation;

        public Part(Transform joint)
        {
            this.joint = joint;
            position = joint ? joint.localPosition : Vector3.zero;
            rotation = joint ? joint.localRotation : Quaternion.identity;
        }
    }

    private sealed class Foot
    {
        public Part leg;
        public Part foot;
        public Part[] toes;
        public Vector3 legScale;
        public Vector3 hip;
        public Vector3 ankle;
        public float restLength;
    }

    private PigeonPlayerController player;
    private PigeonHandGrabber hands;
    private CharacterController motor;
    private Foot left;
    private Foot right;
    private Vector3 previousPosition;
    private Vector3 travelDirection = Vector3.forward;
    private float phase;
    private float motionBlend;
    private float airBlend;
    private float reverseCarryBlend;

    private void Awake()
    {
        player = GetComponent<PigeonPlayerController>();
        hands = GetComponent<PigeonHandGrabber>();
        motor = GetComponent<CharacterController>();
        if (!model) return;
        left = CacheFoot("Left");
        right = CacheFoot("Right");
    }

    private void OnEnable() => previousPosition = transform.position;

    private void OnDisable()
    {
        if (left != null) DrawFoot(left, Vector3.zero, 0f);
        if (right != null) DrawFoot(right, Vector3.zero, 0f);
        phase = motionBlend = airBlend = reverseCarryBlend = 0f;
    }

    private Foot CacheFoot(string side)
    {
        var leg = new Part(model.Find(side + " leg"));
        var foot = new Part(model.Find(side + " foot"));
        if (!leg.joint || !foot.joint) return null;

        Vector3 scale = leg.joint.localScale;
        Vector3 axis = leg.rotation * Vector3.up * (scale.y * .48f);
        var toes = new Part[3];
        for (int i = 0; i < toes.Length; i++) toes[i] = new Part(model.Find(side + " toe " + (i + 1)));
        return new Foot
        {
            leg = leg, foot = foot, toes = toes, legScale = scale, hip = leg.position + axis,
            ankle = leg.position - axis, restLength = axis.magnitude * 2f
        };
    }

    private void LateUpdate()
    {
        if (left == null || right == null) return;
        Vector3 position = transform.position;
        Vector3 move = Vector3.ProjectOnPlane(position - previousPosition, Vector3.up);
        previousPosition = position;
        float delta = Time.deltaTime;
        bool active = player && player.IsSpawned && !player.IsActionLocked && model.gameObject.activeInHierarchy;
        bool grounded = active && (player.IsOwner
            ? motor && motor.isGrounded
            : Physics.Raycast(position + Vector3.up * .12f, Vector3.down, .34f, groundMask, QueryTriggerInteraction.Ignore));
        float distance = move.magnitude;
        bool walking = grounded && distance > .06f * delta && distance < .85f;
        float blend = 1f - Mathf.Exp(-poseResponse * delta);
        motionBlend = Mathf.Lerp(motionBlend, walking ? 1f : 0f, blend);
        airBlend = Mathf.Lerp(airBlend, active && !grounded ? 1f : 0f, blend);
        bool carrying = hands && hands.TryGetHeldLoot(out _);
        bool backingUp = walking && carrying && Vector3.Dot(move, model.forward) < 0f;
        reverseCarryBlend = Mathf.Lerp(reverseCarryBlend, backingUp ? 1f : 0f, blend);
        if (walking)
        {
            Vector3 direction = model.InverseTransformDirection(move / distance);
            travelDirection = carrying ? Vector3.Lerp(travelDirection, direction, blend) : direction;
            float stride = strideLength * Mathf.Lerp(1f, .72f, reverseCarryBlend);
            phase = Mathf.Repeat(phase + distance / Mathf.Max(.15f, stride), 1f);
        }

        Pose(left, phase);
        Pose(right, Mathf.Repeat(phase + .5f, 1f));
    }

    private void Pose(Foot foot, float cycle)
    {
        float stride;
        float lift = 0f;
        float pitch = 0f;
        if (cycle < StanceFraction)
            stride = Mathf.Lerp(forwardReach, -forwardReach, cycle / StanceFraction);
        else
        {
            float swing = (cycle - StanceFraction) / (1f - StanceFraction);
            stride = Mathf.Lerp(-forwardReach, forwardReach, Mathf.SmoothStep(0f, 1f, swing));
            lift = Mathf.Sin(swing * Mathf.PI) * stepHeight;
            pitch = -Mathf.Sin(swing * Mathf.PI) * 13f;
        }

        stride *= Mathf.Lerp(1f, .68f, reverseCarryBlend);
        lift *= Mathf.Lerp(1f, .83f, reverseCarryBlend);
        Vector3 offset = (travelDirection * stride + Vector3.up * lift) * motionBlend;
        offset += new Vector3(0f, .055f, -.085f) * airBlend;
        DrawFoot(foot, offset, pitch * motionBlend + 9f * airBlend);
    }

    private static void DrawFoot(Foot foot, Vector3 offset, float pitch)
    {
        Vector3 ankle = foot.ankle + offset;
        Vector3 leg = foot.hip - ankle;
        foot.leg.joint.localPosition = (foot.hip + ankle) * .5f;
        foot.leg.joint.localRotation = Quaternion.FromToRotation(foot.leg.rotation * Vector3.up, leg) * foot.leg.rotation;
        Vector3 scale = foot.legScale;
        scale.y *= leg.magnitude / Mathf.Max(.001f, foot.restLength);
        foot.leg.joint.localScale = scale;
        Quaternion tilt = Quaternion.Euler(pitch, 0f, 0f);
        PosePart(foot.foot, foot.foot.position, offset, tilt);
        foreach (var toe in foot.toes)
            if (toe.joint) PosePart(toe, foot.foot.position, offset, tilt);
    }

    private static void PosePart(Part part, Vector3 pivot, Vector3 offset, Quaternion tilt)
    {
        part.joint.localPosition = pivot + offset + tilt * (part.position - pivot);
        part.joint.localRotation = tilt * part.rotation;
    }
}
