
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class CarIgnitionController : MonoBehaviour
{
    [Header("Kontrol Setir")]
    public SteeringWheelAnimator steeringController;

    [Header("Audio Mesin")]
    public AudioSource engineStartAudio;
    public AudioSource engineIdleAudio;

    [Header("Audio Pergantian Gigi")]
    public AudioSource gearShiftAudio;

    [Range(0f, 1f)]
    public float gearShiftVolume = 0.5f;

    [Header("Sistem Transmisi")]
    public CarTransmissionController transmission;

    [Header("Pengaturan Suara Mesin")]
    [Range(0f, 1f)]
    public float idleVolume = 0.4f;

    [Range(0f, 1f)]
    public float accelerationVolume = 0.9f;

    public float idlePitch = 1f;
    public float maxPitch = 1.8f;
    public float audioAccelerationDuration = 0.8f;
    public float audioDecelerationDuration = 0.5f;
    public float shiftAudioResponse = 0.12f;

    [Range(0f, 1f)]
    public float shiftRevLimit = 0.25f;

    [Header("Efek Kamera Pergantian Gigi")]
    public Transform shiftCamera;
    public bool enableCameraShiftEffect = true;
    public float cameraShiftAngle = 0.6f;
    public float cameraShiftDuration = 0.3f;

    [Header("Visual Tangan Pada Setir")]
    public GameObject steeringHandLeft;
    public GameObject steeringHandRight;

    [Header("Sistem Temperatur Radiator")]
    public RadiatorTemperatureNeedle radiatorTemperature;

    [Header("Pengujian Keyboard")]
    public bool testWithBKey = true;

    [Header("Status Mesin")]
    [SerializeField] private bool engineStarted;
    [SerializeField] private bool isStarting;

    [Header("Status Audio")]
    [SerializeField] private bool isAccelerating;
    [SerializeField] private float audioAcceleration;
    [SerializeField] private float currentPitch;
    [SerializeField] private float currentVolume;

    [Header("Status Transmisi")]
    [SerializeField] private int currentGear;
    [SerializeField] private int previousGear;
    [SerializeField] private bool isShifting;

    private Quaternion originalCameraRotation;
    private float cameraShiftTimer;
    private float cameraShiftDirection;

    public bool IsEngineRunning => engineStarted;
    public bool IsStarting => isStarting;

    void Awake()
    {
        engineStarted = false;
        isStarting = false;
        isAccelerating = false;
        isShifting = false;

        audioAcceleration = 0f;
        currentPitch = idlePitch;
        currentVolume = idleVolume;

        currentGear = 0;
        previousGear = 0;
        cameraShiftTimer = 0f;

        if (shiftCamera != null)
        {
            originalCameraRotation =
                shiftCamera.localRotation;
        }

        if (steeringHandLeft != null)
            steeringHandLeft.SetActive(true);

        if (steeringHandRight != null)
            steeringHandRight.SetActive(true);

        if (steeringController != null)
            steeringController.enabled = false;

        if (engineStartAudio != null)
        {
            engineStartAudio.playOnAwake = false;
            engineStartAudio.loop = false;
            engineStartAudio.Stop();
        }

        if (engineIdleAudio != null)
        {
            engineIdleAudio.playOnAwake = false;
            engineIdleAudio.loop = true;
            engineIdleAudio.pitch = idlePitch;
            engineIdleAudio.volume = idleVolume;
            engineIdleAudio.Stop();
        }

        if (gearShiftAudio != null)
        {
            gearShiftAudio.playOnAwake = false;
            gearShiftAudio.loop = false;
            gearShiftAudio.Stop();
        }

        if (radiatorTemperature != null)
        {
            radiatorTemperature.SetEngineRunning(false);
        }
    }

    void Update()
    {
        Keyboard keyboard = Keyboard.current;

        if (testWithBKey &&
            keyboard != null &&
            keyboard.bKey.wasPressedThisFrame)
        {
            StartEngine();
        }

        if (!engineStarted)
            return;

        UpdateTransmissionStatus();
        UpdateEngineAudio();
    }

    void LateUpdate()
    {
        UpdateCameraShiftEffect();
    }

    public void StartEngine()
    {
        if (engineStarted || isStarting)
            return;

        isStarting = true;

        StartCoroutine(EngineStartSequence());
    }

    private IEnumerator EngineStartSequence()
    {
        if (engineStartAudio != null &&
            engineStartAudio.clip != null &&
            engineStartAudio.isActiveAndEnabled)
        {
            engineStartAudio.Play();

            yield return null;

            while (engineStartAudio.isPlaying)
            {
                yield return null;
            }
        }
        else
        {
            yield return null;
        }

        if (engineIdleAudio != null &&
            engineIdleAudio.clip != null)
        {
            engineIdleAudio.pitch = idlePitch;
            engineIdleAudio.volume = idleVolume;
            engineIdleAudio.Play();
        }

        if (steeringController != null)
        {
            steeringController.enabled = true;
        }

        if (radiatorTemperature != null)
        {
            radiatorTemperature.SetEngineRunning(true);
        }

        engineStarted = true;
        isStarting = false;
    }

    private void UpdateTransmissionStatus()
    {
        if (transmission == null)
            return;

        currentGear = transmission.CurrentGear;
        isShifting = transmission.IsShifting;

        if (currentGear != previousGear)
        {
            if (currentGear > 0 &&
                previousGear > 0)
            {
                bool shiftingUp =
                    currentGear > previousGear;

                PlayGearShiftEffect(shiftingUp);
            }

            previousGear = currentGear;
        }
    }

    private void PlayGearShiftEffect(bool shiftingUp)
    {
        if (gearShiftAudio != null &&
            gearShiftAudio.clip != null &&
            gearShiftAudio.isActiveAndEnabled)
        {
            gearShiftAudio.PlayOneShot(
                gearShiftAudio.clip,
                gearShiftVolume
            );
        }

        if (enableCameraShiftEffect &&
            shiftCamera != null)
        {
            cameraShiftTimer = Mathf.Max(
                0.01f,
                cameraShiftDuration
            );

            cameraShiftDirection =
                shiftingUp ? 1f : -0.5f;
        }
    }

    private void UpdateEngineAudio()
    {
        if (engineIdleAudio == null)
            return;

        Keyboard keyboard = Keyboard.current;

        isAccelerating =
            keyboard != null &&
            (keyboard.wKey.isPressed !=
             keyboard.sKey.isPressed) &&
            !keyboard.spaceKey.isPressed;

        float targetAcceleration =
            isAccelerating ? 1f : 0f;

        if (transmission != null)
        {
            targetAcceleration =
                isAccelerating
                ? transmission.EngineRev
                : 0f;
        }

        float duration =
            targetAcceleration > audioAcceleration
            ? audioAccelerationDuration
            : audioDecelerationDuration;

        if (isShifting)
        {
            targetAcceleration = Mathf.Min(
                targetAcceleration,
                shiftRevLimit
            );

            duration = shiftAudioResponse;
        }

        audioAcceleration = Mathf.MoveTowards(
            audioAcceleration,
            targetAcceleration,
            Time.deltaTime /
            Mathf.Max(0.01f, duration)
        );

        float smoothAcceleration =
            Mathf.SmoothStep(
                0f,
                1f,
                audioAcceleration
            );

        currentPitch = Mathf.Lerp(
            idlePitch,
            maxPitch,
            smoothAcceleration
        );

        currentVolume = Mathf.Lerp(
            idleVolume,
            accelerationVolume,
            smoothAcceleration
        );

        engineIdleAudio.pitch = currentPitch;
        engineIdleAudio.volume = currentVolume;
    }

    private void UpdateCameraShiftEffect()
    {
        if (shiftCamera == null ||
            cameraShiftTimer <= 0f)
            return;

        if (!enableCameraShiftEffect)
        {
            cameraShiftTimer = 0f;

            shiftCamera.localRotation =
                originalCameraRotation;

            return;
        }

        cameraShiftTimer = Mathf.Max(
            0f,
            cameraShiftTimer - Time.deltaTime
        );

        float progress =
            1f - cameraShiftTimer /
            Mathf.Max(0.01f, cameraShiftDuration);

        float cameraPitch =
            Mathf.Sin(progress * Mathf.PI) *
            cameraShiftAngle *
            cameraShiftDirection;

        shiftCamera.localRotation =
            originalCameraRotation *
            Quaternion.Euler(
                cameraPitch,
                0f,
                0f
            );

        if (cameraShiftTimer <= 0f)
        {
            shiftCamera.localRotation =
                originalCameraRotation;
        }
    }

    void OnDisable()
    {
        if (shiftCamera != null &&
            cameraShiftTimer > 0f)
        {
            shiftCamera.localRotation =
                originalCameraRotation;
        }

        cameraShiftTimer = 0f;
    }
}
