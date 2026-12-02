using UnityEngine;

public class RadiatorSmokeController : MonoBehaviour
{
    [Header("Referensi")]
    public RadiatorTemperatureNeedle radiatorTemperature;
    public ParticleSystem smokeEffect;
    [SerializeField, Min(0f)] private float smokeRampDuration = 4f;
    [SerializeField, Range(0f, 1f)] private float initialEmissionFraction = 0.1f;

    [Header("Status Simulasi")]
    [SerializeField] private float currentTemperature;
    [SerializeField] private float temperatureProgress;
    [SerializeField] private bool isOverheat;
    [SerializeField] private bool smokeActive;

    private float smokeAge;
    private float fullEmissionRate;
    private bool initialized;
    public bool SmokeActive => smokeActive;

    void Awake()
    {
        InitializeSmoke();
    }

    private bool InitializeSmoke()
    {
        if (initialized)
            return smokeEffect != null;
        if (smokeEffect == null)
            return false;

        var main = smokeEffect.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.startDelay = 0f;
        fullEmissionRate = smokeEffect.emission.rateOverTimeMultiplier;
        smokeEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        smokeActive = false;
        initialized = true;
        return true;
    }

    // Hanya dipanggil oleh CarExplosionController setelah mobil berhenti.
    public void StartSmoke()
    {
        if (!InitializeSmoke() || smokeActive)
            return;
        smokeEffect.gameObject.SetActive(true);
        smokeAge = 0f;
        smokeActive = true;
        SetEmission(smokeRampDuration > 0f ? initialEmissionFraction : 1f);
        smokeEffect.Play(true);
    }

    public void StopSmoke()
    {
        smokeActive = false;
        smokeAge = 0f;
        if (smokeEffect != null)
            smokeEffect.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    void LateUpdate()
    {
        if (radiatorTemperature != null)
        {
            currentTemperature = radiatorTemperature.CurrentTemperature;
            temperatureProgress = radiatorTemperature.TemperatureProgress;
            isOverheat = radiatorTemperature.IsOverheat;
        }

        if (!smokeActive || smokeEffect == null)
            return;
        smokeAge += Time.deltaTime;
        float progress = smokeRampDuration <= 0f ? 1f :
            Mathf.Clamp01(smokeAge / smokeRampDuration);
        SetEmission(Mathf.Lerp(initialEmissionFraction, 1f, progress));
    }

    private void SetEmission(float fraction)
    {
        var emission = smokeEffect.emission;
        emission.rateOverTimeMultiplier = fullEmissionRate * fraction;
    }

    void OnDisable()
    {
        StopSmoke();
    }
}
