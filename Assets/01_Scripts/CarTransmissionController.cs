using System;
using UnityEngine;

public class CarTransmissionController : MonoBehaviour
{
    [Serializable]
    private class ForwardGear
    {
        [Min(0.1f)] public float speedLimit;
        [Min(0.01f)] public float ratio;

        public ForwardGear(float speedLimit, float ratio)
        {
            this.speedLimit = speedLimit;
            this.ratio = ratio;
        }
    }

    [Header("Referensi")]
    public CarMovementController movementController;

    [Header("Spesifikasi Mesin Fortuner")]
    public float maxEngineTorque = 400f;
    public float idleRPM = 750f;
    public float maxEngineRPM = 3400f;
    public float finalDriveRatio = 4.1f;
    public float wheelRadius = 0.39f;
    [Range(0f, 1f)] public float drivetrainEfficiency = 0.85f;

    [Header("Gigi Manual")]
    [SerializeField] private ForwardGear first = new ForwardGear(20f, 3.600f);
    [SerializeField] private ForwardGear second = new ForwardGear(40f, 2.090f);
    [SerializeField] private ForwardGear third = new ForwardGear(60f, 1.488f);
    [SerializeField] private ForwardGear fourth = new ForwardGear(80f, 1.240f);
    [SerializeField] private ForwardGear fifth = new ForwardGear(100f, 1.030f);
    [SerializeField, Min(0.1f)] private float reverseSpeedLimit = 15f;
    [SerializeField, Min(0.01f)] private float reverseGearRatio = 3.732f;
    [SerializeField, Min(0f)] private float directionChangeToleranceKmh = 0.1f;
    [Min(0f)] public float shiftDuration = 0.45f;
    [Range(0f, 1f)] public float shiftTorqueFactor = 0.65f;

    [Header("Pedal dan RPM")]
    [Range(0f, 1f)] public float normalThrottle = 0.4f;
    public float throttleRiseTime = 1.2f;
    public float throttleReleaseTime = 0.6f;
    public float rpmRiseSpeed = 2200f;
    public float rpmFallSpeed = 3000f;
    public float torqueConverterSlipRPM = 650f;
    [SerializeField, Range(0f, 1f)] private float neutralRevFraction = 0.55f;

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

    private float previousGearRatio;

    public int CurrentGear => currentGear;
    public string GearLabel => gearLabel;
    public float EngineRev => engineRev;
    public float EngineRPM => engineRPM;
    public float TorqueMultiplier => torqueMultiplier;
    public bool IsShifting => shiftTimer > 0f;
    public float CurrentThrottle => currentThrottle;
    public int DriveDirection => Math.Sign(currentGear);
    public float SpeedLimitKmh => currentGear == -1 ? reverseSpeedLimit : GetForwardGear(currentGear)?.speedLimit ?? 0f;

    private void Awake()
    {
        if (movementController == null)
            movementController = GetComponent<CarMovementController>();

        ResetTransmission();
    }

    public bool TrySelectGear(int gear, float speedKmh)
    {
        if (gear < -1 || gear > 5 ||
            (gear == -1 && speedKmh > directionChangeToleranceKmh) ||
            (gear > 0 && speedKmh < -directionChangeToleranceKmh) ||
            (gear > 1 && speedKmh <= directionChangeToleranceKmh))
            return false;

        if (gear == currentGear)
            return true;

        previousGearRatio = currentGearRatio;
        currentGear = gear;
        gearLabel = gear == 0 ? "N" : gear == -1 ? "R" : gear.ToString();
        shiftTimer = gear == 0 ? 0f : Mathf.Max(0f, shiftDuration);
        if (!IsShifting)
            currentGearRatio = GetGearRatio();

        return true;
    }

    public void UpdateTransmission(float speedKmh, float throttle, bool engineRunning, float deltaTime)
    {
        if (!engineRunning)
        {
            ResetTransmission();
            return;
        }

        float dt = Mathf.Max(0f, deltaTime);
        currentSpeed = Mathf.Abs(speedKmh);
        float targetThrottle = Mathf.Clamp01(throttle) * normalThrottle;
        float duration = targetThrottle > currentThrottle ? throttleRiseTime : throttleReleaseTime;
        currentThrottle = Mathf.MoveTowards(currentThrottle, targetThrottle, dt / Mathf.Max(0.01f, duration));

        shiftTimer = Mathf.Max(0f, shiftTimer - dt);
        float shiftProgress = IsShifting ? 1f - shiftTimer / Mathf.Max(0.01f, shiftDuration) : 1f;
        currentGearRatio = Mathf.Lerp(previousGearRatio, GetGearRatio(), Mathf.SmoothStep(0f, 1f, shiftProgress));

        UpdateEngineRPM(dt);
        UpdateEngineTorque(shiftProgress);
    }

    private ForwardGear GetForwardGear(int gear)
    {
        switch (gear)
        {
            case 1: return first;
            case 2: return second;
            case 3: return third;
            case 4: return fourth;
            case 5: return fifth;
            default: return null;
        }
    }

    private float GetGearRatio()
    {
        return currentGear == -1 ? reverseGearRatio : GetForwardGear(currentGear)?.ratio ?? 0f;
    }

    private void UpdateEngineRPM(float dt)
    {
        float wheelRPM = (currentSpeed / 3.6f) * 60f / (2f * Mathf.PI * Mathf.Max(0.01f, wheelRadius));
        float drivetrainRPM = wheelRPM * currentGearRatio * finalDriveRatio;
        float launchSlip = (1f - Mathf.Clamp01(currentSpeed / 25f)) * torqueConverterSlipRPM * currentThrottle;
        float pedalTravel = Mathf.InverseLerp(0f, normalThrottle, currentThrottle);
        float targetRPM = currentGear == 0
            ? Mathf.Lerp(idleRPM, maxEngineRPM, pedalTravel * neutralRevFraction)
            : Mathf.Clamp(Mathf.Max(idleRPM, drivetrainRPM) + launchSlip, idleRPM, maxEngineRPM);

        engineRPM = Mathf.Max(idleRPM, engineRPM);
        float response = targetRPM > engineRPM ? rpmRiseSpeed : rpmFallSpeed;
        engineRPM = Mathf.MoveTowards(engineRPM, targetRPM, Mathf.Max(0f, response) * dt);
        engineRev = Mathf.InverseLerp(idleRPM, maxEngineRPM, engineRPM);
    }

    private float CalculateEngineTorqueFactor()
    {
        if (engineRPM < 1600f)
            return Mathf.Lerp(0.6f, 1f, Mathf.InverseLerp(idleRPM, 1600f, engineRPM));

        return Mathf.Lerp(1f, 0.77f, Mathf.InverseLerp(2000f, maxEngineRPM, engineRPM));
    }

    private void UpdateEngineTorque(float shiftProgress)
    {
        currentEngineTorque = maxEngineTorque * CalculateEngineTorqueFactor() * currentThrottle;
        float shiftFactor = Mathf.Lerp(1f, shiftTorqueFactor, Mathf.Sin(shiftProgress * Mathf.PI));
        int drivenWheels = movementController != null && !movementController.allWheelDrive ? 2 : 4;
        bool reverse = currentGear == -1;
        float baseMotorTorque = movementController != null
            ? (reverse ? movementController.reverseMotorTorque : movementController.maxMotorTorque)
            : (reverse ? 1000f : 2500f);

        torquePerWheel = currentEngineTorque * currentGearRatio * finalDriveRatio *
            drivetrainEfficiency * shiftFactor / drivenWheels;
        torqueMultiplier = Mathf.Max(0f, torquePerWheel / Mathf.Max(1f, baseMotorTorque));
    }

    private void ResetTransmission()
    {
        currentGear = 0;
        gearLabel = "N";
        currentSpeed = 0f;
        currentGearRatio = 0f;
        previousGearRatio = 0f;
        engineRPM = 0f;
        engineRev = 0f;
        currentThrottle = 0f;
        currentEngineTorque = 0f;
        torquePerWheel = 0f;
        torqueMultiplier = 0f;
        shiftTimer = 0f;
    }
}

