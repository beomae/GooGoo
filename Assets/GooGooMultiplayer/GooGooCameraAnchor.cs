using UnityEngine;

[DefaultExecutionOrder(-100)]
public sealed class GooGooCameraAnchor : MonoBehaviour
{
    [SerializeField, Min(0.5f)] private float distance = 3.45f;
    [SerializeField, Min(0.1f)] private float focusHeight = 0.82f;
    [SerializeField, Range(-30f, 65f)] private float startingPitch = 13f;
    [SerializeField, Min(.01f)] private float mouseSensitivity = 1.6f;
    [SerializeField] private LayerMask obstacleMask = (1 << 0) | (1 << 1) | (1 << 9);
    [SerializeField, Min(.03f)] private float collisionRadius = .16f;

    private Camera ownerCamera;
    private float yaw;
    private float pitch;
    private float currentDistance;
    private bool gameplayCursor;
    private bool pendingCapture;

    public Quaternion YawRotation => Quaternion.Euler(0f, yaw, 0f);
    public float Pitch => pitch;
    public Vector3 PlanarForward => YawRotation * Vector3.forward;

    private void Awake() => ownerCamera = GetComponentInChildren<Camera>(true);

    private void OnEnable()
    {
        yaw = transform.parent.eulerAngles.y;
        pitch = Mathf.Clamp(startingPitch, -30f, 65f);
        currentDistance = distance;
        PlaceCamera(0);
        gameplayCursor = true;
        pendingCapture = true;
    }

    private void Update()
    {
        if (!Application.isFocused) return;
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            gameplayCursor = false;
            pendingCapture = false;
            SetCursorLocked(false);
            return;
        }
        if (pendingCapture || (Cursor.lockState != CursorLockMode.Locked && Input.GetMouseButtonDown(1)))
        {
            gameplayCursor = true;
            pendingCapture = false;
            SetCursorLocked(true);
            return;
        }
        if (Cursor.lockState != CursorLockMode.Locked) return;

        ApplyLook(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y"));
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused && isActiveAndEnabled && gameplayCursor) pendingCapture = true;
    }

    private void OnDisable()
    {
        gameplayCursor = false;
        pendingCapture = false;
        SetCursorLocked(false);
    }

    private static void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private void ApplyLook(float horizontal, float vertical)
    {
        yaw = Mathf.Repeat(yaw + horizontal * mouseSensitivity, 360f);
        pitch = Mathf.Clamp(pitch - vertical * mouseSensitivity, -30f, 65f);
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
