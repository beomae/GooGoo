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
    [SerializeField] private float throwSpeed = 10f;

    private static readonly NetworkObjectReference EmptyHand = new((NetworkObject)null);
    private readonly NetworkVariable<NetworkObjectReference> heldLoot = new(EmptyHand);
    private NetworkLootItem serverLoot;
    private NetworkBirdCage requestedCage;
    private NetworkDumpster requestedDumpster;
    private float nextAction;
    private float nextRescueRefresh;
    private PigeonPlayerController player;

    internal bool CanInteract => IsSpawned && player && !player.IsActionLocked;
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
        heldLoot.OnValueChanged -= AnimateGrip;
        if (IsServer && serverLoot) serverLoot.DropServer(this);
        requestedCage = null;
        requestedDumpster = null;
    }

    private void AnimateGrip(NetworkObjectReference previous, NetworkObjectReference current)
    {
        if (!animator || !animator.runtimeAnimatorController) return;
        bool carrying = !current.Equals(EmptyHand);
        animator.SetBool("Holding", carrying);
        if (!previous.Equals(current)) animator.SetTrigger(carrying ? "Grab" : "Release");
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (!IsOwner || !CanInteract || keyboard == null) return;

        if (keyboard.eKey.wasPressedThisFrame && !heldLoot.Value.Equals(EmptyHand))
        {
            DropServerRpc();
        }
        else if (keyboard.eKey.wasPressedThisFrame)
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
                case NetworkLootItem loot:
                    GrabServerRpc(loot.NetworkObject);
                    break;
            }
        }

        if (requestedDumpster && (!keyboard.eKey.isPressed || Time.unscaledTime >= nextRescueRefresh))
        {
            bool holding = keyboard.eKey.isPressed && !requestedDumpster.isOpened.Value;
            RefreshDumpsterServerRpc(requestedDumpster.NetworkObject, holding);
            nextRescueRefresh = Time.unscaledTime + 0.15f;
            if (!holding) requestedDumpster = null;
        }

        if (requestedCage && (!keyboard.eKey.isPressed || Time.unscaledTime >= nextRescueRefresh))
        {
            bool holding = keyboard.eKey.isPressed;
            RefreshRescueServerRpc(requestedCage.NetworkObject, holding);
            nextRescueRefresh = Time.unscaledTime + 0.15f;
            if (!holding) requestedCage = null;
        }

        if (Mouse.current?.leftButton.wasPressedThisFrame == true) ThrowServerRpc();
    }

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
        return FindNearest<NetworkLootItem>(lootMask, item => !item.isCollected.Value &&
            (!item.isHeld.Value || (item.RequiresPartner && item.carrierCount.Value == 1)));
    }

    internal string GetInteractionHint()
    {
        if (!CanInteract) return string.Empty;
        if (TryGetHeldLoot(out var held))
        {
            if (held.CanThrowFrom(this)) return "[E] 내려놓기  ·  [좌클릭] 던지기";
            return held.carrierCount.Value < 2
                ? "[E] 내려놓기  ·  동료와 들면 더 빠르게 이동" : "[E] 내려놓기";
        }

        return SelectInteraction() switch
        {
            CatcherTrap => "[E] 동료의 덫 풀기",
            NetworkWindowLatch => "[E] 지상문 열기",
            NetworkBirdCage cage => $"[E] 길게  ·  새장 구출 {cage.rescueProgress.Value:P0}",
            NetworkDumpster dumpster => $"[E] 길게  ·  쓰레기통 뒤지기 {dumpster.openProgress.Value:P0}",
            NetworkLootItem item when item.RequiresPartner && item.isHeld.Value => "[E] 상자 함께 들기",
            NetworkLootItem => "[E] 전리품 집기",
            _ => string.Empty
        };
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
    private void GrabServerRpc(NetworkObjectReference reference)
    {
        if (!TakeAction() || serverLoot || !reference.TryGet(out var target, NetworkManager) ||
            !target.TryGetComponent(out NetworkLootItem loot) || !CanReach(loot.transform.position) ||
            !loot.TryGrabServer(this)) return;
        serverLoot = loot;
        heldLoot.Value = loot.NetworkObject;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void ThrowServerRpc()
    {
        if (TakeAction() && serverLoot) serverLoot.ThrowServer(this, throwSpeed);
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
