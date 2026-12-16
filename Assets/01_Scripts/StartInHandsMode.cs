
using System.Collections;
using System.Reflection;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

[RequireComponent(typeof(XRInteractionSimulator))]
public class StartInHandsMode : MonoBehaviour
{
    [Header("Pengaturan")]
    public float retryInterval = 0.3f;
    public int maxAttempts = 15;

    private IEnumerator Start()
    {
        if (!Application.isEditor)
        {
            enabled = false;
            yield break;
        }

        XRInteractionSimulator simulator =
            GetComponent<XRInteractionSimulator>();

        // Tunggu simulator melakukan inisialisasi
        yield return new WaitForSecondsRealtime(0.5f);

        SimulatedDeviceLifecycleManager manager =
            simulator.deviceLifecycleManager;

        if (manager == null)
        {
            manager =
                GetComponent<SimulatedDeviceLifecycleManager>();
        }

        if (manager == null)
        {
            Debug.LogError(
                "[HandsMode] Device Lifecycle Manager tidak ditemukan!"
            );
            yield break;
        }

        // Metode internal untuk mengganti mode perangkat
        MethodInfo switchMethod =
            typeof(SimulatedDeviceLifecycleManager).GetMethod(
                "SwitchDeviceMode",
                BindingFlags.Instance |
                BindingFlags.Public |
                BindingFlags.NonPublic
            );

        if (switchMethod == null)
        {
            Debug.LogError(
                "[HandsMode] SwitchDeviceMode tidak ditemukan!"
            );
            yield break;
        }

        for (int i = 0; i < maxAttempts; i++)
        {
            if (manager.deviceMode ==
                SimulatedDeviceLifecycleManager.DeviceMode.Hand)
            {
                Debug.Log(
                    "[HandsMode] BERHASIL! Mode tangan aktif."
                );
                yield break;
            }

            // Minta simulator beralih ke mode tangan
            try
            {
                switchMethod.Invoke(manager, null);
            }
            catch (System.Exception e)
            {
                Debug.LogError(
                    "[HandsMode] Gagal mengubah mode: " + e.Message
                );
                yield break;
            }

            yield return new WaitForSecondsRealtime(
                Mathf.Max(0.1f, retryInterval)
            );
        }

        Debug.LogError(
            "[HandsMode] GAGAL: Simulator masih dalam mode Controller. " +
            "Periksa XR Input Modality Manager pada XR Origin."
        );
    }
}
