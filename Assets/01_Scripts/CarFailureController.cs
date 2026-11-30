
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class CarFailureController : MonoBehaviour
{
    [Header("Referensi")]
    [SerializeField] private RadiatorTemperatureNeedle radiatorTemperature;
    public CarMovementController movementController;
    public SteeringWheelAnimator steeringController;
    public Transform steeringWheelPivot;

    [Header("Pemicu Kerusakan")]
    [SerializeField, Range(1, 5)] private int triggerGear = 5;
    [SerializeField, Min(1f)] private float minimumTriggerSpeedKmh = 50f;
    public float lossOfControlDuration = 5f;

    [Header("Efek Mobil Oleng")]
    [Range(0f, 1f)]
    public float steeringStrength = 1f;

    public float steeringFrequency = 0.8f;

    [Range(-1f, 1f)]
    public float steeringBias = 0.25f;

    [Header("Animasi Setir")]
    public float steeringWheelRatio = 14f;
    public bool invertVisualSteering = false;

    [Header("Efek Tabrakan")]
    public AudioSource crashAudio;
    public float minimumImpactSpeed = 2f;

    [Header("Status Kerusakan")]
    [SerializeField] private bool controlLocked;
    [SerializeField] private bool isStopping;
    [SerializeField] private bool hasCrashed;

    [SerializeField] private float triggerSpeedKmh;
    [SerializeField] private float failureTimer;
    [SerializeField] private float automaticSteering;

    private Quaternion initialSteeringRotation;

    public int TriggerGear => triggerGear;

    public bool ControlLocked =>
        controlLocked && isActiveAndEnabled;

    public bool ShouldBrake =>
        isStopping;

    public bool HasCrashed =>
        hasCrashed;

    public float SteeringInput =>
        isStopping ? 0f : automaticSteering;

    void Awake()
    {
        if (movementController == null)
        {
            movementController =
                GetComponent<CarMovementController>();
        }

        if (steeringController == null &&
            movementController != null)
        {
            steeringController =
                movementController.steeringController;
        }

        if (steeringWheelPivot != null)
        {
            initialSteeringRotation =
                steeringWheelPivot.localRotation;
        }

        controlLocked = false;
        isStopping = false;
        hasCrashed = false;

        triggerSpeedKmh = 0f;
        failureTimer = 0f;
        automaticSteering = 0f;

        if (crashAudio != null)
        {
            crashAudio.playOnAwake = false;
            crashAudio.loop = false;
            crashAudio.Stop();
        }
    }

    void Update()
    {
        if (!controlLocked &&
            movementController != null &&
            movementController.transmission != null &&
            movementController.transmission.CurrentGear == triggerGear &&
            movementController.CurrentSpeedKmh >= minimumTriggerSpeedKmh)
        {
            ActivateVehicleFailure();
        }

        if (controlLocked && !isStopping)
        {
            UpdateLossOfControl();
        }
    }

    private void ActivateVehicleFailure()
    {
        triggerSpeedKmh = movementController.CurrentSpeedKmh;
        controlLocked = true;
        failureTimer = 0f;
        if (radiatorTemperature != null)
            radiatorTemperature.TriggerOverheat();

        if (steeringController != null)
        {
            steeringController.enabled = false;
        }
    }

    private void UpdateLossOfControl()
    {
        failureTimer += Time.deltaTime;

        float oscillation = Mathf.Sin(
            failureTimer *
            steeringFrequency *
            Mathf.PI * 2f
        );

        automaticSteering = Mathf.Clamp(
            oscillation * steeringStrength +
            steeringBias,
            -1f,
            1f
        );

        if (failureTimer >= lossOfControlDuration)
        {
            StopVehicle();
        }
    }

    private void StopVehicle()
    {
        isStopping = true;
        automaticSteering = 0f;
    }

    void LateUpdate()
    {
        if (!controlLocked ||
            steeringWheelPivot == null ||
            movementController == null ||
            movementController.frontLeft == null)
            return;

        float wheelAngle =
            movementController.frontLeft.steerAngle;

        float visualAngle =
            wheelAngle *
            steeringWheelRatio;

        if (invertVisualSteering)
        {
            visualAngle *= -1f;
        }

        steeringWheelPivot.localRotation =
            initialSteeringRotation *
            Quaternion.Euler(
                0f,
                0f,
                visualAngle
            );
    }

    void OnCollisionEnter(Collision collision)
    {
        if (!isActiveAndEnabled ||
            !controlLocked ||
            hasCrashed)
            return;

        if (collision.relativeVelocity.magnitude <
            minimumImpactSpeed)
            return;

        bool validImpact = false;

        for (int i = 0;
             i < collision.contactCount;
             i++)
        {
            ContactPoint contact =
                collision.GetContact(i);

            float verticalNormal = Mathf.Abs(
                Vector3.Dot(
                    contact.normal,
                    Vector3.up
                )
            );

            float impactSpeed = Mathf.Abs(
                Vector3.Dot(
                    collision.relativeVelocity,
                    contact.normal
                )
            );

            if (verticalNormal < 0.55f &&
                impactSpeed >= minimumImpactSpeed)
            {
                validImpact = true;
                break;
            }
        }

        if (!validImpact)
            return;

        hasCrashed = true;

        StopVehicle();

        // The failure controller has already confirmed a lateral impact.
        GetComponent<CarExplosionController>()?.EvaluateImpact(collision);

        if (crashAudio != null &&
            crashAudio.clip != null)
        {
            crashAudio.PlayOneShot(
                crashAudio.clip
            );
        }
    }
}
