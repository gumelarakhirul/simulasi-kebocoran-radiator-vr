
using UnityEngine;

public class CarTransmissionController : MonoBehaviour
{
    [Header("Referensi")]
    public CarMovementController movementController;

    [Header("Spesifikasi Mesin Fortuner")]
    public float maxEngineTorque = 400f;
    public float idleRPM = 750f;
    public float maxEngineRPM = 3400f;
    public float finalDriveRatio = 4.1f;
    public float wheelRadius = 0.39f;

    [Range(0f, 1f)]
    public float drivetrainEfficiency = 0.85f;

    [Header("Pengaturan Pedal Gas")]
    [Range(0f, 1f)]
    public float normalThrottle = 0.4f;

    public float throttleRiseTime = 1.2f;
    public float throttleReleaseTime = 0.6f;

    [Header("Pengaturan RPM")]
    public float rpmRiseSpeed = 2200f;
    public float rpmFallSpeed = 3000f;
    public float torqueConverterSlipRPM = 650f;

    [Header("Pengaturan Pergantian Gigi")]
    public float shiftDuration = 0.45f;
    public float minimumGearHoldTime = 1.5f;

    [Range(0f, 1f)]
    public float shiftTorqueFactor = 0.65f;

    [Range(0.5f, 0.95f)]
    public float downshiftSpeedFactor = 0.78f;

    [Header("RPM Naik Gigi")]
    public float gear1ShiftRPM = 2300f;
    public float gear2ShiftRPM = 2200f;
    public float gear3ShiftRPM = 2100f;
    public float gear4ShiftRPM = 1950f;
    public float gear5ShiftRPM = 1750f;

    [Header("Status Transmisi")]
    [SerializeField] private int currentGear;
    [SerializeField] private string gearLabel = "N";
    [SerializeField] private float currentSpeed;
    [SerializeField] private float currentGearRatio;
    [SerializeField] private float engineRPM;
    [SerializeField] private float engineRev;
    [SerializeField] private float currentThrottle;
    [SerializeField] private float currentEngineTorque;
    [SerializeField] private float torquePerWheel;
    [SerializeField] private float torqueMultiplier;
    [SerializeField] private float shiftTimer;
    [SerializeField] private float gearHoldTimer;
    [SerializeField] private bool isShifting;

    private readonly float[] gearRatios =
    {
        3.600f,
        2.090f,
        1.488f,
        1.000f,
        0.687f,
        0.580f
    };

    private const float reverseGearRatio = 3.732f;

    private float previousGearRatio;

    public int CurrentGear => currentGear;
    public string GearLabel => gearLabel;
    public float EngineRev => engineRev;
    public float EngineRPM => engineRPM;
    public float TorqueMultiplier => torqueMultiplier;
    public bool IsShifting => isShifting;
    public float CurrentThrottle => currentThrottle;

    void Awake()
    {
        if (movementController == null)
        {
            movementController =
                GetComponent<CarMovementController>();
        }

        ResetTransmission();
    }

    public void UpdateTransmission(
        float speedKmh,
        float throttle,
        bool engineRunning,
        float deltaTime)
    {
        float dt = Mathf.Max(0f, deltaTime);

        currentSpeed = Mathf.Abs(speedKmh);

        if (!engineRunning)
        {
            ResetTransmission();
            return;
        }

        UpdateThrottle(throttle, dt);
        UpdateShiftTimers(dt);

        bool reversing =
            speedKmh < -1.8f ||
            (currentSpeed <= 1.8f &&
             (throttle < 0f ||
              (throttle == 0f &&
               currentGear == -1)));

        if (reversing)
        {
            if (currentGear != -1)
            {
                SetGearImmediate(-1);
            }
        }
        else
        {
            if (currentGear < 1)
            {
                SetGearImmediate(1);
            }

            if (currentSpeed < 2f &&
                currentGear > 1)
            {
                SetGearImmediate(1);
            }

            UpdateAutomaticGear();
        }

        UpdateEngineRPM(dt);
        UpdateEngineTorque(throttle);

        gearLabel =
            currentGear == -1
                ? "R"
                : currentGear == 0
                    ? "N"
                    : currentGear.ToString();
    }

    private void UpdateThrottle(
        float throttle,
        float dt)
    {
        float targetThrottle =
            Mathf.Clamp01(Mathf.Abs(throttle)) *
            normalThrottle;

        float duration =
            targetThrottle > currentThrottle
                ? throttleRiseTime
                : throttleReleaseTime;

        currentThrottle = Mathf.MoveTowards(
            currentThrottle,
            targetThrottle,
            dt / Mathf.Max(0.01f, duration)
        );
    }

    private void UpdateShiftTimers(float dt)
    {
        shiftTimer = Mathf.Max(
            0f,
            shiftTimer - dt
        );

        gearHoldTimer = Mathf.Max(
            0f,
            gearHoldTimer - dt
        );

        isShifting = shiftTimer > 0f;
    }

    private void UpdateAutomaticGear()
    {
        if (isShifting ||
            gearHoldTimer > 0f)
            return;

        if (currentGear < 6)
        {
            float upshiftSpeed =
                GetUpshiftSpeed(currentGear);

            if (currentSpeed >= upshiftSpeed)
            {
                BeginShift(currentGear + 1);
                return;
            }
        }

        if (currentGear > 1)
        {
            float downshiftSpeed =
                GetUpshiftSpeed(currentGear - 1) *
                downshiftSpeedFactor;

            if (currentSpeed <= downshiftSpeed)
            {
                BeginShift(currentGear - 1);
            }
        }
    }

    private float GetUpshiftRPM(int gear)
    {
        switch (gear)
        {
            case 1:
                return gear1ShiftRPM;

            case 2:
                return gear2ShiftRPM;

            case 3:
                return gear3ShiftRPM;

            case 4:
                return gear4ShiftRPM;

            case 5:
                return gear5ShiftRPM;

            default:
                return maxEngineRPM;
        }
    }

    private float GetUpshiftSpeed(int gear)
    {
        float gearRatio = GetGearRatio(gear);

        float totalRatio =
            gearRatio * finalDriveRatio;

        float wheelRPM =
            GetUpshiftRPM(gear) /
            Mathf.Max(0.01f, totalRatio);

        float wheelCircumference =
            2f * Mathf.PI *
            Mathf.Max(0.01f, wheelRadius);

        return wheelRPM *
               wheelCircumference *
               60f / 1000f;
    }

    private float GetGearRatio(int gear)
    {
        if (gear == -1)
            return reverseGearRatio;

        if (gear >= 1 && gear <= 6)
            return gearRatios[gear - 1];

        return 0f;
    }

    private void SetGearImmediate(int gear)
    {
        currentGear = gear;

        currentGearRatio =
            GetGearRatio(gear);

        previousGearRatio =
            currentGearRatio;

        shiftTimer = 0f;
        gearHoldTimer = 0f;
        isShifting = false;
    }

    private void BeginShift(int targetGear)
    {
        previousGearRatio =
            GetGearRatio(currentGear);

        currentGear = Mathf.Clamp(
            targetGear,
            1,
            6
        );

        shiftTimer =
            Mathf.Max(0.01f, shiftDuration);

        gearHoldTimer =
            shiftTimer +
            Mathf.Max(0f, minimumGearHoldTime);

        isShifting = true;
    }

    private void UpdateEngineRPM(float dt)
    {
        float speedMetersPerSecond =
            currentSpeed / 3.6f;

        float wheelCircumference =
            2f * Mathf.PI *
            Mathf.Max(0.01f, wheelRadius);

        float wheelRPM =
            speedMetersPerSecond /
            wheelCircumference *
            60f;

        float targetGearRatio =
            GetGearRatio(currentGear);

        float drivetrainRPM =
            wheelRPM *
            targetGearRatio *
            finalDriveRatio;

        float launchSlipFactor =
            1f - Mathf.Clamp01(
                currentSpeed / 25f
            );

        float converterSlip =
            torqueConverterSlipRPM *
            currentThrottle *
            launchSlipFactor;

        float targetRPM = Mathf.Clamp(
            Mathf.Max(
                idleRPM,
                drivetrainRPM
            ) + converterSlip,
            idleRPM,
            maxEngineRPM
        );

        if (engineRPM < idleRPM)
        {
            engineRPM = idleRPM;
        }

        float rpmResponse =
            targetRPM > engineRPM
                ? rpmRiseSpeed
                : rpmFallSpeed;

        engineRPM = Mathf.MoveTowards(
            engineRPM,
            targetRPM,
            Mathf.Max(0f, rpmResponse) * dt
        );

        engineRev = Mathf.InverseLerp(
            idleRPM,
            maxEngineRPM,
            engineRPM
        );

        if (isShifting)
        {
            float progress =
                1f - shiftTimer /
                Mathf.Max(0.01f, shiftDuration);

            currentGearRatio = Mathf.Lerp(
                previousGearRatio,
                targetGearRatio,
                Mathf.SmoothStep(
                    0f,
                    1f,
                    progress
                )
            );
        }
        else
        {
            currentGearRatio =
                targetGearRatio;
        }
    }

    private float CalculateEngineTorqueFactor()
    {
        if (engineRPM < 1600f)
        {
            float progress = Mathf.InverseLerp(
                idleRPM,
                1600f,
                engineRPM
            );

            return Mathf.Lerp(
                0.6f,
                1f,
                progress
            );
        }

        if (engineRPM <= 2000f)
        {
            return 1f;
        }

        float highRPMProgress =
            Mathf.InverseLerp(
                2000f,
                3400f,
                engineRPM
            );

        return Mathf.Lerp(
            1f,
            0.77f,
            highRPMProgress
        );
    }

    private void UpdateEngineTorque(float throttle)
    {
        float engineTorqueFactor =
            CalculateEngineTorqueFactor();

        currentEngineTorque =
            maxEngineTorque *
            engineTorqueFactor *
            currentThrottle;

        float shiftFactor = 1f;

        if (isShifting)
        {
            float shiftProgress = Mathf.Clamp01(
                1f - shiftTimer /
                Mathf.Max(0.01f, shiftDuration)
            );

            float shiftCurve = Mathf.Sin(
                shiftProgress * Mathf.PI
            );

            shiftFactor = Mathf.Lerp(
                1f,
                shiftTorqueFactor,
                shiftCurve
            );
        }

        int drivenWheels = 4;

        float baseMotorTorque =
            throttle < 0f
                ? 1000f
                : 2500f;

        if (movementController != null)
        {
            drivenWheels =
                movementController.allWheelDrive
                    ? 4
                    : 2;

            baseMotorTorque =
                throttle < 0f
                    ? movementController.reverseMotorTorque
                    : movementController.maxMotorTorque;
        }

        torquePerWheel =
            currentEngineTorque *
            currentGearRatio *
            finalDriveRatio *
            drivetrainEfficiency *
            shiftFactor /
            drivenWheels;

        torqueMultiplier =
            Mathf.Max(
                0f,
                torquePerWheel /
                Mathf.Max(1f, baseMotorTorque)
            );
    }

    private void ResetTransmission()
    {
        currentGear = 0;
        gearLabel = "N";

        currentGearRatio = 0f;
        previousGearRatio = 0f;

        engineRPM = 0f;
        engineRev = 0f;

        currentThrottle = 0f;
        currentEngineTorque = 0f;

        torquePerWheel = 0f;
        torqueMultiplier = 0f;

        shiftTimer = 0f;
        gearHoldTimer = 0f;

        isShifting = false;
    }
}
