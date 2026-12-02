using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR;

public sealed class RadiatorFadeIn : MonoBehaviour
{
    private const float FadeSeconds = 0.65f;

    public void Begin(Canvas canvas, Image image, string destination)
    {
        StartCoroutine(LoadAndReveal(canvas, image, destination));
    }

    public static void BindCanvas(Canvas canvas, Camera camera)
    {
        bool useXrCamera = XRSettings.isDeviceActive && camera != null;
        canvas.renderMode = useXrCamera ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
        canvas.worldCamera = useXrCamera ? camera : null;
        if (useXrCamera)
            canvas.planeDistance = camera.nearClipPlane + 0.05f;
    }

    private IEnumerator LoadAndReveal(Canvas canvas, Image image, string destination)
    {
        BindCanvas(canvas, Camera.main);
        yield return SceneManager.LoadSceneAsync(destination, LoadSceneMode.Single);
        BindCanvas(canvas, Camera.main);
        for (float elapsed = 0f; elapsed < FadeSeconds; elapsed += Time.unscaledDeltaTime)
        {
            image.color = new Color(0f, 0f, 0f, 1f - Mathf.SmoothStep(0f, 1f, elapsed / FadeSeconds));
            yield return null;
        }

        Destroy(gameObject);
    }
}
