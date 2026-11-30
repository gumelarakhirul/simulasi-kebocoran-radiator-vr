using System;
using UnityEngine;

public class VehicleDashboard : MonoBehaviour
{
    [Serializable]
    private class Gauge
    {
        public Transform needle;
        public float minimumValue;
        public float maximumValue = 200f;
        public float minimumAngle;
        public float maximumAngle = -210f;
        [Min(0f)] public float response = 8f;

        private Quaternion restRotation;
        private float displayedValue;

        public void Initialize()
        {
            if (needle == null)
                return;

            restRotation = needle.localRotation;
            displayedValue = minimumValue;
            SetRotation();
        }

        public void UpdateNeedle(float value, float deltaTime)
        {
            if (needle == null)
                return;

            float target = Mathf.Clamp(value, minimumValue, maximumValue);
            float blend = response > 0f ? 1f - Mathf.Exp(-response * deltaTime) : 1f;
            displayedValue = Mathf.Lerp(displayedValue, target, blend);
            if (Mathf.Abs(displayedValue - target) < 0.001f * Mathf.Max(1f, maximumValue - minimumValue))
                displayedValue = target;

            SetRotation();
        }

        private void SetRotation()
        {
            float progress = Mathf.InverseLerp(minimumValue, maximumValue, displayedValue);
            float angle = Mathf.Lerp(minimumAngle, maximumAngle, progress);
            needle.localRotation = restRotation * Quaternion.AngleAxis(angle, Vector3.forward);
        }
    }

    [SerializeField] private CarMovementController movement;
    [SerializeField] private CarTransmissionController transmission;
    [SerializeField] private Gauge speedometer = new Gauge();
    [SerializeField] private Gauge tachometer = new Gauge { maximumValue = 6000f };

    private void Awake()
    {
        speedometer.Initialize();
        tachometer.Initialize();
    }

    private void LateUpdate()
    {
        float speedKmh = movement != null
            ? Mathf.Abs(movement.CurrentSpeedMetersPerSecond) * 3.6f
            : 0f;
        float engineRpm = transmission != null ? transmission.EngineRPM : 0f;

        speedometer.UpdateNeedle(speedKmh, Time.deltaTime);
        tachometer.UpdateNeedle(engineRpm, Time.deltaTime);
    }
}
