
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class CarExplosionController : MonoBehaviour
{
    [Header("Referensi Mobil")]
    public RadiatorTemperatureNeedle radiatorTemperature;
    public WindshieldCrackController windshieldController;
    public CarFailureController failureController;

    [Header("Asap Radiator")]
    public RadiatorSmokeController radiatorSmokeController;
    public ParticleSystem radiatorSmoke;

    [Header("Particle System")]
    public ParticleSystem explosionFire;
    public ParticleSystem explosionSmoke;
    public ParticleSystem continuousFire;

    [Header("Audio")]
    public AudioSource skidAudio;
    public AudioSource crashImpactAudio;
    public AudioSource explosionAudio;
    public AudioSource burningFireAudio;

    [Header("Pengaturan Ledakan")]
    public LayerMask crashLayers;
    public float minimumImpactSpeed = 4f;
    public float explosionDelay = 1.5f;
    public float burningDelay = 0.5f;
    public bool requireOverheat = true;

    [Header("Pengaturan Mobil Berhenti")]
    public Rigidbody carRigidbody;
    public float stopSpeedThreshold = 0.2f;
    public float stopAngularThreshold = 0.25f;
    public float stopConfirmationDuration = 0.5f;

    [Header("Pengujian")]
    public bool testWithLKey = true;
    public bool testExplosion;

    [Header("Status Audio")]
    [SerializeField] private bool skidAudioPlayed;
    [SerializeField] private bool isSkidAudioPlaying;
    [SerializeField] private bool crashAudioPlayed;

    [Header("Status Mobil")]
    [SerializeField] private bool waitingForCarStop;
    [SerializeField] private bool carHasStopped;
    [SerializeField] private float currentSpeedKmh;
    [SerializeField] private float stoppedTimer;

    [Header("Status Ledakan")]
    [SerializeField] private bool radiatorSmokeStopped;
    [SerializeField] private bool explosionTriggered;
    [SerializeField] private bool hasExploded;
    [SerializeField] private bool isBurning;
    [SerializeField] private float lastImpactSpeed;
    [SerializeField] private float lastImpactSpeedKmh;
    [SerializeField] private string collidedObject;

    public bool HasExploded => hasExploded;
    public bool IsBurning => isBurning;
    public bool ExplosionTriggered => explosionTriggered;
    public bool CarHasStopped => carHasStopped;

    void Awake()
    {
        if (carRigidbody == null)
        {
            carRigidbody = GetComponent<Rigidbody>();
        }

        skidAudioPlayed = false;
        isSkidAudioPlaying = false;
        crashAudioPlayed = false;

        waitingForCarStop = false;
        carHasStopped = false;

        radiatorSmokeStopped = false;
        explosionTriggered = false;
        hasExploded = false;
        isBurning = false;

        currentSpeedKmh = 0f;
        stoppedTimer = 0f;
        lastImpactSpeed = 0f;
        lastImpactSpeedKmh = 0f;

        collidedObject = "";

        StopEffect(explosionFire);
        StopEffect(explosionSmoke);
        StopEffect(continuousFire);

        SetupAudio(skidAudio, false);
        SetupAudio(crashImpactAudio, false);
        SetupAudio(explosionAudio, false);
        SetupAudio(burningFireAudio, true);
    }

    void Update()
    {
        UpdateCarSpeed();
        UpdateSkidAudio();

        if (testExplosion)
        {
            testExplosion = false;
            TriggerExplosion();
        }

        Keyboard keyboard = Keyboard.current;

        if (testWithLKey &&
            keyboard != null &&
            keyboard.lKey.wasPressedThisFrame)
        {
            TriggerExplosion();
        }
    }

    private void UpdateCarSpeed()
    {
        if (carRigidbody == null)
        {
            currentSpeedKmh = 0f;
            return;
        }

        currentSpeedKmh =
            carRigidbody.linearVelocity.magnitude * 3.6f;
    }

    private void UpdateSkidAudio()
    {
        if (failureController == null ||
            explosionTriggered)
        {
            StopSkidAudio();
            return;
        }

        bool isSwerving =
            failureController.ControlLocked &&
            !failureController.ShouldBrake &&
            !failureController.HasCrashed;

        if (isSwerving)
        {
            StartSkidAudio();
        }
        else
        {
            StopSkidAudio();
        }
    }

    private void StartSkidAudio()
    {
        if (skidAudio == null ||
            skidAudio.clip == null ||
            !skidAudio.isActiveAndEnabled)
        {
            return;
        }

        if (!skidAudioPlayed)
        {
            skidAudio.loop = false;
            skidAudio.Play();

            skidAudioPlayed = true;
        }

        isSkidAudioPlaying = skidAudio.isPlaying;
    }

    private void StopSkidAudio()
    {
        if (skidAudio != null &&
            skidAudio.isPlaying)
        {
            skidAudio.Stop();
        }

        isSkidAudioPlaying = false;
    }

    private void PlayCrashAudio()
    {
        StopSkidAudio();

        if (crashAudioPlayed)
            return;

        if (crashImpactAudio == null ||
            crashImpactAudio.clip == null ||
            !crashImpactAudio.isActiveAndEnabled)
        {
            return;
        }

        crashAudioPlayed = true;

        crashImpactAudio.loop = false;
        crashImpactAudio.Play();
    }

    void OnCollisionEnter(Collision collision)
    {
        int hitLayer =
            collision.collider.gameObject.layer;

        if ((crashLayers.value &
            (1 << hitLayer)) == 0)
        {
            return;
        }

        EvaluateImpact(collision);
    }

    public void EvaluateImpact(Collision collision)
    {
        if (explosionTriggered)
            return;

        lastImpactSpeed =
            collision.relativeVelocity.magnitude;

        lastImpactSpeedKmh =
            lastImpactSpeed * 3.6f;

        collidedObject =
            collision.collider.gameObject.name;

        if (lastImpactSpeed < minimumImpactSpeed)
            return;

        if (requireOverheat)
        {
            if (radiatorTemperature == null ||
                !radiatorTemperature.IsOverheat)
            {
                return;
            }
        }

        TriggerExplosion();
    }

    public void TriggerExplosion()
    {
        if (explosionTriggered ||
            carRigidbody == null)
        {
            return;
        }

        explosionTriggered = true;

        StopSkidAudio();

        StartCoroutine(ExplosionSequence());
    }

    private IEnumerator ExplosionSequence()
    {
        PlayCrashAudio();

        if (windshieldController != null)
        {
            windshieldController.ShowCrack();
        }

        waitingForCarStop = true;
        carHasStopped = false;
        stoppedTimer = 0f;

        float confirmationDuration =
            Mathf.Max(0f, stopConfirmationDuration);

        float requiredStopDuration =
            confirmationDuration +
            Mathf.Max(0f, explosionDelay);

        WaitForFixedUpdate waitForPhysics =
            new WaitForFixedUpdate();

        while (true)
        {
            if (carRigidbody == null)
            {
                waitingForCarStop = false;
                yield break;
            }

            float currentSpeed =
                carRigidbody.linearVelocity.magnitude;

            float angularSpeed =
                carRigidbody.angularVelocity.magnitude;

            currentSpeedKmh = currentSpeed * 3.6f;

            bool isStationary =
                currentSpeed <=
                Mathf.Max(0f, stopSpeedThreshold) &&
                angularSpeed <=
                Mathf.Max(0f, stopAngularThreshold);

            if (isStationary)
            {
                stoppedTimer += Time.fixedDeltaTime;
            }
            else
            {
                stoppedTimer = 0f;
            }

            carHasStopped =
                isStationary &&
                stoppedTimer >= confirmationDuration;

            waitingForCarStop = !carHasStopped;

            if (isStationary &&
                stoppedTimer >= requiredStopDuration)
            {
                break;
            }

            yield return waitForPhysics;
        }

        waitingForCarStop = false;
        carHasStopped = true;

        StopRadiatorSmoke();

        hasExploded = true;

        PlayEffect(explosionFire);
        PlayEffect(explosionSmoke);
        PlayAudio(explosionAudio);

        yield return new WaitForSeconds(
            Mathf.Max(0f, burningDelay)
        );

        isBurning = true;

        PlayEffect(continuousFire);
        PlayAudio(burningFireAudio);
    }

    private void StopRadiatorSmoke()
    {
        if (radiatorSmokeController != null)
        {
            radiatorSmokeController.enabled = false;
        }

        if (radiatorSmoke != null)
        {
            radiatorSmoke.Stop(
                true,
                ParticleSystemStopBehavior
                    .StopEmittingAndClear
            );

            radiatorSmokeStopped = true;
        }
    }

    private void SetupAudio(
        AudioSource source,
        bool looping)
    {
        if (source == null)
            return;

        source.playOnAwake = false;
        source.loop = looping;
        source.Stop();
    }

    private void PlayAudio(AudioSource source)
    {
        if (source == null ||
            source.clip == null ||
            !source.isActiveAndEnabled)
        {
            return;
        }

        source.Play();
    }

    private void PlayEffect(ParticleSystem effect)
    {
        if (effect == null)
            return;

        effect.gameObject.SetActive(true);
        effect.Play(true);
    }

    private void StopEffect(ParticleSystem effect)
    {
        if (effect == null)
            return;

        effect.Stop(
            true,
            ParticleSystemStopBehavior
                .StopEmittingAndClear
        );
    }

    void OnDisable()
    {
        StopSkidAudio();
    }
}
