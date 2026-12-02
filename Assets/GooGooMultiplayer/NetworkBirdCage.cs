using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

[RequireComponent(typeof(NetworkObject), typeof(NetworkTransform))]
public sealed class NetworkBirdCage : NetworkBehaviour
{
    [SerializeField] private Transform capturePoint;
    [SerializeField] private Transform releasePoint;
    [SerializeField] private Transform handle;
    [SerializeField] private Animator door;
    [SerializeField] private GameObject closedDoorVisual;
    [SerializeField, Min(0.1f)] private float rescueSeconds = 3;
    [SerializeField, Min(0)] private float recaptureDelay = 2f;

    public readonly NetworkVariable<float> rescueProgress = new();
    public readonly NetworkVariable<bool> doorOpen = new(true);

    private PigeonPlayerController prisoner;
    private PigeonHandGrabber rescuer;
    private float lastRefresh;
    private float nextCaptureTime;

    public bool HasPrisoner => !doorOpen.Value;
    internal Vector3 HandlePosition => handle ? handle.position : transform.position;

    public override void OnNetworkSpawn()
    {
        doorOpen.OnValueChanged += AnimateDoor;
        AnimateDoor(false, doorOpen.Value);
    }

    public override void OnNetworkDespawn()
    {
        doorOpen.OnValueChanged -= AnimateDoor;
        if (IsServer && prisoner && prisoner.IsSpawned)
            prisoner.SetCapturedServer(false, releasePoint ? releasePoint.position : transform.position);
    }

    private void AnimateDoor(bool previous, bool open)
    {
        if (door && door.runtimeAnimatorController) door.SetBool("Open", open);
        if (closedDoorVisual) closedDoorVisual.SetActive(!open);
    }

    internal bool TryCaptureServer(PigeonPlayerController player)
    {
        if (!IsSpawned || !IsServer || HasPrisoner || Time.time < nextCaptureTime || !capturePoint || !releasePoint ||
            !player || !player.IsSpawned || player.isCaptured.Value) return false;
        prisoner = player;
        doorOpen.Value = false;
        player.SetCapturedServer(true, capturePoint.position);
        return true;
    }

    internal void RefreshRescueServer(PigeonHandGrabber hand, bool holding)
    {
        if (!IsServer || !HasPrisoner) return;
        if (!holding)
        {
            if (rescuer == hand) ResetRescue();
            return;
        }
        if ((rescuer && rescuer != hand) || !hand.CanRescue(HandlePosition)) return;
        rescuer = hand;
        lastRefresh = Time.unscaledTime;
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer || !HasPrisoner) return;
        if (!prisoner || !prisoner.IsSpawned)
        {
            OpenServer();
            return;
        }
        if (!rescuer || !rescuer.CanRescue(HandlePosition) || Time.unscaledTime - lastRefresh > 0.5f)
        {
            ResetRescue();
            return;
        }
        rescueProgress.Value = Mathf.MoveTowards(rescueProgress.Value, 1, Time.deltaTime / rescueSeconds);
        if (rescueProgress.Value >= 1) OpenServer();
    }

    private void OpenServer()
    {
        if (prisoner && prisoner.IsSpawned) prisoner.SetCapturedServer(false, releasePoint.position);
        prisoner = null;
        doorOpen.Value = true;
        nextCaptureTime = Time.time + recaptureDelay;
        ResetRescue();
    }

    private void ResetRescue()
    {
        rescuer = null;
        rescueProgress.Value = 0;
    }
}
