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
    [SerializeField, Min(1f)] private float minimumTriggerSpeedKmh = 50f;
    [Min(0.1f)] public float slowdownDuration = 10f;
    [SerializeField, Min(1f)] private float minimumTestSpeedKmh = 5f;

    [Header("Status Kerusakan")]
    [SerializeField] private bool overheatRequested;
    [SerializeField] private bool controlLocked;
    [SerializeField] private bool isStopping;
    [SerializeField] private float triggerSpeedKmh;
    [SerializeField] private float failureTimer;
    [SerializeField] private float powerLossProgress;
    [SerializeField] private float targetSpeedKmh;

    private Rigidbody rb;

    public bool ControlLocked => controlLocked && isActiveAndEnabled;
    public bool ShouldBrake => ControlLocked && isStopping;
    public bool HasCrashed => false;
    public float SteeringInput => 0f;
    public float PowerLossProgress => powerLossProgress;
    public float TargetSpeedKmh => targetSpeedKmh;
    public bool VehicleGrounded => movementController != null && movementController.IsGrounded;
    public float RequestedDeceleration =>
        triggerSpeedKmh / 3.6f / Mathf.Max(0.1f, slowdownDuration);

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        if (movementController == null)
            movementController = GetComponent<CarMovementController>();
        if (steeringController == null && movementController != null)
            steeringController = movementController.steeringController;

        overheatRequested = false;
        controlLocked = false;
        isStopping = false;
        triggerSpeedKmh = 0f;
        failureTimer = 0f;
        powerLossProgress = 0f;
        targetSpeedKmh = 0f;

        if (radiatorTemperature == null)
            Debug.LogWarning("CarFailureController: Radiator Temperature belum diisi.", this);
    }

    void Update()
    {
        if (controlLocked || movementController == null || radiatorTemperature == null)
            return;

        if (!overheatRequested && radiatorTemperature.IsEngineRunning &&
            movementController.CurrentSpeedKmh >= Mathf.Max(1f, minimumTriggerSpeedKmh))
        {
            overheatRequested = true;
            if (!radiatorTemperature.IsOverheat)
                radiatorTemperature.TriggerOverheat();
        }

        if (overheatRequested && radiatorTemperature.IsOverheat &&
            radiatorTemperature.IsEngineRunning)
            BeginPowerLoss();
    }

    void FixedUpdate()
    {
        if (!ControlLocked)
            return;

        failureTimer += Time.fixedDeltaTime;
        powerLossProgress = Mathf.Clamp01(failureTimer / Mathf.Max(0.1f, slowdownDuration));
        targetSpeedKmh = Mathf.Lerp(triggerSpeedKmh, 0f, powerLossProgress);
        if (powerLossProgress >= 1f ||
            (VehicleGrounded && rb.linearVelocity.magnitude <= 0.2f))
        {
            isStopping = true;
        }

        if (isStopping)
            targetSpeedKmh = 0f;
    }

    private void BeginPowerLoss()
    {
        if (controlLocked)
            return;

        Vector3 velocity = rb.linearVelocity;
        velocity.y = 0f;
        triggerSpeedKmh = velocity.magnitude * 3.6f;
        controlLocked = true;
        isStopping = false;
        failureTimer = 0f;
        powerLossProgress = 0f;
        targetSpeedKmh = triggerSpeedKmh;
        Debug.Log($"[CarFailure] Power loss dimulai pada {triggerSpeedKmh:F1} km/jam.", this);
    }

    public void ForceFailureForTest()
    {
        if (!isActiveAndEnabled || controlLocked)
            return;
        if (movementController == null || radiatorTemperature == null ||
            !radiatorTemperature.IsEngineRunning || !VehicleGrounded ||
            Mathf.Abs(movementController.CurrentSpeedKmh) < Mathf.Max(1f, minimumTestSpeedKmh))
        {
            Debug.Log("[CarFailure] Tes diabaikan: nyalakan mesin dan jalankan mobil terlebih dahulu.", this);
            return;
        }

        overheatRequested = true;
        if (radiatorTemperature != null && !radiatorTemperature.IsOverheat)
            radiatorTemperature.TriggerOverheat();
        BeginPowerLoss();
    }
}
