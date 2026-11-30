
using UnityEngine;

public class CarWheelAnimator : MonoBehaviour
{
    [Header("Referensi")]
    public CarIgnitionController carEngine;
    public SteeringWheelAnimator steeringController;
    public CarMovementController movementController;

    [Header("Roda Depan")]
    public Transform wheelLF;
    public Transform wheelRF;

    [Header("Roda Belakang")]
    public Transform wheelLR;
    public Transform wheelRR;

    [Header("Putaran Roda")]
    public float wheelRadius = 0.39f;
    public Vector3 rotationAxis = Vector3.right;

    [Header("Belokan Roda Depan")]
    public float maxSteerAngle = 35f;
    public Vector3 steeringAxis = Vector3.up;
    public bool invertSteering = true;

    [Header("Arah Putaran")]
    public bool invertLeftWheels = false;
    public bool invertRightWheels = false;

    private Quaternion initialLF;
    private Quaternion initialRF;
    private Quaternion initialLR;
    private Quaternion initialRR;

    private float spinAngle = 0f;

    void Awake()
    {
        // Simpan rotasi awal masing-masing roda.
        if (wheelLF != null)
            initialLF = wheelLF.localRotation;

        if (wheelRF != null)
            initialRF = wheelRF.localRotation;

        if (wheelLR != null)
            initialLR = wheelLR.localRotation;

        if (wheelRR != null)
            initialRR = wheelRR.localRotation;
    }

    void Update()
    {
        // =====================================
        // 1. AMBIL KECEPATAN MOBIL
        // =====================================

        float vehicleSpeed = 0f;

        if (movementController != null)
        {
            vehicleSpeed =
                movementController
                    .CurrentSpeedMetersPerSecond;
        }

        // =====================================
        // 2. HITUNG PUTARAN BAN
        // =====================================

        // Kecepatan putaran ban mengikuti
        // kecepatan mobil, bukan tombol W/S.

        float radius =
            Mathf.Max(0.05f, wheelRadius);

        float angularSpeed =
            (vehicleSpeed / radius) *
            Mathf.Rad2Deg;

        spinAngle = Mathf.Repeat(
            spinAngle +
            angularSpeed * Time.deltaTime,
            360f
        );

        // =====================================
        // 3. AMBIL SUDUT SETIR
        // =====================================

        float steerAngle = 0f;

        bool engineRunning =
            carEngine != null &&
            carEngine.IsEngineRunning;

        if (engineRunning &&
            steeringController != null)
        {
            steerAngle =
                steeringController.SteeringNormalized *
                maxSteerAngle;
        }

        if (invertSteering)
            steerAngle *= -1f;

        // =====================================
        // 4. TENTUKAN SUMBU ROTASI
        // =====================================

        Vector3 spinAxis =
            rotationAxis.normalized;

        Vector3 turnAxis =
            steeringAxis.normalized;

        if (spinAxis.sqrMagnitude < 0.001f)
            spinAxis = Vector3.right;

        if (turnAxis.sqrMagnitude < 0.001f)
            turnAxis = Vector3.up;

        // =====================================
        // 5. ARAH PUTARAN RODA
        // =====================================

        float leftSpin =
            invertLeftWheels
                ? -spinAngle
                : spinAngle;

        float rightSpin =
            invertRightWheels
                ? -spinAngle
                : spinAngle;

        // =====================================
        // 6. RODA DEPAN
        // =====================================

        // Menggelinding dan membelok.
        ApplyRotation(
            wheelLF,
            initialLF,
            leftSpin,
            steerAngle,
            spinAxis,
            turnAxis
        );

        ApplyRotation(
            wheelRF,
            initialRF,
            rightSpin,
            steerAngle,
            spinAxis,
            turnAxis
        );

        // =====================================
        // 7. RODA BELAKANG
        // =====================================

        // Hanya menggelinding.
        ApplyRotation(
            wheelLR,
            initialLR,
            leftSpin,
            0f,
            spinAxis,
            turnAxis
        );

        ApplyRotation(
            wheelRR,
            initialRR,
            rightSpin,
            0f,
            spinAxis,
            turnAxis
        );
    }

    private void ApplyRotation(
        Transform wheel,
        Quaternion initialRotation,
        float spin,
        float steering,
        Vector3 spinAxis,
        Vector3 turnAxis
    )
    {
        if (wheel == null)
            return;

        Quaternion turnRotation =
            Quaternion.AngleAxis(
                steering,
                turnAxis
            );

        Quaternion spinRotation =
            Quaternion.AngleAxis(
                spin,
                spinAxis
            );

        wheel.localRotation =
            turnRotation *
            initialRotation *
            spinRotation;
    }
}
