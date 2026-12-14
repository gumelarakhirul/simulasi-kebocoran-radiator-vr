
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class CarExplosionController : MonoBehaviour
{
    [Header("Referensi Mobil")]
    public RadiatorTemperatureNeedle radiatorTemperature;
    public CarFailureController failureController;
    public Rigidbody carRigidbody;

    [Header("Asap Radiator")]
    public RadiatorSmokeController radiatorSmokeController;
    public ParticleSystem radiatorSmoke;

    [Header("Particle System")]
    public ParticleSystem explosionFire;
    public ParticleSystem explosionSmoke;
    public ParticleSystem continuousFire;

    [Header("Audio")]
    public AudioSource explosionAudio;
    public AudioSource burningFireAudio;

    // Referensi audio lama.
    public AudioSource skidAudio;
    public AudioSource crashImpactAudio;

    [Header("Audio Mesin yang Dimatikan")]
    public AudioSource[] engineAudioSources;

    [Header("Pengaturan Ledakan")]
    [Min(0f)]
    public float smokeDurationBeforeExplosion = 5f;

    [Min(0f)]
    public float collisionExplosionDelay = 0.2f;

    [Min(0f)]
    public float burningDelay = 0.5f;

    [Header("Pengaturan Mobil Berhenti")]
    [Min(0.01f)]
    public float stopSpeedThreshold = 0.2f;

    [Min(0.01f)]
    public float stopAngularThreshold = 0.25f;

    [Min(0f)]
    public float stopConfirmationDuration = 1f;

    [Header("Pengujian")]
    public bool testWithLKey = false;
    public bool testExplosion;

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
    [SerializeField] private float smokeTimer;

    [Header("Status Audio Mesin")]
    [SerializeField] private bool engineAudioStopped;

    // Property status simulasi.
    public bool HasExploded => hasExploded;
    public bool IsBurning => isBurning;
    public bool ExplosionTriggered => explosionTriggered;
    public bool CarHasStopped => carHasStopped;

    public bool RadiatorSmokeStopped => radiatorSmokeStopped;
    public bool WaitingForCarStop => waitingForCarStop;
    public bool EngineAudioStopped => engineAudioStopped;

    private Coroutine sequence;

    void Awake()
    {
        if (carRigidbody == null)
        {
            carRigidbody = GetComponent<Rigidbody>();
        }

        if (failureController == null)
        {
            failureController =
                GetComponent<CarFailureController>();
        }

        if (radiatorSmoke == null &&
            radiatorSmokeController != null)
        {
            radiatorSmoke =
                radiatorSmokeController.smokeEffect;
        }

        // Reset status simulasi.
        testExplosion = false;

        waitingForCarStop = false;
        carHasStopped = false;
        radiatorSmokeStopped = false;

        explosionTriggered = false;
        hasExploded = false;
        isBurning = false;
        engineAudioStopped = false;

        currentSpeedKmh = 0f;
        stoppedTimer = 0f;
        smokeTimer = 0f;

        // Matikan particle effect saat awal.
        StopEffect(explosionFire);
        StopEffect(explosionSmoke);
        StopEffect(continuousFire);
        StopEffect(radiatorSmoke);

        // Konfigurasi audio.
        SetupAudio(skidAudio, false);
        SetupAudio(crashImpactAudio, false);
        SetupAudio(explosionAudio, false);
        SetupAudio(burningFireAudio, true);

        if (failureController == null)
        {
            Debug.LogError(
                "CarExplosionController: " +
                "CarFailureController belum diisi.",
                this
            );
        }

        if (radiatorSmokeController == null &&
            radiatorSmoke == null)
        {
            Debug.LogWarning(
                "CarExplosionController: " +
                "Referensi asap belum diisi.",
                this
            );
        }
    }

    void Update()
    {
        currentSpeedKmh = carRigidbody != null
            ? carRigidbody.linearVelocity.magnitude * 3.6f
            : 0f;

        // Setelah meledak, pastikan suara mesin
        // tidak dimainkan kembali.
        if (hasExploded)
        {
            StopEngineAudio();
            return;
        }

        Keyboard keyboard = Keyboard.current;

        // Pengujian manual.
        if (testExplosion ||
            (testWithLKey &&
             keyboard != null &&
             keyboard.lKey.wasPressedThisFrame))
        {
            testExplosion = false;

            if (failureController != null &&
                !explosionTriggered)
            {
                failureController.ForceFailureForTest();
            }
        }

        // Skenario otomatis setelah kerusakan aktif.
        if (!explosionTriggered &&
            failureController != null &&
            failureController.ControlLocked)
        {
            StartSequence();
        }
    }

    // Dipertahankan untuk kompatibilitas script lama.
    // Tabrakan tidak lagi memicu ledakan.
    public void EvaluateImpact(Collision collision)
    {
    }

    public void TriggerExplosion()
    {
        if (failureController != null &&
            failureController.ControlLocked)
        {
            StartSequence();
        }
    }

    public void TriggerCollisionExplosion(Vector3 impactPoint)
    {
        if (explosionTriggered || hasExploded || !isActiveAndEnabled)
            return;

        explosionTriggered = true;
        hasExploded = true;
        StopEngineAudio();

        if (crashImpactAudio != null &&
            crashImpactAudio.clip != null &&
            crashImpactAudio.isActiveAndEnabled)
        {
            crashImpactAudio.transform.position = impactPoint;
            crashImpactAudio.Play();
        }

        sequence = StartCoroutine(CollisionExplosionSequence(impactPoint));
    }

    private IEnumerator CollisionExplosionSequence(Vector3 impactPoint)
    {
        if (collisionExplosionDelay > 0f)
            yield return new WaitForSeconds(collisionExplosionDelay);

        PlayEffectAt(explosionFire, impactPoint);
        PlayEffectAt(explosionSmoke, impactPoint);

        if (explosionAudio != null)
            explosionAudio.transform.position = impactPoint;
        PlayAudio(explosionAudio);

        if (burningDelay > 0f)
            yield return new WaitForSeconds(burningDelay);

        isBurning = true;
        PlayEffectAt(continuousFire, impactPoint);

        if (burningFireAudio != null)
            burningFireAudio.transform.position = impactPoint;
        PlayAudio(burningFireAudio);

        sequence = null;
    }

    private void StartSequence()
    {
        if (explosionTriggered ||
            carRigidbody == null ||
            !isActiveAndEnabled)
        {
            return;
        }

        explosionTriggered = true;

        sequence = StartCoroutine(
            ExplosionSequence()
        );
    }

    private bool IsStationary()
    {
        return carRigidbody != null &&
               failureController != null &&
               failureController.VehicleGrounded &&

               carRigidbody.linearVelocity.magnitude <=
               Mathf.Max(0.01f, stopSpeedThreshold) &&

               carRigidbody.angularVelocity.magnitude <=
               Mathf.Max(0.01f, stopAngularThreshold);
    }

    private IEnumerator ExplosionSequence()
    {
        WaitForFixedUpdate waitForPhysics =
            new WaitForFixedUpdate();

        waitingForCarStop = true;
        carHasStopped = false;

        stoppedTimer = 0f;
        smokeTimer = 0f;

        bool smokeStarted = false;

        while (true)
        {
            yield return waitForPhysics;

            // Batalkan apabila kerusakan tidak valid.
            if (carRigidbody == null ||
                failureController == null ||
                !failureController.ControlLocked)
            {
                StopRadiatorSmoke();

                waitingForCarStop = false;
                carHasStopped = false;
                explosionTriggered = false;

                sequence = null;

                yield break;
            }

            // Pastikan kendaraan benar-benar berhenti.
            if (!IsStationary())
            {
                stoppedTimer = 0f;
                smokeTimer = 0f;

                waitingForCarStop = true;
                carHasStopped = false;

                // Jika kendaraan bergerak kembali,
                // hentikan asap dan ulangi konfirmasi.
                if (smokeStarted)
                {
                    StopRadiatorSmoke();
                    smokeStarted = false;
                }

                continue;
            }

            stoppedTimer += Time.fixedDeltaTime;

            if (stoppedTimer <
                Mathf.Max(0f, stopConfirmationDuration))
            {
                continue;
            }

            // Kendaraan sudah berhenti.
            waitingForCarStop = false;
            carHasStopped = true;

            // Mulai asap radiator.
            if (!smokeStarted)
            {
                StartRadiatorSmoke();

                smokeStarted = true;
                smokeTimer = 0f;

                continue;
            }

            // Durasi asap sebelum ledakan.
            smokeTimer += Time.fixedDeltaTime;

            if (smokeTimer >=
                Mathf.Max(0f, smokeDurationBeforeExplosion))
            {
                break;
            }
        }

        // Hentikan asap radiator.
        StopRadiatorSmoke();

        // Status kendaraan meledak.
        hasExploded = true;

        // Matikan seluruh audio mesin.
        StopEngineAudio();

        // Jalankan efek ledakan.
        PlayEffect(explosionFire);
        PlayEffect(explosionSmoke);
        PlayAudio(explosionAudio);

        Debug.Log(
            "Mobil meledak. Audio mesin dihentikan."
        );

        // Tunggu sebelum api berkelanjutan muncul.
        yield return new WaitForSeconds(
            Mathf.Max(0f, burningDelay)
        );

        isBurning = true;

        PlayEffect(continuousFire);
        PlayAudio(burningFireAudio);

        sequence = null;
    }

    private void StopEngineAudio()
    {
        if (engineAudioSources == null ||
            engineAudioSources.Length == 0)
        {
            return;
        }

        bool foundEngineSource = false;

        foreach (AudioSource source in engineAudioSources)
        {
            if (source == null)
                continue;

            // Lindungi audio ledakan dan api agar
            // tidak ikut mati jika salah dimasukkan.
            if (source == explosionAudio ||
                source == burningFireAudio ||
                source == crashImpactAudio)
            {
                continue;
            }

            foundEngineSource = true;

            if (source.isPlaying)
            {
                source.Stop();
            }

            source.mute = true;
        }

        engineAudioStopped = foundEngineSource;
    }

    private void StartRadiatorSmoke()
    {
        radiatorSmokeStopped = false;

        if (radiatorSmokeController != null &&
            radiatorSmokeController.isActiveAndEnabled &&
            radiatorSmokeController.smokeEffect != null)
        {
            radiatorSmokeController.StartSmoke();
        }
        else
        {
            PlayEffect(radiatorSmoke);
        }
    }

    private void StopRadiatorSmoke()
    {
        if (radiatorSmokeController != null)
        {
            radiatorSmokeController.StopSmoke();
        }

        StopEffect(radiatorSmoke);

        radiatorSmokeStopped = true;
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
        if (source != null &&
            source.clip != null &&
            source.isActiveAndEnabled)
        {
            source.Play();
        }
    }

    private void PlayEffect(ParticleSystem effect)
    {
        if (effect == null)
            return;

        effect.gameObject.SetActive(true);

        effect.Play(true);
    }

    private void PlayEffectAt(ParticleSystem effect, Vector3 position)
    {
        if (effect == null)
            return;

        effect.transform.position = position;
        ParticleSystem.MainModule main = effect.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        PlayEffect(effect);
    }

    private void StopEffect(ParticleSystem effect)
    {
        if (effect == null)
            return;

        effect.Stop(
            true,
            ParticleSystemStopBehavior.StopEmittingAndClear
        );
    }

    void OnDisable()
    {
        if (sequence != null)
        {
            StopCoroutine(sequence);

            sequence = null;
        }

        if (!hasExploded)
        {
            StopRadiatorSmoke();

            explosionTriggered = false;
            waitingForCarStop = false;
            carHasStopped = false;
        }
    }
}
