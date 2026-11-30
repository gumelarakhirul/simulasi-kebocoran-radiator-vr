using System;
using TMPro;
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
    [SerializeField] private TMP_Text speedHud;
    [SerializeField] private TMP_Text gearHud;
    [SerializeField] private TMP_Text rpmHud;
    [SerializeField] private RectTransform rpmFill;
    [SerializeField] private RectTransform hudPanel;
    [SerializeField] private Camera hudCamera;
    [SerializeField] private Vector2 hudViewportMargin = new Vector2(0.035f, 0.025f);
    [SerializeField, Min(0.1f)] private float hudDepth = 0.30f;

    private int lastHudSpeed = -1;
    private string lastHudGear;
    private int lastHudRpm = -1;
    private float lastHudAspect;
    private readonly Vector3[] hudCorners = new Vector3[4];

    private static readonly Color32 ActiveColor = new Color32(106, 237, 198, 255);
    private static readonly Color32 AttentionColor = new Color32(255, 195, 106, 255);
    private static readonly Color32 NeutralColor = new Color32(166, 194, 204, 255);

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
        UpdateHudPosition();

        int roundedSpeed = Mathf.RoundToInt(speedKmh);
        if (speedHud != null && roundedSpeed != lastHudSpeed)
        {
            speedHud.SetText("{0} <size=45%><color=#A6C2CC>km/h</color></size>", roundedSpeed);
            lastHudSpeed = roundedSpeed;
        }

        string gear = transmission != null ? transmission.GearLabel : "N";
        if (gearHud != null && gear != lastHudGear)
        {
            gearHud.text = gear;
            gearHud.color = gear == "N" ? NeutralColor : gear == "R" ? AttentionColor : ActiveColor;
            lastHudGear = gear;
        }

        int roundedRpm = Mathf.RoundToInt(engineRpm);
        if (rpmHud != null && roundedRpm != lastHudRpm)
        {
            rpmHud.SetText("{0}", roundedRpm);
            lastHudRpm = roundedRpm;
        }

        if (rpmFill != null)
        {
            float rpmLimit = transmission != null ? transmission.maxEngineRPM : 0f;
            rpmFill.localScale = new Vector3(Mathf.InverseLerp(0f, rpmLimit, engineRpm), 1f, 1f);
        }

    }

    private void UpdateHudPosition()
    {
        if (hudPanel == null || hudCamera == null || Mathf.Approximately(lastHudAspect, hudCamera.aspect))
            return;

        lastHudAspect = hudCamera.aspect;
        hudPanel.GetWorldCorners(hudCorners);
        Vector3 bottomLeft = hudCamera.ViewportToWorldPoint(
            new Vector3(hudViewportMargin.x, hudViewportMargin.y, hudDepth));
        hudPanel.position += bottomLeft - hudCorners[0];
    }
}
