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
    [SerializeField, Min(0f)] private float moveSpeed = 4f;
    [SerializeField, Min(0f)] private float modelRotationSpeed = 12f;
    [SerializeField, Min(0f)] private float gravity = 20f;
    [SerializeField] private Transform characterModel;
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

    [SerializeField, Min(1)] private float startingStamina = 100f;
    [SerializeField, Min(1)] private float staminaLimit = 200f;
    [SerializeField, Min(1)] private float sprintCost = 25f;
    [SerializeField, Min(1)] private float staminaRecovery = 30f;
    private readonly NetworkVariable<float> stamina = new();
    private readonly NetworkVariable<float> maxStamina = new();
    private readonly NetworkVariable<bool> sprintExhausted = new();
    private float lastSprintIntent;
    private float resumeRecoveryAt;
    private float nextSprintReport;
    private bool sprintRequested;
    private bool sentSprintIntent;
    internal float Stamina => stamina.Value;
    internal float MaxStamina => maxStamina.Value;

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
    private readonly NetworkVariable<short> modelFacing = new(0,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private Quaternion modelRestRotation;
    internal Vector3 ModelForward => characterModel ? characterModel.forward : transform.forward;
    internal const float MinThrowElevation = -35f;
    internal const float MaxThrowElevation = 55f;
    internal Vector3 ThrowAim
    {
        get
        {
            Vector3 forward = cameraOrbit ? cameraOrbit.PlanarForward : transform.forward;
            float elevation = Mathf.Clamp(25f - (cameraOrbit ? cameraOrbit.Pitch : 13f),
                MinThrowElevation, MaxThrowElevation) * Mathf.Deg2Rad;
            return forward * Mathf.Cos(elevation) + Vector3.up * Mathf.Sin(elevation);
        }
    }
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
    private bool CanGlide => !IsActionLocked && (!hands || (!hands.IsCarrying && !hands.IsEating));
    internal bool VisualGliding => CanGlide && (IsOwner ? localGliding : replicatedGlidePose.Value);
    private static AudioClip fallbackCooClip;

    public override void OnNetworkSpawn()
    {
        if (IsServer)
        {
            maxStamina.Value = startingStamina;
            stamina.Value = startingStamina;
            sprintExhausted.Value = false;
            sprintRequested = false;
            resumeRecoveryAt = 0f;
        }
        nextSprintReport = 0f;
        sentSprintIntent = false;
        motor = GetComponent<CharacterController>();
        motor.minMoveDistance = 0f;
        networkTransform = GetComponent<ClientNetworkTransform>();
        if (ownerCamera) cameraOrbit = ownerCamera.GetComponent<GooGooCameraAnchor>();
        if (!characterModel) characterModel = transform.Find("Mobile visual");
        if (characterModel) modelRestRotation = characterModel.localRotation;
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
        if (characterModel) characterModel.localRotation = modelRestRotation;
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

    internal bool TryEatServer(float bonus)
    {
        if (!IsServer || !IsSpawned || IsActionLocked || bonus <= 0f) return false;
        float upgraded = Mathf.Min(Mathf.Max(staminaLimit, startingStamina), maxStamina.Value + bonus);
        if (upgraded <= maxStamina.Value && stamina.Value >= maxStamina.Value) return false;
        maxStamina.Value = upgraded;
        stamina.Value = upgraded;
        sprintExhausted.Value = false;
        return true;
    }

    private void ReportSprint(bool requested)
    {
        if (requested == sentSprintIntent && (!requested || Time.unscaledTime < nextSprintReport)) return;
        sentSprintIntent = requested;
        nextSprintReport = Time.unscaledTime + .15f;
        SprintIntentServerRpc(requested);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SprintIntentServerRpc(bool requested)
    {
        sprintRequested = requested && !IsActionLocked;
        lastSprintIntent = Time.unscaledTime;
    }

    private void FixedUpdate()
    {
        if (!IsServer || !IsSpawned) return;
        bool requested = sprintRequested && Time.unscaledTime - lastSprintIntent < .45f &&
            !IsActionLocked && (!hands || (!hands.IsEating && hands.HeavyCarrierCount == 0));
        if (requested && !sprintExhausted.Value)
        {
            stamina.Value = Mathf.MoveTowards(stamina.Value, 0f, sprintCost * Time.fixedDeltaTime);
            resumeRecoveryAt = Time.time + .7f;
            if (stamina.Value <= 0f) sprintExhausted.Value = true;
        }
        else if (Time.time >= resumeRecoveryAt)
        {
            stamina.Value = Mathf.MoveTowards(stamina.Value, maxStamina.Value, staminaRecovery * Time.fixedDeltaTime);
            if (!requested && stamina.Value >= maxStamina.Value * .2f) sprintExhausted.Value = false;
        }
    }

    private bool ShouldGlide(bool grounded, bool spaceHeld) =>
        CanGlide && !grounded && verticalSpeed < 0f && spaceHeld;

    private void ApplyOwnerFacing(Vector2 axes, bool rotateRoot)
    {
        if (rotateRoot && cameraOrbit) transform.rotation = cameraOrbit.YawRotation;
        bool carrying = hands && hands.TryGetHeldLoot(out _);
        float movementYaw = !carrying && axes.sqrMagnitude > .001f ? Mathf.Atan2(axes.x, axes.y) * Mathf.Rad2Deg : 0f;
        short facing = (short)Mathf.RoundToInt(movementYaw);
        if (modelFacing.Value != facing) modelFacing.Value = facing;
        TurnModel(movementYaw, Time.deltaTime);
    }

    private void TurnModel(float offset, float deltaTime)
    {
        if (!characterModel) return;
        bool carrying = hands && hands.TryGetHeldLoot(out _);
        if (carrying) offset = 0f;
        Quaternion target = Quaternion.Euler(0f, offset, 0f) * modelRestRotation;
        float rotationSpeed = modelRotationSpeed;
        if (hands && hands.TryGetPeckPose(out var food, out _))
        {
            var towardFood = Vector3.ProjectOnPlane(food - characterModel.position, Vector3.up);
            if (towardFood.sqrMagnitude > .0025f)
            {
                var parentRotation = characterModel.parent ? characterModel.parent.rotation : Quaternion.identity;
                target = Quaternion.Inverse(parentRotation) * Quaternion.LookRotation(towardFood, Vector3.up);
                rotationSpeed = Mathf.Max(rotationSpeed, 22f);
            }
        }
        float blend = 1f - Mathf.Exp(-rotationSpeed * deltaTime);
        characterModel.localRotation = Quaternion.Slerp(characterModel.localRotation, target, blend);
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (!IsSpawned) return;
        if (!IsOwner)
        {
            TurnModel(modelFacing.Value, Time.deltaTime);
            return;
        }
        bool spaceHeld = keyboard?.spaceKey.isPressed == true;
        bool jumpPressed = spaceHeld && !jumpHeldPreviously;
        jumpHeldPreviously = spaceHeld;
        if (IsActionLocked || (hands && hands.IsEating))
        {
            if (!IsActionLocked)
            {
                verticalSpeed = motor.isGrounded ? -2f : verticalSpeed - gravity * Time.deltaTime;
                motor.Move(Vector3.up * (verticalSpeed * Time.deltaTime));
            }
            ReportSprint(false);
            ApplyOwnerFacing(Vector2.zero, false);
            if (localGliding) { localGliding = false; SetGlidingServerRpc(false); }
            if (animator && animator.runtimeAnimatorController)
            {
                animator.SetFloat("MoveSpeed", 0);
                animator.SetBool("Gliding", false);
            }
            return;
        }
        if (keyboard?.digit1Key.wasPressedThisFrame == true) EquipHat(-1);
        if (keyboard?.digit2Key.wasPressedThisFrame == true) EquipHat(0);
        if (keyboard?.digit3Key.wasPressedThisFrame == true) EquipHat(1);

        bool cursorLocked = Cursor.lockState == CursorLockMode.Locked;
        Vector2 axes = cursorLocked
            ? Vector2.ClampMagnitude(new Vector2(Input.GetAxis("Horizontal"), Input.GetAxis("Vertical")), 1f)
            : Vector2.zero;
        ApplyOwnerFacing(axes, cursorLocked);
        Vector3 forward = cameraOrbit ? cameraOrbit.PlanarForward :
            Vector3.ProjectOnPlane(view ? view.forward : Vector3.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        Vector3 direction = forward * axes.y + Vector3.Cross(Vector3.up, forward) * axes.x;
        bool grounded = motor.isGrounded;
        if (grounded) verticalSpeed = jumpPressed ? jumpSpeed : -2f;
        else verticalSpeed -= gravity * Time.deltaTime;

        bool gliding = ShouldGlide(grounded, spaceHeld);
        bool hasHat = TryGetHat(out var hat);
        float hatSpeed = !hasHat ? 1 : Mathf.Max(0.1f, gliding ? hat.glideMultiplier : hat.moveMultiplier);
        if (gliding) verticalSpeed = -glideDescent;

        int carriers = hands ? hands.HeavyCarrierCount : 0;
        bool wantsSprint = grounded && !jumpPressed && carriers == 0 && direction.sqrMagnitude > .01f &&
            (keyboard?.leftShiftKey.isPressed == true || keyboard?.rightShiftKey.isPressed == true);
        ReportSprint(wantsSprint);
        bool sprint = wantsSprint && !sprintExhausted.Value && stamina.Value > 0f;
        float speed = carriers > 0 ? (carriers == 1 ? soloCarrySpeed : teamCarrySpeed) :
            (gliding ? glideSpeed : sprint ? dashSpeed : moveSpeed) * hatSpeed;
        motor.Move((direction * speed + Vector3.up * verticalSpeed) * Time.deltaTime);
        gliding &= !motor.isGrounded;
        if (localGliding != gliding)
        {
            localGliding = gliding;
            SetGlidingServerRpc(gliding);
        }
        if (keyboard?.qKey.wasPressedThisFrame == true && Time.time >= nextLocalCoo)
        {
            nextLocalCoo = Time.time + 5f;
            CooAggroServerRpc();
        }
        if (gliding && keyboard?.rKey.wasPressedThisFrame == true && Time.time >= nextLocalSlip)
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
    private void SetGlidingServerRpc(bool gliding) => SetGlidingServer(gliding);

    internal void StopGlidingServer()
    {
        if (IsServer) SetGlidingServer(false);
    }

    private void SetGlidingServer(bool gliding)
    {
        serverGliding = gliding && CanGlide;
        replicatedGlidePose.Value = serverGliding;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void DropSlipHazardServerRpc(Vector3 dropPos)
    {
        if (!CanGlide || !serverGliding || Time.time < nextSlip || !slipHazardPrefab ||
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
