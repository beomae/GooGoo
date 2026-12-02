using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

[RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(Rigidbody))]
[RequireComponent(typeof(BoxCollider))]
public sealed class SlipHazard : NetworkBehaviour
{
    [SerializeField, Min(1)] private float lifetime = 25f;
    private float expiresAt;
    private bool consumed;

    public override void OnNetworkSpawn()
    {
        consumed = false;
        expiresAt = Time.time + lifetime;
    }

    private void Update()
    {
        if (IsSpawned && IsServer && Time.time >= expiresAt) NetworkObject.Despawn();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsSpawned || !IsServer || consumed) return;
        var catcher = other.GetComponentInParent<BirdCatcherAI>();
        if (!catcher || !catcher.TryStunServer()) return;
        consumed = true;
        NetworkObject.Despawn();
    }
}
