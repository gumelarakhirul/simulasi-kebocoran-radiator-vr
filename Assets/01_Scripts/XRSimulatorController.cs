
using UnityEngine;

public class XRSimulatorController : MonoBehaviour
{
    [Header("Referensi Mesin")]
    public CarIgnitionController carEngine;

    [Header("XR Interaction Simulator")]
    public Behaviour xrSimulator;

    private void Awake()
    {
        if (!Application.isEditor)
        {
            enabled = false;
        }
    }

    private void LateUpdate()
    {
        if (!Application.isEditor || carEngine == null || xrSimulator == null)
            return;

        bool shouldBeActive = !carEngine.IsEngineRunning;

        if (xrSimulator.enabled != shouldBeActive)
        {
            xrSimulator.enabled = shouldBeActive;

            Debug.Log(
                shouldBeActive
                ? "[XR] Simulator diaktifkan."
                : "[XR] Simulator dinonaktifkan."
            );
        }
    }
}
