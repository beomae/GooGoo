using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PigeonPlayerController))]
public sealed class PigeonHandGrabber : NetworkBehaviour
{
    [SerializeField] private Transform handSocket;
    [SerializeField] private Transform overheadCarryAnchor;
    [SerializeField] private Animator animator;
    [SerializeField] private LayerMask lootMask;
    [SerializeField] private LayerMask cageMask;
    [SerializeField] private LayerMask dumpsterMask;
    [SerializeField] private LayerMask trapMask;
    [SerializeField] private LayerMask latchMask;
    [SerializeField] private LayerMask obstructionMask;
    [SerializeField] private float reach = 2.2f;
    [SerializeField, Min(.1f)] private float throwSpeed = 10f;
    [SerializeField, Range(.1f, 1f)] private float minimumThrowFraction = .45f;
    [SerializeField, Min(.1f)] private float fullChargeSeconds = 1f;

    private static readonly NetworkObjectReference EmptyHand = new((NetworkObject)null);
    private readonly NetworkVariable<NetworkObjectReference> heldLoot = new(EmptyHand);
    private NetworkLootItem serverLoot;
    private NetworkLootItem reservedFood;
    private readonly NetworkVariable<NetworkObjectReference> eatingFood = new(EmptyHand);
    private readonly NetworkVariable<double> eatEndsAt = new();
    private const double EatDuration = 2d;

    internal bool IsEating => IsSpawned && eatEndsAt.Value > 0d;
    private float EatProgress => Mathf.Clamp01((float)(1d - (eatEndsAt.Value - NetworkManager.ServerTime.Time) / EatDuration));

    internal bool TryGetPeckPose(out Vector3 position, out float progress)
    {
        position = default;
        progress = 0f;
        if (!IsEating || !eatingFood.Value.TryGet(out var food, NetworkManager)) return false;
        position = food.transform.position;
        if (food.TryGetComponent<Collider>(out var collider)) position.y = collider.bounds.max.y;
        progress = EatProgress;
        return true;
    }
    private NetworkBirdCage requestedCage;
    private NetworkDumpster requestedDumpster;
    private float nextAction;
    private float nextRescueRefresh;
    private PigeonPlayerController player;
    private NetworkLootItem aimedLoot;
    private NetworkLootItem serverAimedLoot;
    private double aimStartedAt;
    private double serverAimStartedAt;
    private float HeldSeconds => (float)(Time.unscaledTimeAsDouble - aimStartedAt);
    private float ChargeFraction(float seconds) => Mathf.Clamp01(seconds / fullChargeSeconds);
    private float ChargedThrowSpeed(float seconds) => throwSpeed * Mathf.Lerp(minimumThrowFraction, 1f, ChargeFraction(seconds));
    private LineRenderer throwGuide;
    private Material throwGuideMaterial;
    private const int GuideSegments = 50;
    private const float GuideStep = .05f;

    internal bool IsCarrying => IsSpawned && (IsServer ? serverLoot != null : !heldLoot.Value.Equals(EmptyHand));
    internal bool CanInteract => IsSpawned && player && !player.IsActionLocked && !IsEating;
    internal Vector3 HandPosition => handSocket ? handSocket.position : transform.position + transform.forward;
    internal Quaternion HandRotation => handSocket ? handSocket.rotation : transform.rotation;
    internal Vector3 CarryBottom => overheadCarryAnchor ? overheadCarryAnchor.position : transform.position + Vector3.up * 1.12f;

    internal bool TryGetHeldLoot(out NetworkLootItem loot)
    {
        loot = null;
        return IsSpawned && !heldLoot.Value.Equals(EmptyHand) && heldLoot.Value.TryGet(out var item, NetworkManager) &&
            item.TryGetComponent(out loot) && !loot.isCollected.Value;
    }

    internal int HeavyCarrierCount
    {
        get
        {
            if (heldLoot.Value.Equals(EmptyHand) || !heldLoot.Value.TryGet(out var item, NetworkManager) ||
                !item.TryGetComponent(out NetworkLootItem loot) || !loot.RequiresPartner) return 0;
            return loot.carrierCount.Value;
        }
    }

    public override void OnNetworkSpawn()
    {
        player = GetComponent<PigeonPlayerController>();
        heldLoot.OnValueChanged += AnimateGrip;
        AnimateGrip(EmptyHand, heldLoot.Value);
    }

    public override void OnNetworkDespawn()
    {
        CancelAim();
        heldLoot.OnValueChanged -= AnimateGrip;
        if (IsServer)
        {
            if (reservedFood) reservedFood.ReleaseEatingServer(this);
            reservedFood = null;
            if (serverLoot) serverLoot.DropServer(this);
        }
        requestedCage = null;
        requestedDumpster = null;
    }

    private void OnDisable() => CancelAim();

    public override void OnDestroy()
    {
        if (throwGuideMaterial) Destroy(throwGuideMaterial);
        base.OnDestroy();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) CancelAim();
    }

    private void AnimateGrip(NetworkObjectReference previous, NetworkObjectReference current)
    {
        if (!previous.Equals(current)) CancelAim();
        if (!animator || !animator.runtimeAnimatorController) return;
        bool carrying = !current.Equals(EmptyHand);
        animator.SetBool("Holding", carrying);
        if (!previous.Equals(current)) animator.SetTrigger(carrying ? "Grab" : "Release");
    }

    private void Update()
    {
        if (IsServer && IsEating) UpdateEatingServer();
        var keyboard = Keyboard.current;
        if (!IsOwner || !CanInteract)
        {
            CancelAim();
            return;
        }

        var click = Mouse.current?.leftButton;
        if (Cursor.lockState != CursorLockMode.Locked) CancelAim();
        else if (keyboard == null || !keyboard.eKey.wasPressedThisFrame)
            UpdateThrowInput(click?.wasPressedThisFrame == true, click?.isPressed == true, click?.wasReleasedThisFrame == true);

        if (keyboard?.eKey.wasPressedThisFrame == true && !heldLoot.Value.Equals(EmptyHand))
        {
            CancelAim();
            DropServerRpc();
        }
        else if (keyboard?.eKey.wasPressedThisFrame == true)
        {
            switch (SelectInteraction())
            {
                case CatcherTrap trap:
                    FreeTrapServerRpc(trap.NetworkObject);
                    break;
                case NetworkWindowLatch latch:
                    OpenWindowLatchServerRpc(latch.NetworkObject);
                    break;
                case NetworkBirdCage cage:
                    requestedCage = cage;
                    RefreshRescueServerRpc(cage.NetworkObject, true);
                    nextRescueRefresh = Time.unscaledTime + 0.15f;
                    break;
                case NetworkDumpster dumpster:
                    requestedDumpster = dumpster;
                    RefreshDumpsterServerRpc(dumpster.NetworkObject, true);
                    nextRescueRefresh = Time.unscaledTime + 0.15f;
                    break;
                case NetworkLootItem food when food.IsFood:
                    EatServerRpc(food.NetworkObject);
                    break;
            }
        }

        if (requestedDumpster && (keyboard == null || !keyboard.eKey.isPressed || Time.unscaledTime >= nextRescueRefresh))
        {
            bool holding = keyboard?.eKey.isPressed == true && !requestedDumpster.isOpened.Value;
            RefreshDumpsterServerRpc(requestedDumpster.NetworkObject, holding);
            nextRescueRefresh = Time.unscaledTime + 0.15f;
            if (!holding) requestedDumpster = null;
        }

        if (requestedCage && (keyboard == null || !keyboard.eKey.isPressed || Time.unscaledTime >= nextRescueRefresh))
        {
            bool holding = keyboard?.eKey.isPressed == true;
            RefreshRescueServerRpc(requestedCage.NetworkObject, holding);
            nextRescueRefresh = Time.unscaledTime + 0.15f;
            if (!holding) requestedCage = null;
        }

    }

    private void UpdateThrowInput(bool pressed, bool heldDown, bool released)
    {
        if (pressed)
        {
            if (TryGetHeldLoot(out var held))
            {
                if (held.CanThrowFrom(this))
                {
                    aimedLoot = held;
                    aimStartedAt = Time.unscaledTimeAsDouble;
                    StartAimServerRpc(held.NetworkObject);
                }
            }
            else if (heldLoot.Value.Equals(EmptyHand) && FindGrabbableLoot() is { } nearby)
            {
                GrabServerRpc(nearby.NetworkObject);
                return;
            }
        }

        if (!aimedLoot) return;
        if (!aimedLoot.CanThrowFrom(this) || !TryGetHeldLoot(out var current) || current != aimedLoot)
        {
            CancelAim();
            return;
        }
        if (released)
        {
            var target = new NetworkObjectReference(aimedLoot.NetworkObject);
            float duration = HeldSeconds;
            CancelAim();
            ThrowServerRpc(target, player.ThrowAim, duration);
        }
        else if (!heldDown) CancelAim();
    }

    private void LateUpdate()
    {
        if (!aimedLoot) return;
        if (!IsOwner || !CanInteract)
        {
            CancelAim();
            return;
        }

        if (!throwGuide)
        {
            var shader = Shader.Find("Sprites/Default");
            if (!shader) return;
            var guide = new GameObject("Local throw trajectory");
            guide.transform.SetParent(transform, false);
            throwGuide = guide.AddComponent<LineRenderer>();
            throwGuideMaterial = new Material(shader);
            throwGuide.sharedMaterial = throwGuideMaterial;
            throwGuide.useWorldSpace = true;
            throwGuide.startWidth = .045f;
            throwGuide.endWidth = .025f;
            throwGuide.startColor = new Color(.72f, .98f, 1f);
            throwGuide.endColor = new Color(.35f, .85f, 1f);
            throwGuide.numCapVertices = 4;
        }

        var body = aimedLoot.GetComponent<Rigidbody>();
        Vector3 start = body.position;
        Vector3 previous = start;
        Vector3 velocity = NetworkLootItem.GetThrowVelocity(player.ThrowAim, ChargedThrowSpeed(HeldSeconds));
        Vector3 gravity = body.useGravity ? Physics.gravity : Vector3.zero;
        throwGuide.positionCount = GuideSegments + 1;
        throwGuide.SetPosition(0, start);
        for (int i = 1; i <= GuideSegments; i++)
        {
            float time = i * GuideStep;
            Vector3 next = start + velocity * time + gravity * (.5f * time * time);
            if (Physics.Linecast(previous, next, out var hit, obstructionMask.value | (1 << 1), QueryTriggerInteraction.Ignore))
            {
                throwGuide.SetPosition(i, hit.point);
                throwGuide.positionCount = i + 1;
                break;
            }
            throwGuide.SetPosition(i, next);
            previous = next;
        }
        throwGuide.enabled = true;
    }

    private void CancelAim()
    {
        aimedLoot = null;
        if (throwGuide) throwGuide.enabled = false;
    }

    private NetworkLootItem FindGrabbableLoot() =>
        FindNearest<NetworkLootItem>(lootMask, item => !item.IsFood && !item.isCollected.Value &&
            (!item.isHeld.Value || (item.RequiresPartner && item.carrierCount.Value == 1)));

    private NetworkBehaviour SelectInteraction()
    {
        var trap = FindNearest<CatcherTrap>(trapMask, item => item.hasVictim.Value);
        if (trap) return trap;
        var latch = FindNearest<NetworkWindowLatch>(latchMask, item => !item.isOpen.Value && item.IsInside(HandPosition));
        if (latch) return latch;
        var cage = FindNearest<NetworkBirdCage>(cageMask, item => item.HasPrisoner);
        if (cage) return cage;
        var dumpster = FindNearest<NetworkDumpster>(dumpsterMask, item => !item.isOpened.Value);
        if (dumpster) return dumpster;
        return FindNearest<NetworkLootItem>(lootMask, item => item.IsFood && !item.isCollected.Value && !item.isHeld.Value && CanPeck(item.transform.position));
    }

    internal string GetInteractionHint()
    {
        if (IsEating) return $"먹는 중  ·  {EatProgress:P0}";
        if (!CanInteract) return string.Empty;
        if (TryGetHeldLoot(out var held))
        {
            if (held.CanThrowFrom(this))
                return aimedLoot ? $"투척 충전 {ChargeFraction(HeldSeconds):P0}  ·  [좌클릭 떼기] 던지기"
                    : "[좌클릭 길게] 조준·충전  ·  [E] 내려놓기";
            return held.carrierCount.Value < 2
                ? "[E] 내려놓기  ·  동료와 들면 더 빠르게 이동" : "[E] 내려놓기";
        }

        string interaction = SelectInteraction() switch
        {
            CatcherTrap => "[E] 동료의 덫 풀기",
            NetworkWindowLatch => "[E] 지상문 열기",
            NetworkBirdCage cage => $"[E] 길게  ·  새장 구출 {cage.rescueProgress.Value:P0}",
            NetworkDumpster dumpster => $"[E] 길게  ·  쓰레기통 뒤지기 {dumpster.openProgress.Value:P0}",
            NetworkLootItem food when food.IsFood => "[E] 음식 먹기  ·  2초",
            _ => string.Empty
        };
        var loot = FindGrabbableLoot();
        if (!loot) return interaction;
        string grab = loot.isHeld.Value ? "[좌클릭] 상자 함께 들기" : "[좌클릭] 물건 집기";
        return interaction.Length == 0 ? grab : interaction + "  ·  " + grab;
    }

    private T FindNearest<T>(LayerMask mask, System.Predicate<T> eligible) where T : NetworkBehaviour
    {
        T closest = null;
        float distance = float.PositiveInfinity;
        foreach (Collider hit in Physics.OverlapSphere(HandPosition, reach, mask, QueryTriggerInteraction.Collide))
        {
            var target = hit.GetComponentInParent<T>();
            if (!target || !target.IsSpawned || !eligible(target)) continue;
            Vector3 point = target switch
            {
                NetworkBirdCage cage => cage.HandlePosition,
                NetworkDumpster dumpster => dumpster.HandlePosition,
                NetworkWindowLatch latch => latch.HandlePosition,
                _ => target.transform.position
            };
            float candidate = (point - HandPosition).sqrMagnitude;
            if (candidate >= distance || !CanReach(point)) continue;
            distance = candidate;
            closest = target;
        }
        return closest;
    }

    internal bool CanReach(Vector3 point)
    {
        return (point - HandPosition).sqrMagnitude <= reach * reach &&
            !Physics.Linecast(HandPosition, point, obstructionMask, QueryTriggerInteraction.Ignore);
    }

    internal bool CanRescue(Vector3 point) => CanInteract && !serverLoot && CanReach(point);

    private bool TakeAction()
    {
        if (!CanInteract || Time.unscaledTime < nextAction) return false;
        nextAction = Time.unscaledTime + 0.1f;
        return true;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void EatServerRpc(NetworkObjectReference reference)
    {
        if (!TakeAction() || serverLoot || !reference.TryGet(out var target, NetworkManager) ||
            !target.TryGetComponent(out NetworkLootItem food) || !CanPeck(food.transform.position) ||
            !food.TryReserveEatingServer(this)) return;
        reservedFood = food;
        eatingFood.Value = food.NetworkObject;
        eatEndsAt.Value = NetworkManager.ServerTime.Time + EatDuration;
    }

    private bool CanPeck(Vector3 position)
    {
        Vector3 offset = position - transform.position;
        return Mathf.Abs(offset.y) < 1.2f && Vector3.ProjectOnPlane(offset, Vector3.up).sqrMagnitude <= 1.1f * 1.1f &&
            CanReach(position);
    }

    private void UpdateEatingServer()
    {
        var food = reservedFood;
        bool valid = food && food.IsSpawned && !food.isCollected.Value && !player.IsActionLocked &&
            CanPeck(food.transform.position);
        bool finished = NetworkManager.ServerTime.Time >= eatEndsAt.Value;
        if (valid && !finished) return;

        reservedFood = null;
        eatEndsAt.Value = 0d;
        eatingFood.Value = EmptyHand;
        if (!food) return;
        food.ReleaseEatingServer(this);
        if (valid) food.TryEatServer(player);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void GrabServerRpc(NetworkObjectReference reference)
    {
        if (!TakeAction() || serverLoot || !reference.TryGet(out var target, NetworkManager) ||
            !target.TryGetComponent(out NetworkLootItem loot) || !CanReach(loot.transform.position) ||
            !loot.TryGrabServer(this)) return;
        serverLoot = loot;
        heldLoot.Value = loot.NetworkObject;
        player.StopGlidingServer();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void StartAimServerRpc(NetworkObjectReference reference)
    {
        if (!CanInteract || !serverLoot || !reference.Equals(new NetworkObjectReference(serverLoot.NetworkObject)) ||
            !serverLoot.CanThrowFrom(this)) return;
        serverAimedLoot = serverLoot;
        serverAimStartedAt = Time.unscaledTimeAsDouble;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void ThrowServerRpc(NetworkObjectReference reference, Vector3 aimForward, float duration)
    {
        if (!serverLoot || serverLoot != serverAimedLoot ||
            !reference.Equals(new NetworkObjectReference(serverLoot.NetworkObject))) return;
        serverAimedLoot = null;
        if (!serverLoot.CanThrowFrom(this) || !float.IsFinite(aimForward.x) || !float.IsFinite(aimForward.y) ||
            !float.IsFinite(aimForward.z) || !float.IsFinite(duration) || duration < 0f ||
            aimForward.sqrMagnitude < .99f || aimForward.sqrMagnitude > 1.01f) return;

        float elevation = Mathf.Asin(aimForward.normalized.y) * Mathf.Rad2Deg;
        if (elevation < PigeonPlayerController.MinThrowElevation - .1f ||
            elevation > PigeonPlayerController.MaxThrowElevation + .1f || !TakeAction()) return;

        // Bound the predicted charge by the time observed by the server, allowing slight packet jitter.
        float observed = (float)(Time.unscaledTimeAsDouble - serverAimStartedAt);
        serverLoot.ThrowServer(this, aimForward, ChargedThrowSpeed(Mathf.Min(duration, observed + .08f)));
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void DropServerRpc()
    {
        if (TakeAction() && serverLoot) serverLoot.DropServer(this);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void FreeTrapServerRpc(NetworkObjectReference reference)
    {
        if (!TakeAction() || !reference.TryGet(out var target, NetworkManager) ||
            !target.TryGetComponent(out CatcherTrap trap) || !CanRescue(trap.transform.position)) return;
        trap.FreeServer();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RefreshRescueServerRpc(NetworkObjectReference reference, bool holding)
    {
        if (reference.TryGet(out var target, NetworkManager) && target.TryGetComponent(out NetworkBirdCage cage))
            cage.RefreshRescueServer(this, holding);
    }

    internal void ClearLootServer(NetworkLootItem loot)
    {
        if (serverLoot != loot) return;
        serverLoot = null;
        serverAimedLoot = null;
        if (IsSpawned) heldLoot.Value = EmptyHand;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void OpenWindowLatchServerRpc(NetworkObjectReference reference)
    {
        if (TakeAction() && reference.TryGet(out var target, NetworkManager) &&
            target.TryGetComponent(out NetworkWindowLatch latch)) latch.TryOpenServer(this);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void RefreshDumpsterServerRpc(NetworkObjectReference reference, bool holding)
    {
        if (reference.TryGet(out var target, NetworkManager) && target.TryGetComponent(out NetworkDumpster dumpster))
            dumpster.RefreshOpenServer(this, holding);
    }
}
