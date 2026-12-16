using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;

/// <summary>
/// Disables XR Interaction Simulator components during player builds so real VR headsets
/// (such as Meta Quest 2) are not overridden or removed by SimulatedDeviceLifecycleManager.
/// Keeps Editor Play Mode simulation untouched.
/// </summary>
public class XRBuildSceneProcessor : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (!BuildPipeline.isBuildingPlayer)
            return;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (XRInteractionSimulator sim in root.GetComponentsInChildren<XRInteractionSimulator>(true))
            {
                sim.enabled = false;
                sim.gameObject.SetActive(false);
            }

            foreach (SimulatedDeviceLifecycleManager mgr in root.GetComponentsInChildren<SimulatedDeviceLifecycleManager>(true))
            {
                mgr.enabled = false;
            }

            foreach (SimulatedHandPlaybackManager playback in root.GetComponentsInChildren<SimulatedHandPlaybackManager>(true))
            {
                playback.enabled = false;
            }

            foreach (StartInHandsMode handsMode in root.GetComponentsInChildren<StartInHandsMode>(true))
            {
                handsMode.enabled = false;
            }

            foreach (XRSimulatorController controller in root.GetComponentsInChildren<XRSimulatorController>(true))
            {
                controller.enabled = false;
            }
        }
    }
}
