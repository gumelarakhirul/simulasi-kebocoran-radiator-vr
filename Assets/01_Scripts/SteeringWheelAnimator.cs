
using UnityEngine;
using UnityEngine.InputSystem;

public class SteeringWheelAnimator : MonoBehaviour
{
    [Header("Referensi Setir")]
    public Transform steeringWheel;

    [Header("Pengaturan Setir")]
    public float maxSteeringAngle = 720f;
    public float steeringSpeed = 360f;
    public float returnSpeed = 240f;

    public bool invertSteering = false;
    public bool autoReturn = true;

    [Header("Status Setir")]
    [SerializeField]
    private float currentAngle = 0f;

    private Quaternion initialRotation;

    // Nilai -1 sampai 1 untuk CarWheelAnimator
    public float SteeringNormalized
    {
        get
        {
            return Mathf.Clamp(
                currentAngle /
                Mathf.Max(1f, maxSteeringAngle),
                -1f,
                1f
            );
        }
    }

    void Awake()
    {
        if (steeringWheel != null)
        {
            initialRotation = steeringWheel.localRotation;
        }
    }

    void Update()
    {
        if (steeringWheel == null)
            return;

        float input = 0f;

        if (Keyboard.current != null)
        {
            // A = kiri
            if (Keyboard.current.aKey.isPressed)
                input -= 1f;

            // D = kanan
            if (Keyboard.current.dKey.isPressed)
                input += 1f;
        }

        if (invertSteering)
            input *= -1f;

        if (input != 0f)
        {
            // Putar setir secara bertahap
            float targetAngle =
                input * maxSteeringAngle;

            currentAngle = Mathf.MoveTowards(
                currentAngle,
                targetAngle,
                steeringSpeed * Time.deltaTime
            );
        }
        else if (autoReturn)
        {
            // Kembali ke posisi lurus
            currentAngle = Mathf.MoveTowards(
                currentAngle,
                0f,
                returnSpeed * Time.deltaTime
            );
        }

        // Putar pada sumbu Z lokal
        steeringWheel.localRotation =
            initialRotation *
            Quaternion.Euler(
                0f,
                0f,
                currentAngle
            );
    }
}
