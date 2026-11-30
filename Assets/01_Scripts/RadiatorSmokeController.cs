
using UnityEngine;

public class RadiatorSmokeController : MonoBehaviour
{
    [Header("Referensi")]
    public RadiatorTemperatureNeedle radiatorTemperature;
    public ParticleSystem smokeEffect;

    [Header("Status Simulasi")]
    [SerializeField] private float currentTemperature;
    [SerializeField] private float temperatureProgress;
    [SerializeField] private bool isOverheat;
    [SerializeField] private bool smokeActive;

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

            smokeEffect.Stop(
                true,
                ParticleSystemStopBehavior
                .StopEmittingAndClear
            );
        }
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

        if (isOverheat)
        {
            if (!smokeEffect.isPlaying)
            {
                smokeEffect.Play(true);
            }

            smokeActive = smokeEffect.isEmitting;
        }
        else
        {
            if (smokeEffect.isEmitting)
            {
                smokeEffect.Stop(
                    true,
                    ParticleSystemStopBehavior
                    .StopEmitting
                );
            }

            smokeActive = false;
        }
    }
}
