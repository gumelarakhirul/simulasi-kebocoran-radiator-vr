using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Automatic waking-up intro for the living-room scene.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class WakeUpCameraIntro : MonoBehaviour
{
    [Min(0.1f)] public float duration = 8f;
    [Range(0f, 80f)] public float lookDownAngle = 32f;
    [Range(0f, 80f)] public float lookSideAngle = 25f;

    private Quaternion originalRotation;
    private GameObject overlay;
    private Image darkness;
    private float elapsed;
    private bool playing;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AttachOnPlay()
    {
        Attach(SceneManager.GetActiveScene());
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single)
            Attach(scene);
    }

    public static void Attach(Scene scene)
    {
        if (scene.name != RadiatorModuleFlow.IntroScene) return;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Camera camera in root.GetComponentsInChildren<Camera>(false))
            {
                if (!camera.CompareTag("MainCamera")) continue;
                if (camera.GetComponent<WakeUpCameraIntro>() == null)
                    camera.gameObject.AddComponent<WakeUpCameraIntro>();
                if (!camera.TryGetComponent<SequenceDialogue>(out _))
                    camera.gameObject.AddComponent<SequenceDialogue>();
                return;
            }
        }
    }

    private void OnEnable()
    {
        originalRotation = transform.localRotation;
        elapsed = 0f;
        playing = true;
        overlay = new GameObject("Wake Up - Black Overlay", typeof(RectTransform), typeof(Canvas));
        SceneManager.MoveGameObjectToScene(overlay, gameObject.scene);
        Canvas canvas = overlay.GetComponent<Canvas>();
        RadiatorFadeIn.BindCanvas(canvas, GetComponent<Camera>());
        canvas.sortingOrder = 32767;

        GameObject panel = new GameObject("Blink", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panel.transform.SetParent(overlay.transform, false);
        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        darkness = panel.GetComponent<Image>();
        darkness.raycastTarget = false;
        darkness.color = Color.black;
        ApplyPose(0f);
    }

    private void LateUpdate()
    {
        if (!playing) return;
        elapsed += Time.deltaTime;
        float t = Mathf.Clamp01(elapsed / Mathf.Max(0.1f, duration)) * 8f;
        ApplyPose(t);

        // Closed -> open -> closed -> open: two gentle opening cycles.
        float alpha;
        if (t < 0.35f) alpha = 1f;
        else if (t < 1.1f) alpha = 1f - Ease(0.35f, 1.1f, t);
        else if (t < 1.4f) alpha = 0f;
        else if (t < 1.65f) alpha = Ease(1.4f, 1.65f, t);
        else if (t < 1.85f) alpha = 1f;
        else alpha = 1f - Ease(1.85f, 2.65f, t);
        darkness.color = new Color(0f, 0f, 0f, alpha);

        if (t >= 8f)
        {
            playing = false;
            transform.localRotation = originalRotation;
            Destroy(overlay);
        }
    }

    private void ApplyPose(float t)
    {
        float pitch = lookDownAngle * (1f - Ease(0.65f, 3.3f, t));
        float yaw;
        if (t < 3.5f) yaw = 0f;
        else if (t < 4.55f) yaw = lookSideAngle * Ease(3.5f, 4.55f, t);
        else if (t < 4.95f) yaw = lookSideAngle;
        else if (t < 6.25f) yaw = Mathf.Lerp(lookSideAngle, -lookSideAngle, Ease(4.95f, 6.25f, t));
        else if (t < 6.65f) yaw = -lookSideAngle;
        else yaw = -lookSideAngle * (1f - Ease(6.65f, 8f, t));
        transform.localRotation = originalRotation * Quaternion.Euler(pitch, yaw, 0f);
    }

    private static float Ease(float start, float end, float value)
    {
        return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, value));
    }

    private void OnDisable()
    {
        playing = false;
        transform.localRotation = originalRotation;
        if (overlay != null) Destroy(overlay);
    }
}
