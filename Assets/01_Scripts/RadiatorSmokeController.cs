
using UnityEngine;

public class RadiatorSmokeController : MonoBehaviour
{
    [Header("Referensi")]
    public RadiatorTemperatureNeedle radiatorTemperature;
    public ParticleSystem smokeEffect;

    [SerializeField] private CarMovementController movement;
    [SerializeField, Min(0f)] private float smokeRampDuration = 4f;
    [SerializeField, Min(0.1f)] private float minimumSmokeSpeedKmh = 40f;
    [SerializeField, Range(0f, 1f)] private float initialEmissionFraction = 0.1f;

    [Header("Status Simulasi")]
    [SerializeField] private float currentTemperature;
    [SerializeField] private float temperatureProgress;
    [SerializeField] private bool isOverheat;
    [SerializeField] private bool smokeActive;

    private float smokeAge;
    private float fullEmissionRate;

    void Start()
    {
        smokeActive = false;

        if (smokeEffect != null)
        {
            var main = smokeEffect.main;

            main.loop = true;
            main.playOnAwake = false;

            main.simulationSpace =
                ParticleSystemSimulationSpace.Local;

            main.cullingMode =
                ParticleSystemCullingMode.AlwaysSimulate;

            main.startDelay = 0f;

            fullEmissionRate = smokeEffect.emission.rateOverTimeMultiplier;
            smokeEffect.Stop(
                true,
                ParticleSystemStopBehavior
                .StopEmittingAndClear
            );
        }
    }

    void FixedUpdate()
    {
        if (smokeActive || smokeEffect == null || movement == null ||
            radiatorTemperature == null || !radiatorTemperature.IsEngineRunning ||
            movement.transmission == null || movement.failureController == null ||
            movement.transmission.CurrentGear != movement.failureController.TriggerGear ||
            movement.CurrentSpeedKmh < minimumSmokeSpeedKmh)
            return;

        smokeActive = true;
        SetEmission(smokeRampDuration > 0f ? initialEmissionFraction : 1f);
        smokeEffect.Play(true);
    }

    void LateUpdate()
    {
        if (radiatorTemperature == null ||
            smokeEffect == null)
            return;

        currentTemperature =
            radiatorTemperature.CurrentTemperature;

        temperatureProgress =
            radiatorTemperature.TemperatureProgress;

        isOverheat =
            radiatorTemperature.IsOverheat;

        if (!smokeActive || smokeAge >= smokeRampDuration)
            return;

        smokeAge += Time.deltaTime;
        float progress = Mathf.Clamp01(smokeAge / smokeRampDuration);
        SetEmission(Mathf.Lerp(initialEmissionFraction, 1f, progress));
    }

    private void SetEmission(float fraction)
    {
        var emission = smokeEffect.emission;
        emission.rateOverTimeMultiplier = fullEmissionRate * fraction;
    }
}
