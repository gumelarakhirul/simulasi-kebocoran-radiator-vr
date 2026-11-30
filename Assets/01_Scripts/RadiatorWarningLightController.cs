
using UnityEngine;

public class RadiatorWarningLightController : MonoBehaviour
{
    [Header("Referensi Sistem")]
    public RadiatorTemperatureNeedle radiatorTemperature;
    public Renderer warningRenderer;

    [Header("Pengaturan Temperatur")]
    public float warningTemperature = 100f;

    [Header("Pengaturan Kedipan")]
    public bool enableBlink = true;
    public float blinkInterval = 0.3f;

    [Header("Pengujian")]
    public bool testWarningLight = false;

    [Header("Status Indikator")]
    [SerializeField] private float currentTemperature;
    [SerializeField] private bool warningActive;
    [SerializeField] private bool overheatActive;
    [SerializeField] private bool lightActive;

    private float blinkTimer;

    public bool IsWarningActive => warningActive;
    public bool IsOverheatActive => overheatActive;

    void Awake()
    {
        if (warningRenderer == null)
        {
            warningRenderer = GetComponent<Renderer>();
        }

        blinkTimer = 0f;

        SetLight(false);
    }

    void Update()
    {
        if (radiatorTemperature != null)
        {
            currentTemperature =
                radiatorTemperature.CurrentTemperature;
        }

        if (testWarningLight)
        {
            warningActive = false;
            overheatActive = false;
            blinkTimer = 0f;

            SetLight(true);
            return;
        }

        if (radiatorTemperature == null)
        {
            ResetWarning();
            return;
        }

        if (!radiatorTemperature.IsEngineRunning)
        {
            ResetWarning();
            return;
        }

        bool wasWarning = warningActive;

        overheatActive =
            radiatorTemperature.IsOverheat;

        warningActive =
            !overheatActive &&
            currentTemperature >= warningTemperature;

        if (overheatActive)
        {
            blinkTimer = 0f;

            SetLight(true);
            return;
        }

        if (warningActive)
        {
            if (!wasWarning)
            {
                blinkTimer = 0f;

                SetLight(true);
            }

            if (enableBlink)
            {
                UpdateBlink();
            }
            else
            {
                SetLight(true);
            }

            return;
        }

        ResetWarning();
    }

    private void UpdateBlink()
    {
        blinkTimer += Time.deltaTime;

        if (blinkTimer >=
            Mathf.Max(0.01f, blinkInterval))
        {
            blinkTimer = 0f;

            SetLight(!lightActive);
        }
    }

    private void SetLight(bool active)
    {
        lightActive = active;

        if (warningRenderer != null)
        {
            warningRenderer.enabled = active;
        }
    }

    private void ResetWarning()
    {
        warningActive = false;
        overheatActive = false;
        blinkTimer = 0f;

        SetLight(false);
    }

    void OnDisable()
    {
        ResetWarning();
    }
}
