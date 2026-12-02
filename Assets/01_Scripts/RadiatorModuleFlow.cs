using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public sealed class RadiatorModuleFlow : MonoBehaviour
{
    public const string IntroScene = "RadiatorIntro";
    private const string VehicleScene = "RadiatorSimulation";
    private static bool leavingIntro;
    private bool openingIntro;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetTransition()
    {
        leavingIntro = false;
    }

    public void OpenIntro()
    {
        if (openingIntro)
            return;

        openingIntro = true;
        leavingIntro = false;
        GetComponent<Button>().interactable = false;
        var menu = GetComponentInParent<RadiatorMenuPresentation>();
        if (menu == null || !menu.TryBeginIntro())
            SceneManager.LoadSceneAsync(IntroScene, LoadSceneMode.Single);
    }

    public static void FinishIntro()
    {
        if (leavingIntro || SceneManager.GetActiveScene().name != IntroScene)
            return;

        leavingIntro = true;
        var overlay = new GameObject("Radiator Scene Transition", typeof(RectTransform), typeof(Canvas));
        DontDestroyOnLoad(overlay);
        var canvas = overlay.GetComponent<Canvas>();
        canvas.sortingOrder = short.MaxValue;
        var panel = new GameObject("Fade", typeof(RectTransform), typeof(Image));
        var rect = panel.GetComponent<RectTransform>();
        rect.SetParent(overlay.transform, false);
        rect.anchorMax = Vector2.one;
        rect.anchorMin = Vector2.zero;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        var image = panel.GetComponent<Image>();
        image.color = Color.black;
        image.raycastTarget = false;
        overlay.AddComponent<RadiatorFadeIn>().Begin(canvas, image, VehicleScene);
    }
}
