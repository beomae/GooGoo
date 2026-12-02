using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(180)]
public sealed class GooGooCameraAnchor : MonoBehaviour
{
    [SerializeField, Min(0.5f)] private float distance = 3.45f;
    [SerializeField, Min(0.1f)] private float focusHeight = 0.82f;
    [SerializeField, Range(-15f, 55f)] private float startingPitch = 13f;
    [SerializeField, Min(.01f)] private float orbitSensitivity = 0.16f;
    [SerializeField] private LayerMask obstacleMask = (1 << 0) | (1 << 1) | (1 << 9);
    [SerializeField, Min(.03f)] private float collisionRadius = .16f;

    private Camera ownerCamera;
    private float yaw;
    private float pitch;
    private float currentDistance;

    public Vector3 PlanarForward => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

    private void Awake() => ownerCamera = GetComponentInChildren<Camera>(true);

    private void OnEnable()
    {
        yaw = transform.parent.eulerAngles.y;
        pitch = startingPitch;
        currentDistance = distance;
        PlaceCamera(0);
    }

    private void Update()
    {
        var mouse = Mouse.current;
        if (!Application.isFocused || mouse == null || !mouse.rightButton.isPressed) return;
        Vector2 delta = mouse.delta.ReadValue();
        yaw = Mathf.Repeat(yaw + delta.x * orbitSensitivity, 360f);
        pitch = Mathf.Clamp(pitch - delta.y * orbitSensitivity, -10f, 55f);
    }

    private void LateUpdate() => PlaceCamera(Time.unscaledDeltaTime);

    private void PlaceCamera(float deltaTime)
    {
        if (!ownerCamera) return;
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 focus = transform.position + Vector3.up * focusHeight;
        Vector3 backward = rotation * Vector3.back;
        float available = distance;
        if (Physics.SphereCast(focus, collisionRadius, backward, out var hit, distance,
                obstacleMask, QueryTriggerInteraction.Ignore))
            available = Mathf.Max(.08f, hit.distance - .07f);

        if (available < currentDistance) currentDistance = available;
        else currentDistance = Mathf.Lerp(currentDistance, available, 1f - Mathf.Exp(-9f * deltaTime));

        ownerCamera.transform.SetPositionAndRotation(focus + backward * currentDistance, rotation);
    }
}
