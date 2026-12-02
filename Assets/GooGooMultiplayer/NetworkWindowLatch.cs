using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NetworkObject), typeof(NetworkTransform))]
public sealed class NetworkWindowLatch : NetworkBehaviour
{
    [SerializeField] private Transform handle;
    [SerializeField] private Transform door;
    [SerializeField] private Collider doorCollider;
    [SerializeField] private NavMeshObstacle doorObstacle;
    [SerializeField] private float openAngle = 100f;

    public readonly NetworkVariable<bool> isOpen = new(false);
    private Quaternion closedRotation;

    internal Vector3 HandlePosition => handle ? handle.position : transform.position;
    internal bool IsInside(Vector3 point) => !handle || Vector3.Dot(point - handle.position, handle.forward) >= 0;

    private void Awake()
    {
        if (door) closedRotation = door.localRotation;
    }

    public override void OnNetworkSpawn()
    {
        isOpen.OnValueChanged += ApplyOpen;
        ApplyOpen(false, isOpen.Value);
    }

    public override void OnNetworkDespawn()
    {
        isOpen.OnValueChanged -= ApplyOpen;
        ApplyOpen(true, false);
    }

    internal void TryOpenServer(PigeonHandGrabber hand)
    {
        if (!IsSpawned || !IsServer || isOpen.Value || !hand.CanRescue(HandlePosition)) return;
        if (!IsInside(hand.HandPosition)) return;
        isOpen.Value = true;
    }

    private void ApplyOpen(bool previous, bool open)
    {
        if (door) door.localRotation = closedRotation * Quaternion.Euler(0, open ? openAngle : 0, 0);
        if (doorCollider) doorCollider.enabled = !open;
        if (doorObstacle) doorObstacle.enabled = !open;
    }
}
