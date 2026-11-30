
using UnityEngine;
using UnityEngine.InputSystem;

public class RadiatorTemperatureNeedle : MonoBehaviour
{
    [Header("Jarum Temperatur")]
    public Transform waterTempNeedle;

    [Header("Pengaturan Temperatur")]
    public float initialTemperature = 30f;
    public float maxTemperature = 120f;
    public float heatDuration = 30f;

    [Header("Pengaturan Overheat")]
    public float overheatTransitionDuration = 1.5f;

    [Range(0f, 0.95f)]
    public float preOverheatProgress = 0.85f;

    [Header("Rotasi Jarum")]
    public float hotAngleZ = 60f;
    public float redZoneStartAngle = 60f;

    [Header("Deteksi Mobil Bergerak")]
    public Rigidbody carRigidbody;
    public float minimumSpeed = 0.3f;
    public bool testMovementWithWS = false;

    [Header("Status Simulasi")]
    [SerializeField] private bool engineRunning;
    [SerializeField] private bool isMoving;
    [SerializeField] private bool isOverheat;
    [SerializeField] private float currentTemperature;
    [SerializeField] private float currentNeedleAngle;
    [SerializeField] private float temperatureProgress;
    [SerializeField] private float overheatTimer;

    private Quaternion coldRotation;
    private float overheatStartProgress;

    public float CurrentTemperature =>
        currentTemperature;

    public float MaxTemperature =>
        maxTemperature;

    public float TemperatureProgress =>
        temperatureProgress;

    public bool IsOverheat =>
        isOverheat;

    public bool IsEngineRunning =>
        engineRunning;

    void Awake()
    {
        engineRunning = false;
        isMoving = false;
        isOverheat = false;
        temperatureProgress = 0f;
        currentNeedleAngle = 0f;
        currentTemperature = initialTemperature;
        overheatTimer = 0f;

        if (waterTempNeedle != null)
        {
            coldRotation =
                waterTempNeedle.localRotation;
        }

    }

    void Update()
    {
        isMoving =
            engineRunning &&
            CheckCarMovement();

        if (isOverheat || isMoving)
            UpdateTemperature();

        currentTemperature = Mathf.Lerp(
            initialTemperature,
            maxTemperature,
            temperatureProgress
        );

        currentNeedleAngle =
            hotAngleZ * temperatureProgress;

        UpdateNeedle();
    }

    private float GetRedZoneProgress()
    {
        float maximumAngle =
            Mathf.Abs(hotAngleZ);

        if (maximumAngle <= 0.001f)
            return 1f;

        return Mathf.Clamp(
            Mathf.Abs(redZoneStartAngle) /
            maximumAngle,
            0.01f,
            1f
        );
    }

    private void UpdateTemperature()
    {
        float redZoneProgress =
            GetRedZoneProgress();

        if (!isOverheat)
        {
            float safeProgress =
                redZoneProgress *
                preOverheatProgress;

            if (temperatureProgress < safeProgress)
            {
                temperatureProgress =
                    Mathf.MoveTowards(
                        temperatureProgress,
                        safeProgress,
                        Time.deltaTime /
                        Mathf.Max(0.01f, heatDuration)
                    );
            }

            return;
        }

        overheatTimer += Time.deltaTime;

        float progress = Mathf.Clamp01(
            overheatTimer /
            Mathf.Max(
                0.01f,
                overheatTransitionDuration
            )
        );

        temperatureProgress = Mathf.Lerp(
            overheatStartProgress,
            redZoneProgress,
            Mathf.SmoothStep(0f, 1f, progress)
        );

        if (progress >= 1f)
            temperatureProgress = Mathf.MoveTowards(redZoneProgress, 1f,
                Mathf.Max(0f, overheatTimer - overheatTransitionDuration) / Mathf.Max(0.01f, heatDuration));
    }

    private void UpdateNeedle()
    {
        if (waterTempNeedle == null)
            return;

        waterTempNeedle.localRotation =
            coldRotation *
            Quaternion.Euler(
                0f,
                0f,
                currentNeedleAngle
            );
    }

    private bool CheckCarMovement()
    {
        if (carRigidbody != null)
        {
            Vector3 velocity =
                carRigidbody.linearVelocity;

            velocity.y = 0f;

            if (velocity.magnitude > minimumSpeed)
                return true;
        }

        if (testMovementWithWS &&
            Keyboard.current != null)
        {
            return Keyboard.current.wKey.isPressed ||
                   Keyboard.current.sKey.isPressed;
        }

        return false;
    }

    public void SetEngineRunning(bool running)
    {
        engineRunning = running;
    }

    public void TriggerOverheat()
    {
        if (isOverheat)
            return;

        overheatStartProgress = temperatureProgress;
        overheatTimer = 0f;
        isOverheat = true;
    }
}
