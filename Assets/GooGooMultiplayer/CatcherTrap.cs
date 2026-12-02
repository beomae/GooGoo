using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

[RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(Rigidbody))]
[RequireComponent(typeof(BoxCollider))]
public sealed class CatcherTrap : NetworkBehaviour
{
    public readonly NetworkVariable<bool> hasVictim = new();
    private PigeonPlayerController victim;
    private float releaseAt;
    private bool spent;

    private void Update()
    {
        if (IsSpawned && IsServer && hasVictim.Value &&
            (!victim || !victim.IsSpawned || victim.isCaptured.Value || Time.time >= releaseAt))
            FreeServer();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsSpawned || !IsServer || spent) return;
        var player = other.GetComponentInParent<PigeonPlayerController>();
        if (!player || !player.TryTrapServer(this)) return;
        spent = true;
        victim = player;
        releaseAt = Time.time + 2.5f;
        hasVictim.Value = true;
        NetworkLootItem.EmitNoiseServer(transform.position, 45f);
    }

    internal void FreeServer()
    {
        if (!IsSpawned || !IsServer || !hasVictim.Value) return;
        ReleaseVictimServer();
        NetworkObject.Despawn(true);
    }

    private void ReleaseVictimServer()
    {
        if (victim && victim.IsSpawned) victim.ClearTrapServer(this);
        victim = null;
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer) ReleaseVictimServer();
    }
}
