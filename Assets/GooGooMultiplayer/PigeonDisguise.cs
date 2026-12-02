using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PigeonPlayerController), typeof(CharacterController))]
public sealed class PigeonDisguise : NetworkBehaviour
{
    [SerializeField] private GameObject standingDecoy;
    [SerializeField] private GameObject mobileVisual;
    private PigeonPlayerController player;
    private CharacterController motor;
    private Vector3 disguisePosition;
    private float enteredAt;
    private float nextRequest;
    public readonly NetworkVariable<bool> isDisguised = new();
    internal float EnteredAt => enteredAt;

    private void Awake()
    {
        player = GetComponent<PigeonPlayerController>();
        motor = GetComponent<CharacterController>();
    }

    public override void OnNetworkSpawn()
    {
        isDisguised.OnValueChanged += ApplyPose;
        ApplyPose(false, isDisguised.Value);
    }

    public override void OnNetworkDespawn()
    {
        isDisguised.OnValueChanged -= ApplyPose;
        ApplyPose(true, false);
    }

    private void ApplyPose(bool before, bool disguised)
    {
        if (standingDecoy) standingDecoy.SetActive(disguised);
        if (mobileVisual) mobileVisual.SetActive(!disguised);
    }

    private void Update()
    {
        if (!IsSpawned) return;
        if (IsServer && isDisguised.Value &&
            (player.isCaptured.Value || player.isTrapped.Value ||
             (Time.time - enteredAt > 0.18f && (transform.position - disguisePosition).sqrMagnitude > 0.18f * 0.18f)))
            RevealServer();

        var keyboard = Keyboard.current;
        if (!IsOwner || keyboard == null) return;
        if (keyboard.cKey.wasPressedThisFrame)
        {
            if (isDisguised.Value || motor.isGrounded) SetDisguiseServerRpc(!isDisguised.Value);
        }
        else if (isDisguised.Value && Time.unscaledTime >= nextRequest &&
            (keyboard.wKey.isPressed || keyboard.aKey.isPressed || keyboard.sKey.isPressed ||
             keyboard.dKey.isPressed || keyboard.spaceKey.wasPressedThisFrame))
        {
            nextRequest = Time.unscaledTime + 0.15f;
            SetDisguiseServerRpc(false);
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SetDisguiseServerRpc(bool disguise)
    {
        if (!disguise) { RevealServer(); return; }
        if (isDisguised.Value || player.isCaptured.Value || player.isTrapped.Value ||
            !Physics.Raycast(transform.position + Vector3.up * 0.15f, Vector3.down, 0.5f, ~0,
                QueryTriggerInteraction.Ignore)) return;
        enteredAt = Time.time;
        disguisePosition = transform.position;
        isDisguised.Value = true;
        BirdCatcherAI.ObserveDisguiseServer(player, this);
    }

    internal void RevealServer()
    {
        if (IsServer && isDisguised.Value) isDisguised.Value = false;
    }
}
