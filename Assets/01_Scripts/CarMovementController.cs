using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class CarMovementController : MonoBehaviour
{
    [Header("Referensi")]
    public CarIgnitionController carEngine;
    public SteeringWheelAnimator steeringController;
    public CarTransmissionController transmission;
    public CarFailureController failureController;

    [Header("Wheel Collider")]
    public WheelCollider frontLeft;
    public WheelCollider frontRight;
    public WheelCollider rearLeft;
    public WheelCollider rearRight;

    [Header("Model Roda")]
    public Transform visualFrontLeft;
    public Transform visualFrontRight;
    public Transform visualRearLeft;
    public Transform visualRearRight;

    [Header("Torsi per Roda (Nm)")]
    public float initialMotorTorque = 1000f;
    public float maxMotorTorque = 2500f;
    public float reverseMotorTorque = 1000f;
    public float accelerationBuildUpTime = 3f;
    public float serviceBrakeTorque = 2500f;
    public float coastBrakeTorque = 30f;
    public float parkingBrakeTorque = 2500f;

    public bool allWheelDrive = false;
    public bool invertMotorDirection = true;

    [Header("Kemudi")]
    public float maxSteerAngle = 25f;
    public float highSpeedSteerAngle = 4f;
    public float steeringReductionSpeed = 65f;
    public float steeringResponse = 4f;
    public float steeringReturnResponse = 8f;

    public bool invertWheelSteering = false;

    [Header("Stabilitas")]
    public Vector3 localForwardAxis = Vector3.back;
    public float centerOfMassDrop = 0.5f;

    [Header("Pengaturan Kerusakan")]
    public float failureBrakeTorque = 3000f;
    public float failureCoastBrakeTorque = 0f;
    public float failureSteeringResponse = 5f;
    [Min(0f)] public float failureBrakeGain = 0.8f;
    [Min(1f)] public float failureBrakeRampRate = 1200f;

    [Header("Status Mobil")]
    [SerializeField] private float currentSpeedKmh;
    [SerializeField] private bool isGrounded;
    [SerializeField] private int groundedWheels;
    [SerializeField] private float driveInput;
    [SerializeField] private float steeringInput;
    [SerializeField] private float currentSteerAngle;
    [SerializeField] private bool engineRunning;
    [SerializeField] private bool wheelsConfigured;
    [SerializeField] private float currentMotorTorque;
    [SerializeField] private float currentBrakeTorque;

    [Header("Status Transmisi")]
    [SerializeField] private string currentGear = "N";
    [SerializeField] private float engineRev;
    [SerializeField] private float transmissionTorque = 1f;
    [SerializeField] private bool isShifting;

    [Header("Status Kerusakan")]
    [SerializeField] private bool controlLocked;
    [SerializeField] private bool vehicleFailure;
    [SerializeField] private bool emergencyBraking;
    [SerializeField] private bool hasCrashed;

    private Rigidbody rb;
    private WheelCollider[] wheels;
    private Transform[] visuals;

    private readonly Quaternion[] visualOffsets =
        new Quaternion[4];
    private readonly Vector3[] visualPositionOffsets =
        new Vector3[4];

    private float currentSpeed;
    private float accelerationTimer;
    private bool brakeRequested;
    private Key lastGearKey;

    public float CurrentSpeedMetersPerSecond =>
        currentSpeed;

    public float CurrentSpeedKmh =>
        currentSpeedKmh;

    public bool IsGrounded =>
        isGrounded;

    public bool ControlLocked =>
        controlLocked;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();

        if (transmission == null)
        {
            transmission =
                GetComponent<CarTransmissionController>();
        }

        if (failureController == null)
        {
            failureController =
                GetComponent<CarFailureController>();
        }

        wheels = new[]
        {
            frontLeft,
            frontRight,
            rearLeft,
            rearRight
        };

        visuals = new[]
        {
            visualFrontLeft,
            visualFrontRight,
            visualRearLeft,
            visualRearRight
        };

        wheelsConfigured = true;

        for (int i = 0; i < wheels.Length; i++)
        {
            if (wheels[i] == null ||
                wheels[i].attachedRigidbody != rb)
            {
                wheelsConfigured = false;
                break;
            }
        }

        if (!wheelsConfigured)
            return;

        rb.isKinematic = false;
        rb.useGravity = true;

        rb.constraints =
            RigidbodyConstraints.None;

        rb.linearDamping = 0f;
        rb.angularDamping = 0.15f;

        rb.interpolation =
            RigidbodyInterpolation.Interpolate;

        rb.collisionDetectionMode =
            CollisionDetectionMode.ContinuousDynamic;

        rb.ResetCenterOfMass();

        rb.centerOfMass +=
            Vector3.down *
            Mathf.Max(0f, centerOfMassDrop);

        rb.solverIterations =
            Mathf.Max(rb.solverIterations, 12);

        rb.solverVelocityIterations =
            Mathf.Max(rb.solverVelocityIterations, 4);

        frontLeft.ConfigureVehicleSubsteps(
            5f,
            12,
            5
        );

        for (int i = 0; i < wheels.Length; i++)
        {
            if (visuals[i] == null)
                continue;

            wheels[i].GetWorldPose(
                out Vector3 wheelPosition,
                out Quaternion rotation
            );

            visualOffsets[i] =
                Quaternion.Inverse(rotation) *
                visuals[i].rotation;
            visualPositionOffsets[i] =
                Quaternion.Inverse(rotation) *
                (visuals[i].position - wheelPosition);
        }
    }

    void Update()
    {
        engineRunning =
            carEngine != null &&
            carEngine.IsEngineRunning;

        driveInput = 0f;
        steeringInput = 0f;
        brakeRequested = false;

        UpdateFailureStatus();

        Keyboard keyboard = Keyboard.current;

        if (keyboard == null || (!engineRunning && !controlLocked))
            return;

        // Ketika rusak, gas dan perubahan gigi dikunci,
        // tetapi player masih boleh mengendalikan setir dan rem.
        if (!controlLocked)
            ReadGearSelection(keyboard);
        bool a = keyboard.aKey.isPressed;
        bool d = keyboard.dKey.isPressed;

        driveInput = !controlLocked && keyboard.wKey.isPressed ? 1f : 0f;

        steeringInput =
            (d ? 1f : 0f) -
            (a ? 1f : 0f);

        brakeRequested = keyboard.sKey.isPressed || keyboard.spaceKey.isPressed;
    }

    private void ReadGearSelection(Keyboard keyboard)
    {
        if (transmission == null)
            return;

        Key pressedKey = Key.None;
        int gear = 0;
        if (keyboard.nKey.isPressed)
            pressedKey = Key.N;
        else if (keyboard.rKey.isPressed)
        {
            pressedKey = Key.R;
            gear = -1;
        }
        else
        {
            for (int number = 1; number <= 5; number++)
            {
                Key key = (Key)((int)Key.Digit1 + number - 1);
                if (keyboard[key].isPressed)
                {
                    pressedKey = key;
                    gear = number;
                    break;
                }
            }
        }

        if (pressedKey != Key.None && pressedKey != lastGearKey)
            transmission.TrySelectGear(gear, currentSpeedKmh);

        lastGearKey = pressedKey;
    }

    void FixedUpdate()
    {
        if (!wheelsConfigured)
            return;

        float dt = Time.fixedDeltaTime;

        engineRunning =
            carEngine != null &&
            carEngine.IsEngineRunning;

        UpdateVehicleSpeed();
        UpdateGroundedStatus();
        UpdateFailureStatus();

        if (controlLocked)
        {
            HandleVehicleFailure(dt);
            return;
        }

        UpdateSteering(dt);
        UpdateMotorAndBrake(dt);
    }

    private void UpdateFailureStatus()
    {
        controlLocked =
            failureController != null &&
            failureController.ControlLocked;

        vehicleFailure =
            controlLocked;

        emergencyBraking =
            controlLocked &&
            failureController.ShouldBrake;

        hasCrashed =
            failureController != null &&
            failureController.HasCrashed;
    }

    private void UpdateVehicleSpeed()
    {
        Vector3 localForward =
            localForwardAxis.sqrMagnitude > 0.001f
            ? localForwardAxis.normalized
            : Vector3.back;

        currentSpeed = Vector3.Dot(
            rb.linearVelocity,
            rb.rotation * localForward
        );

        currentSpeedKmh =
            currentSpeed * 3.6f;
    }

    private void UpdateGroundedStatus()
    {
        groundedWheels = 0;

        foreach (WheelCollider wheel in wheels)
        {
            if (wheel.isGrounded)
            {
                groundedWheels++;
            }
        }

        isGrounded =
            groundedWheels > 0;
    }

    private float GetSteeringLimit()
    {
        float absoluteSpeed =
            Mathf.Abs(currentSpeedKmh);

        float speedFactor = Mathf.Clamp01(
            absoluteSpeed /
            Mathf.Max(1f, steeringReductionSpeed)
        );

        return Mathf.Lerp(
            maxSteerAngle,
            highSpeedSteerAngle,
            speedFactor
        );
    }

    private void UpdateSteering(float dt)
    {
        float activeSteering =
            engineRunning
            ? steeringInput
            : 0f;

        float targetSteer =
            activeSteering *
            GetSteeringLimit() *
            (invertWheelSteering ? -1f : 1f);

        float response =
            Mathf.Abs(activeSteering) > 0.01f
            ? steeringResponse
            : steeringReturnResponse;

        ApplySteering(
            targetSteer,
            response,
            dt
        );
    }

    private void ApplySteering(
        float targetSteer,
        float response,
        float dt)
    {
        currentSteerAngle = Mathf.Lerp(
            currentSteerAngle,
            targetSteer,
            1f - Mathf.Exp(
                -Mathf.Max(0f, response) * dt
            )
        );

        frontLeft.steerAngle =
            currentSteerAngle;

        frontRight.steerAngle =
            currentSteerAngle;

        rearLeft.steerAngle = 0f;
        rearRight.steerAngle = 0f;
    }

    private void UpdateTransmission(
        float throttle,
        float dt)
    {
        if (transmission == null)
        {
            currentGear = "N";

            engineRev = 0f;
            transmissionTorque = 1f;
            isShifting = false;

            return;
        }

        transmission.UpdateTransmission(
            currentSpeedKmh,
            throttle,
            engineRunning,
            dt
        );

        currentGear =
            transmission.GearLabel;

        engineRev =
            transmission.EngineRev;

        transmissionTorque =
            transmission.TorqueMultiplier;

        isShifting =
            transmission.IsShifting;
    }

    private void UpdateMotorAndBrake(float dt)
    {
        float absoluteSpeed =
            Mathf.Abs(currentSpeedKmh);

        float pedal =
            engineRunning
            ? driveInput
            : 0f;
        int direction = transmission != null ? transmission.DriveDirection : 0;
        float throttle = pedal * direction;
        float limit = transmission != null ? transmission.SpeedLimitKmh : 0f;

        float motorTorque = 0f;
        float brakeTorque = 0f;

        bool changingDirection =
            (throttle > 0f && currentSpeed < -0.5f) ||
            (throttle < 0f && currentSpeed > 0.5f);

        float transmissionInput =
            brakeRequested || changingDirection
            ? 0f
            : pedal;

        UpdateTransmission(
            transmissionInput,
            dt
        );

        if (!engineRunning ||
            brakeRequested ||
            changingDirection)
        {
            accelerationTimer = 0f;

            brakeTorque =
                !engineRunning && absoluteSpeed < 1f
                ? parkingBrakeTorque
                : serviceBrakeTorque;
        }
        else if (throttle > 0f)
        {
            float buildTime = Mathf.Max(
                0.01f,
                accelerationBuildUpTime
            );

            if (isGrounded)
            {
                accelerationTimer = Mathf.Min(
                    accelerationTimer + dt,
                    buildTime
                );
            }

            float accelerationProgress =
                accelerationTimer / buildTime;

            float torque = Mathf.Lerp(
                initialMotorTorque,
                maxMotorTorque,
                accelerationProgress
            );

            float remainingSpeed = Mathf.Clamp01(
                (limit - currentSpeedKmh) / 2f
            );

            motorTorque =
                torque * remainingSpeed;
        }
        else if (throttle < 0f)
        {
            accelerationTimer = 0f;

            float remainingSpeed = Mathf.Clamp01(
                (limit + currentSpeedKmh) / 2f
            );

            motorTorque =
                -reverseMotorTorque *
                remainingSpeed;
        }
        else
        {
            accelerationTimer = 0f;

            brakeTorque =
                absoluteSpeed < 1f
                ? parkingBrakeTorque
                : coastBrakeTorque;
        }

        if (engineRunning &&
            !brakeRequested &&
            !changingDirection &&
            throttle != 0f)
        {
            if (absoluteSpeed > limit + 1f &&
                currentSpeed * throttle > 0f)
            {
                motorTorque = 0f;

                brakeTorque = Mathf.Max(
                    brakeTorque,
                    serviceBrakeTorque *
                    0.25f *
                    Mathf.Clamp01(
                        (absoluteSpeed - limit) / 10f
                    )
                );
            }
        }

        if (transmission != null)
        {
            motorTorque *=
                transmissionTorque;
        }

        float motorDirection =
            invertMotorDirection
            ? -1f
            : 1f;

        currentMotorTorque =
            motorTorque * motorDirection;

        currentBrakeTorque =
            Mathf.Max(0f, brakeTorque);

        ApplyWheelTorque();
    }

    private void HandleVehicleFailure(float dt)
    {
        driveInput = 0f;
        accelerationTimer = 0f;

        // Setir tetap menggunakan input A/D, bukan steering otomatis.
        float targetSteer = steeringInput * GetSteeringLimit() *
            (invertWheelSteering ? -1f : 1f);
        ApplySteering(targetSteer,
            Mathf.Abs(steeringInput) > 0.01f ? steeringResponse : steeringReturnResponse,
            dt);

        UpdateTransmission(0f, dt);
        currentMotorTorque = 0f;

        Vector3 horizontalVelocity = rb.linearVelocity;
        horizontalVelocity.y = 0f;
        float actualSpeed = horizontalVelocity.magnitude;
        float targetSpeed = failureController.TargetSpeedKmh / 3.6f;

        // Target kecepatan turun bertahap. Rem mengikuti selisih
        // kecepatan aktual dan target tanpa mengubah velocity langsung.
        float speedError = actualSpeed - targetSpeed;
        float desiredDeceleration = Mathf.Max(0f,
            failureController.RequestedDeceleration + speedError * failureBrakeGain);

        // Perkirakan torsi rem tiap roda dari massa dan radius roda.
        float radiusSum = 0f;
        int groundedCount = 0;
        foreach (WheelCollider wheel in wheels)
        {
            if (!wheel.isGrounded) continue;
            radiusSum += wheel.radius;
            groundedCount++;
        }
        float averageRadius = groundedCount > 0 ? radiusSum / groundedCount : 0.33f;
        float desiredBrake = rb.mass * desiredDeceleration * averageRadius /
            Mathf.Max(1, groundedCount);
        desiredBrake = Mathf.Clamp(desiredBrake, 0f, Mathf.Max(0f, failureBrakeTorque));
        desiredBrake = Mathf.Max(desiredBrake, Mathf.Max(0f, failureCoastBrakeTorque));

        if (actualSpeed < targetSpeed - 0.15f && !emergencyBraking)
            desiredBrake = 0f;

        if (emergencyBraking)
            desiredBrake = Mathf.Max(desiredBrake, failureBrakeTorque);

        if (brakeRequested)
            desiredBrake = Mathf.Max(desiredBrake, serviceBrakeTorque);

        // Saat mobil sudah hampir diam, tahan dengan parking brake.
        if (isGrounded && actualSpeed <= 0.2f && emergencyBraking)
            desiredBrake = Mathf.Max(desiredBrake, parkingBrakeTorque);

        currentBrakeTorque = Mathf.MoveTowards(
            currentBrakeTorque, Mathf.Max(0f, desiredBrake),
            Mathf.Max(1f, failureBrakeRampRate) * dt);

        ApplyWheelTorque();
    }

    private void ApplyWheelTorque()
    {
        for (int i = 0; i < wheels.Length; i++)
        {
            bool driven =
                allWheelDrive || i >= 2;

            wheels[i].motorTorque =
                driven
                ? currentMotorTorque
                : 0f;

            wheels[i].brakeTorque =
                currentBrakeTorque;
        }
    }

    void LateUpdate()
    {
        if (!wheelsConfigured)
            return;

        for (int i = 0; i < wheels.Length; i++)
        {
            if (visuals[i] == null)
                continue;

            wheels[i].GetWorldPose(
                out Vector3 position,
                out Quaternion rotation
            );

            // Follow the WheelCollider's suspension travel while retaining
            // each wheel model's authored pivot offset.
            visuals[i].position =
                position + rotation * visualPositionOffsets[i];
            visuals[i].rotation = rotation * visualOffsets[i];
        }
    }
}
