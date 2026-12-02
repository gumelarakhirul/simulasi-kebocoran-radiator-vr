using UnityEngine;
using UnityEngine.InputSystem;

public class DriverCameraLook : MonoBehaviour
{
    [SerializeField, Min(0f)] private float degreesPerPixel = 0.18f;
    [SerializeField, Min(0f)] private float returnSpeed = 160f;

    private Quaternion seatedRotation;
    private float yaw;
    private float pitch;

    private void Awake()
    {
        seatedRotation = transform.localRotation;
    }

    private void LateUpdate()
    {
        Mouse mouse = Mouse.current;
        bool looking = mouse != null && mouse.rightButton.isPressed;
        UpdateLook(looking ? mouse.delta.ReadValue() : Vector2.zero, looking, Time.unscaledDeltaTime);
    }

    private void UpdateLook(Vector2 mouseDelta, bool looking, float deltaTime)
    {
        if (looking)
        {
            Vector2 delta = mouseDelta * degreesPerPixel;
            yaw = Mathf.Clamp(yaw + delta.x, -65f, 65f);
            pitch = Mathf.Clamp(pitch - delta.y, -20f, 25f);
        }
        else
        {
            float step = returnSpeed * deltaTime;
            yaw = Mathf.MoveTowards(yaw, 0f, step);
            pitch = Mathf.MoveTowards(pitch, 0f, step);
        }

        transform.localRotation = seatedRotation * Quaternion.Euler(pitch, yaw, 0f);
    }
}
