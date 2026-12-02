using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController), typeof(ClientNetworkTransform))]
public sealed class PigeonPlayerController : NetworkBehaviour
{
    [Serializable]
    private struct Hat
    {
        public GameObject visual;
        [Min(0.1f)] public float moveMultiplier;
        [Min(0.1f)] public float glideMultiplier;
        [Range(0, 1)] public float noiseMultiplier;
    }

    [SerializeField] private Hat[] hats = Array.Empty<Hat>();
    [SerializeField] private Transform view;
    [SerializeField] private GameObject ownerCamera;
    [SerializeField] private Animator animator;
    [SerializeField] private float moveSpeed = 4f;
    [SerializeField] private float jumpSpeed = 6f;
    [SerializeField] private float dashSpeed = 6.5f;
    [SerializeField] private float glideSpeed = 7f;
    [SerializeField] private float glideDescent = 1.8f;
    [SerializeField] private float soloCarrySpeed = 1.5f;
    [SerializeField] private float teamCarrySpeed = 3.8f;
    [SerializeField] private SlipHazard slipHazardPrefab;
    [SerializeField] private LayerMask hazardGroundMask = 1;
    [SerializeField] private AudioSource cooSource;
    [SerializeField] private AudioClip cooClip;
    [SerializeField] private ParticleSystem cooEffect;

    public readonly NetworkVariable<int> equippedHatId = new(-1);
    public readonly NetworkVariable<bool> isCaptured = new();
    public readonly NetworkVariable<bool> isTrapped = new();
    private readonly NetworkVariable<Vector3> cagePosition = new();
    private CharacterController motor;
    private ClientNetworkTransform networkTransform;
    private GooGooCameraAnchor cameraOrbit;
    private PigeonHandGrabber hands;
    private PigeonDisguise disguise;
    private CatcherTrap trap;
    internal bool IsActionLocked => isCaptured.Value || isTrapped.Value || (disguise && disguise.isDisguised.Value);
    private float verticalSpeed;
    private float nextFootstep;
    private float nextFootstepRequest;
    private float nextCoo;
    private float nextSlip;
    private float nextLocalCoo;
    private float nextLocalSlip;
    private bool localGliding;
    private bool serverGliding;
    private bool jumpHeldPreviously;
    private readonly NetworkVariable<bool> replicatedGlidePose = new();
    internal bool VisualGliding => !IsActionLocked && (IsOwner ? localGliding : replicatedGlidePose.Value);
    private static AudioClip fallbackCooClip;

    public override void OnNetworkSpawn()
    {
        motor = GetComponent<CharacterController>();
        motor.minMoveDistance = 0f;
        networkTransform = GetComponent<ClientNetworkTransform>();
        if (ownerCamera) cameraOrbit = ownerCamera.GetComponent<GooGooCameraAnchor>();
        hands = GetComponent<PigeonHandGrabber>();
        disguise = GetComponent<PigeonDisguise>();
        nextCoo = nextSlip = nextLocalCoo = nextLocalSlip = 0;
        localGliding = serverGliding = false;
        jumpHeldPreviously = false;
        if (ownerCamera) ownerCamera.SetActive(IsOwner);
        equippedHatId.OnValueChanged += ApplyHat;
        isCaptured.OnValueChanged += ApplyCapture;
        ApplyHat(-1, equippedHatId.Value);
        ApplyCapture(false, isCaptured.Value);
        if (IsOwner && isCaptured.Value) TeleportOwner(cagePosition.Value);
    }

    public override void OnNetworkDespawn()
    {
        equippedHatId.OnValueChanged -= ApplyHat;
        isCaptured.OnValueChanged -= ApplyCapture;
        if (ownerCamera) ownerCamera.SetActive(false);
    }

    private void ApplyHat(int previous, int current)
    {
        for (int i = 0; i < hats.Length; i++)
            if (hats[i].visual) hats[i].visual.SetActive(i == current);
    }

    private void ApplyCapture(bool previous, bool captured)
    {
        if (IsServer && captured)
        {
            serverGliding = false;
            replicatedGlidePose.Value = false;
        }
        if (!IsOwner) return;
        if (captured) localGliding = false;
        verticalSpeed = 0;
        if (animator && animator.runtimeAnimatorController)
        {
            animator.SetFloat("MoveSpeed", 0);
            animator.SetBool("Gliding", false);
        }
    }

    private void TeleportOwner(Vector3 position)
    {
        motor.enabled = false;
        networkTransform.Teleport(position, transform.rotation, transform.localScale);
        motor.enabled = true;
    }

    public void EquipHat(int id)
    {
        if (IsSpawned && IsOwner) EquipHatServerRpc(id);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void EquipHatServerRpc(int id)
    {
        if (!isCaptured.Value && id >= -1 && id < hats.Length) equippedHatId.Value = id;
    }

    internal void SetCapturedServer(bool captured, Vector3 position)
    {
        if (!IsServer || !IsSpawned || captured == isCaptured.Value) return;
        if (captured && trap) trap.FreeServer();
        if (captured && disguise) disguise.RevealServer();
        cagePosition.Value = position;
        isCaptured.Value = captured;
        MoveToCapturePointRpc(position);
    }

    internal bool TryTrapServer(CatcherTrap source)
    {
        if (!IsServer || !IsSpawned || isCaptured.Value || isTrapped.Value) return false;
        if (disguise) disguise.RevealServer();
        trap = source;
        isTrapped.Value = true;
        serverGliding = false;
        replicatedGlidePose.Value = false;
        return true;
    }

    internal void ClearTrapServer(CatcherTrap source)
    {
        if (!IsServer || trap != source) return;
        trap = null;
        isTrapped.Value = false;
    }

    [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
    private void MoveToCapturePointRpc(Vector3 position)
    {
        verticalSpeed = 0;
        TeleportOwner(position);
    }

    private bool TryGetHat(out Hat hat)
    {
        int id = equippedHatId.Value;
        hat = id >= 0 && id < hats.Length ? hats[id] : default;
        return id >= 0 && id < hats.Length;
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (!IsSpawned || !IsOwner || keyboard == null) return;
        bool spaceHeld = keyboard.spaceKey.isPressed;
        bool jumpPressed = spaceHeld && !jumpHeldPreviously;
        jumpHeldPreviously = spaceHeld;
        if (IsActionLocked)
        {
            if (localGliding) { localGliding = false; SetGlidingServerRpc(false); }
            if (animator && animator.runtimeAnimatorController)
            {
                animator.SetFloat("MoveSpeed", 0);
                animator.SetBool("Gliding", false);
            }
            return;
        }
        if (keyboard.digit1Key.wasPressedThisFrame) EquipHat(-1);
        if (keyboard.digit2Key.wasPressedThisFrame) EquipHat(0);
        if (keyboard.digit3Key.wasPressedThisFrame) EquipHat(1);

        Vector2 axes = new(
            (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
            (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0));
        Vector3 forward = cameraOrbit ? cameraOrbit.PlanarForward :
            Vector3.ProjectOnPlane(view ? view.forward : Vector3.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        Vector3 direction = (forward * axes.y + Vector3.Cross(Vector3.up, forward) * axes.x).normalized;
        bool sprint = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
        bool grounded = motor.isGrounded;
        if (grounded) verticalSpeed = jumpPressed ? jumpSpeed : -2f;
        else verticalSpeed -= 20f * Time.deltaTime;

        bool gliding = !grounded && verticalSpeed < 0 && spaceHeld;
        bool hasHat = TryGetHat(out var hat);
        float hatSpeed = !hasHat ? 1 : Mathf.Max(0.1f, gliding ? hat.glideMultiplier : hat.moveMultiplier);
        if (gliding) verticalSpeed = -glideDescent;

        if (direction.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(direction), 900 * Time.deltaTime);

        int carriers = hands ? hands.HeavyCarrierCount : 0;
        float speed = carriers > 0 ? (carriers == 1 ? soloCarrySpeed : teamCarrySpeed) :
            (gliding ? glideSpeed : sprint ? dashSpeed : moveSpeed) * hatSpeed;
        motor.Move((direction * speed + Vector3.up * verticalSpeed) * Time.deltaTime);
        gliding &= !motor.isGrounded;
        if (localGliding != gliding)
        {
            localGliding = gliding;
            SetGlidingServerRpc(gliding);
        }
        if (keyboard.qKey.wasPressedThisFrame && Time.time >= nextLocalCoo)
        {
            nextLocalCoo = Time.time + 5f;
            CooAggroServerRpc();
        }
        if (gliding && keyboard.rKey.wasPressedThisFrame && Time.time >= nextLocalSlip)
        {
            nextLocalSlip = Time.time + 8f;
            DropSlipHazardServerRpc(transform.position);
        }

        if (animator && animator.runtimeAnimatorController)
        {
            animator.SetFloat("MoveSpeed", direction.sqrMagnitude > 0 ? speed : 0);
            animator.SetBool("Gliding", gliding);
        }
        if (sprint && grounded && direction.sqrMagnitude > 0.01f && Time.time >= nextFootstepRequest)
        {
            nextFootstepRequest = Time.time + 0.35f;
            FootstepServerRpc();
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner, Delivery = RpcDelivery.Unreliable)]
    private void FootstepServerRpc()
    {
        if (IsActionLocked || Time.time < nextFootstep) return;
        nextFootstep = Time.time + 0.35f;
        float multiplier = TryGetHat(out var hat) ? Mathf.Clamp01(hat.noiseMultiplier) : 1;
        NetworkLootItem.EmitNoiseServer(transform.position, 6f * multiplier);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void CooAggroServerRpc()
    {
        if (IsActionLocked || Time.time < nextCoo) return;
        nextCoo = Time.time + 5f;
        BirdCatcherAI.RedirectNearbyServer(this, 15f);
        PlayCooClientRpc();
    }

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    private void PlayCooClientRpc()
    {
        if (!cooSource)
        {
            cooSource = gameObject.AddComponent<AudioSource>();
            cooSource.playOnAwake = false;
            cooSource.spatialBlend = 0.75f;
            cooSource.minDistance = 6f;
            cooSource.maxDistance = 24f;
        }
        cooSource.PlayOneShot(cooClip ? cooClip : GetFallbackCoo());
        if (cooEffect) cooEffect.Play(true);
    }

    private static AudioClip GetFallbackCoo()
    {
        if (fallbackCooClip) return fallbackCooClip;
        const int sampleRate = 24000;
        var samples = new float[(int)(sampleRate * 0.54f)];
        float phase = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float time = (float)i / sampleRate;
            bool secondNote = time >= 0.26f;
            float noteTime = secondNote ? time - 0.26f : time;
            float duration = secondNote ? 0.27f : 0.22f;
            float progress = Mathf.Clamp01(noteTime / duration);
            phase += 2f * Mathf.PI * Mathf.Lerp(secondNote ? 215f : 260f, 150f, progress) / sampleRate;
            float envelope = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(progress * Mathf.PI)), 1.6f);
            samples[i] = 0.38f * envelope * (Mathf.Sin(phase) + 0.32f * Mathf.Sin(phase * 2f));
        }
        fallbackCooClip = AudioClip.Create("GooGoo coo", samples.Length, 1, sampleRate, false);
        fallbackCooClip.SetData(samples, 0);
        return fallbackCooClip;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SetGlidingServerRpc(bool gliding)
    {
        serverGliding = gliding && !IsActionLocked;
        replicatedGlidePose.Value = serverGliding;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void DropSlipHazardServerRpc(Vector3 dropPos)
    {
        if (IsActionLocked || !serverGliding || Time.time < nextSlip || !slipHazardPrefab ||
            !NetworkManager.NetworkConfig.Prefabs.Contains(slipHazardPrefab.gameObject)) return;
        float offset = (dropPos - transform.position).sqrMagnitude;
        if (!float.IsFinite(offset) || offset > 1.5f * 1.5f) return;

        // Position comes from the owner-authoritative player replica on the server.
        Vector3 origin = transform.position + Vector3.up * 0.15f;
        if (!Physics.Raycast(origin, Vector3.down, out var hit, 12f, hazardGroundMask, QueryTriggerInteraction.Ignore) ||
            hit.distance < 0.28f || hit.normal.y < 0.7f) return;
        nextSlip = Time.time + 8f;
        var hazard = Instantiate(slipHazardPrefab, hit.point + hit.normal * 0.025f,
            Quaternion.FromToRotation(Vector3.up, hit.normal));
        hazard.NetworkObject.Spawn();
    }
}
