using System;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

[RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(Rigidbody))]
[RequireComponent(typeof(NetworkRigidbody))]
public sealed class NetworkLootItem : NetworkBehaviour
{
    [SerializeField, Min(1)] private int score = 100;
    [SerializeField] private bool requiresPartner;
    [SerializeField, Min(0)] private float noiseSpeed = 4;
    [SerializeField, Min(0)] private float noiseRadius = 10;

    [SerializeField, Min(0)] private float foodStaminaBonus;
    [SerializeField, Min(0)] private float stunImpactSpeed = 4f;
    private float thrownUntil;
    private PigeonHandGrabber eatingReservation;

    internal bool IsFood => foodStaminaBonus > 0f;

    public readonly NetworkVariable<bool> isHeld = new();
    public readonly NetworkVariable<bool> isCollected = new(false);
    public readonly NetworkVariable<int> carrierCount = new();
    private static readonly NetworkObjectReference NoCarrier = new((NetworkObject)null);
    private readonly NetworkVariable<NetworkObjectReference> primaryCarrier = new(NoCarrier);
    private readonly NetworkVariable<NetworkObjectReference> secondCarrier = new(NoCarrier);
    public static event Action<Vector3, float> OnNoiseEmitted;

    private Rigidbody body;
    private Renderer[] renderers;
    private Collider[] colliders;
    private PigeonOnlyGap[] narrowGaps;
    private Vector3 lastPhysicsPosition;
    private bool[] rendererDefaults;
    private bool[] colliderDefaults;
    private PigeonHandGrabber primary;
    private PigeonHandGrabber partner;
    private CharacterController ignoredPrimary;
    private CharacterController ignoredPartner;
    private float nextNoise;

    internal int Score => score;
    internal bool RequiresPartner => requiresPartner;
    internal bool CanThrowFrom(PigeonHandGrabber hand) =>
        !requiresPartner || (carrierCount.Value == 2 && primaryCarrier.Value.Equals(new NetworkObjectReference(hand.NetworkObject)));

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        renderers = GetComponentsInChildren<Renderer>(true);
        colliders = GetComponentsInChildren<Collider>(true);
        rendererDefaults = Array.ConvertAll(renderers, item => item.enabled);
        colliderDefaults = Array.ConvertAll(colliders, item => item.enabled);
    }

    public override void OnNetworkSpawn()
    {
        thrownUntil = 0f;
        eatingReservation = null;
        if (IsServer && requiresPartner) narrowGaps = FindObjectsByType<PigeonOnlyGap>();
        lastPhysicsPosition = body.position;
        if (IsServer) NetworkObject.DontDestroyWithOwner = true;
        isCollected.OnValueChanged += ApplyCollected;
        ApplyCollected(false, isCollected.Value);
        RefreshCarrierCollisions();
    }

    internal bool TryGrabServer(PigeonHandGrabber hand)
    {
        if (!IsServer || !IsSpawned || isCollected.Value || IsFood || !CompareTag("LootItem")) return false;
        if (!isHeld.Value)
        {
            thrownUntil = 0f;
            primary = hand;
            primaryCarrier.Value = hand.NetworkObject;
            RefreshCarrierCollisions();
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.isKinematic = true;
            NetworkObject.ChangeOwnership(hand.OwnerClientId);
            isHeld.Value = true;
            carrierCount.Value = 1;
            return true;
        }

        if (!requiresPartner || partner || !primary || primary == hand) return false;
        partner = hand;
        secondCarrier.Value = hand.NetworkObject;
        RefreshCarrierCollisions();
        carrierCount.Value = 2;
        return true;
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || isCollected.Value) return;
        RefreshCarrierCollisions();
        if (!IsServer) return;
        if (!isHeld.Value)
        {
            if (CrossesNarrowGap(lastPhysicsPosition, body.position))
            {
                body.position = lastPhysicsPosition;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            lastPhysicsPosition = body.position;
            return;
        }
        lastPhysicsPosition = body.position;
        if (!primary || !primary.CanInteract || (partner && !partner.CanInteract) ||
            (partner && Vector3.Distance(primary.HandPosition, partner.HandPosition) > 4f))
        {
            ReleaseServer(Vector3.zero);
            return;
        }

        Vector3 position = primary.CarryBottom;
        if (partner) position = (position + partner.CarryBottom) * 0.5f;
        if (TryGetCarryBounds(out var bounds))
            position.y += Mathf.Max(.10f, body.position.y - bounds.min.y);
        Vector3 next = Vector3.MoveTowards(body.position, position, 8f * Time.fixedDeltaTime);
        if (CrossesNarrowGap(body.position, next))
        {
            ReleaseServer(Vector3.zero);
            return;
        }
        body.MovePosition(next);
        body.MoveRotation(primary.HandRotation);
    }

    private void RefreshCarrierCollisions()
    {
        SetIgnoredCarrier(ref ignoredPrimary, ResolveCarrier(primaryCarrier.Value));
        SetIgnoredCarrier(ref ignoredPartner, ResolveCarrier(secondCarrier.Value));
    }

    private CharacterController ResolveCarrier(NetworkObjectReference reference)
    {
        return !reference.Equals(NoCarrier) && reference.TryGet(out var carrier, NetworkManager) &&
            carrier.TryGetComponent(out CharacterController controller) ? controller : null;
    }

    private void SetIgnoredCarrier(ref CharacterController current, CharacterController next)
    {
        if (current == next) return;
        foreach (var itemCollider in colliders)
        {
            if (!itemCollider) continue;
            if (current) Physics.IgnoreCollision(itemCollider, current, false);
            if (next) Physics.IgnoreCollision(itemCollider, next, true);
        }
        current = next;
    }

    private bool CrossesNarrowGap(Vector3 before, Vector3 after)
    {
        if (narrowGaps == null) return false;
        float liftAllowance = isHeld.Value && TryGetCarryBounds(out var bounds) ? bounds.extents.y + .15f : 0f;
        foreach (var gap in narrowGaps)
            if (gap && gap.Crossed(before, after, liftAllowance)) return true;
        return false;
    }

    internal bool TryGetCarryBounds(out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (var itemCollider in colliders)
        {
            if (!itemCollider || !itemCollider.enabled || itemCollider.isTrigger) continue;
            if (found) bounds.Encapsulate(itemCollider.bounds);
            else bounds = itemCollider.bounds;
            found = true;
        }
        return found;
    }

    internal static Vector3 GetThrowVelocity(Vector3 forward, float speed) =>
        forward.normalized * speed;

    internal void ThrowServer(PigeonHandGrabber hand, Vector3 aimForward, float force)
    {
        if (!IsServer || !isHeld.Value || (primary != hand && partner != hand)) return;
        Vector3 velocity = primary == hand && (!requiresPartner || partner)
            ? GetThrowVelocity(aimForward, force)
            : Vector3.zero;
        ReleaseServer(velocity);
        thrownUntil = velocity.sqrMagnitude > 0f ? Time.time + 1.25f : 0f;
    }

    internal void DropServer(PigeonHandGrabber hand)
    {
        if (IsServer && isHeld.Value && (primary == hand || partner == hand)) ReleaseServer(Vector3.zero);
    }

    private void ReleaseServer(Vector3 velocity)
    {
        thrownUntil = 0f;
        ClearHandsServer();
        isHeld.Value = false;
        NetworkObject.RemoveOwnership();
        body.isKinematic = false;
        body.linearVelocity = velocity;
    }

    private void ClearHandsServer()
    {
        if (primary) primary.ClearLootServer(this);
        if (partner) partner.ClearLootServer(this);
        primary = null;
        partner = null;
        if (IsSpawned && IsServer)
        {
            primaryCarrier.Value = NoCarrier;
            secondCarrier.Value = NoCarrier;
            RefreshCarrierCollisions();
            carrierCount.Value = 0;
        }
    }

    internal bool TryReserveEatingServer(PigeonHandGrabber hand)
    {
        if (!IsServer || !IsSpawned || !IsFood || isCollected.Value || isHeld.Value || eatingReservation) return false;
        eatingReservation = hand;
        return true;
    }

    internal void ReleaseEatingServer(PigeonHandGrabber hand)
    {
        if (IsServer && eatingReservation == hand) eatingReservation = null;
    }

    internal bool TryEatServer(PigeonPlayerController player)
    {
        if (!IsServer || !IsSpawned || !IsFood || isCollected.Value || isHeld.Value ||
            !player || !player.TryEatServer(foodStaminaBonus)) return false;
        MarkCollectedServer();
        FinishCollectionServer();
        return true;
    }

    internal bool TryCollectServer()
    {
        if (!IsServer || !IsSpawned || IsFood || isCollected.Value) return false;
        MarkCollectedServer();
        return true;
    }

    private void MarkCollectedServer()
    {
        ForceReleaseServer();
        isCollected.Value = true;
    }

    private void ForceReleaseServer()
    {
        ClearHandsServer();
        isHeld.Value = false;
        if (OwnerClientId != Unity.Netcode.NetworkManager.ServerClientId) NetworkObject.RemoveOwnership();
    }

    internal void FinishCollectionServer()
    {
        if (IsServer && IsSpawned && isCollected.Value && NetworkObject.IsSceneObject == false)
            NetworkObject.Despawn(true);
    }

    private void ApplyCollected(bool previous, bool collected)
    {
        for (int i = 0; i < renderers.Length; i++)
            if (renderers[i]) renderers[i].enabled = !collected && rendererDefaults[i];
        for (int i = 0; i < colliders.Length; i++)
            if (colliders[i]) colliders[i].enabled = !collected && colliderDefaults[i];
        if (!collected) return;
        SetIgnoredCarrier(ref ignoredPrimary, null);
        SetIgnoredCarrier(ref ignoredPartner, null);
        if (!body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
        body.isKinematic = true;
    }

    public override void OnNetworkDespawn()
    {
        isCollected.OnValueChanged -= ApplyCollected;
        ApplyCollected(true, false);
        SetIgnoredCarrier(ref ignoredPrimary, null);
        SetIgnoredCarrier(ref ignoredPartner, null);
        if (IsServer) ClearHandsServer();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (TryStunOnHit(other, body.linearVelocity.sqrMagnitude))
            EmitNoiseServer(other.ClosestPoint(body.position), noiseRadius);
    }

    private bool TryStunOnHit(Collider other, float impactSpeedSquared)
    {
        if (!IsSpawned || !IsServer || isCollected.Value || isHeld.Value ||
            thrownUntil <= Time.time || impactSpeedSquared < stunImpactSpeed * stunImpactSpeed) return false;
        var catcher = other.GetComponentInParent<BirdCatcherAI>();
        if (!catcher || !catcher.TryStunServer(1f)) return false;
        thrownUntil = 0f;
        return true;
    }

    private void OnCollisionEnter(Collision collision)
    {
        TryStunOnHit(collision.collider, collision.relativeVelocity.sqrMagnitude);
        if (!IsSpawned || !IsServer || isCollected.Value || isHeld.Value || collision.contactCount == 0 || Time.time < nextNoise ||
            collision.relativeVelocity.sqrMagnitude < noiseSpeed * noiseSpeed) return;
        nextNoise = Time.time + 0.2f;
        EmitNoiseServer(collision.GetContact(0).point, noiseRadius);
    }

    internal static void EmitNoiseServer(Vector3 point, float radius)
    {
        if (radius > 0) OnNoiseEmitted?.Invoke(point, radius);
    }
}
