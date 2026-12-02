using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR;
using Unity.XR.CoreUtils;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;

[RequireComponent(typeof(Canvas))]
public sealed class RadiatorMenuPresentation : MonoBehaviour
{
    private Scene menuScene;
    private Scene houseScene;
    private Camera houseCamera;
    private Canvas panel;
    private readonly System.Collections.Generic.List<GameObject> actors = new();

    private IEnumerator Start()
    {
        menuScene = gameObject.scene;
        panel = GetComponent<Canvas>();
        panel.enabled = false;
        foreach (GameObject root in menuScene.GetRootGameObjects())
        {
            if (root.name == "london_city" || root.TryGetComponent<Light>(out _))
                root.SetActive(false);
        }

        XROrigin origin = null;
        foreach (GameObject root in menuScene.GetRootGameObjects())
        {
            if (root.TryGetComponent(out origin))
                break;
        }
        if (origin == null || origin.Camera == null)
            yield break;
        Camera menuCamera = origin.Camera;
        // The cinematic room has no locomotion floor. Keep the menu rig at its spawn height.
        foreach (GravityProvider gravity in origin.GetComponentsInChildren<GravityProvider>(true))
            gravity.enabled = false;

        yield return SceneManager.LoadSceneAsync(RadiatorModuleFlow.IntroScene, LoadSceneMode.Additive);
        houseScene = SceneManager.GetSceneByName(RadiatorModuleFlow.IntroScene);
        foreach (GameObject root in houseScene.GetRootGameObjects())
        {
            if (root.CompareTag("MainCamera") && root.TryGetComponent(out Camera camera))
                houseCamera = camera;
            else if (root.name == "npc_csl_00_character_01f_02" || root.name == "npc_csl_00_character_01m_01")
            {
                actors.Add(root);
                root.SetActive(false);
            }
        }
        if (houseCamera == null)
            yield break;

        SceneManager.SetActiveScene(houseScene);

        Transform rig = origin.transform;
        Vector3 viewForward = Vector3.ProjectOnPlane(houseCamera.transform.forward, Vector3.up).normalized;
        Quaternion yaw = Quaternion.LookRotation(viewForward);
        rig.localScale = Vector3.one * 4f;
        rig.rotation = yaw * Quaternion.Inverse(Quaternion.LookRotation(
            Vector3.ProjectOnPlane(menuCamera.transform.forward, Vector3.up).normalized)) * rig.rotation;
        houseCamera.gameObject.SetActive(false);
#if UNITY_EDITOR
        if (!XRSettings.isDeviceActive)
            EnableEditorSimulator();
#endif
        // Let simulated devices and the rig's tracking offset initialize before placing the camera.
        yield return null;
        yield return null;
        rig.position += houseCamera.transform.position - menuCamera.transform.position;

        const float panelDistance = 2.5f;
        const float panelWidth = 2.2f;
        var rect = (RectTransform)panel.transform;
        rect.SetPositionAndRotation(houseCamera.transform.position + viewForward * panelDistance, yaw);
        rect.localScale = Vector3.one * (panelWidth / rect.rect.width);
        panel.worldCamera = menuCamera;
        if (!TryGetComponent<GraphicRaycaster>(out _))
            gameObject.AddComponent<GraphicRaycaster>();
        panel.enabled = true;
    }

#if UNITY_EDITOR
    private void EnableEditorSimulator()
    {
        foreach (GameObject root in menuScene.GetRootGameObjects())
        {
            if (root.name != "XR Interaction Simulator")
                continue;

            // The sample HUD has missing references in this scene. It is independent of XR input.
            foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (behaviour != null && behaviour.GetType().Name == "XRInteractionSimulatorInputFeedbackUI")
                    behaviour.gameObject.SetActive(false);

            root.SetActive(true);
            return;
        }
    }
#endif

    public bool TryBeginIntro()
    {
        if (houseCamera == null)
            return false;

        foreach (GameObject root in menuScene.GetRootGameObjects())
            root.SetActive(false);

        houseCamera.gameObject.SetActive(true);
        foreach (GameObject actor in actors)
            actor.SetActive(true);
        WakeUpCameraIntro.Attach(houseScene);
        WomanApproachIntro.Attach(houseScene);
        SceneManager.UnloadSceneAsync(menuScene);
        return true;
    }
}
