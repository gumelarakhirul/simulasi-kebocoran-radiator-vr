using UnityEditor;
using UnityEditor.SceneManagement;

[InitializeOnLoad]
internal static class RadiatorPlayModeStart
{
    private const string MenuPath = "Assets/00_Scenes/MainMenu.unity";

    static RadiatorPlayModeStart()
    {
        EditorApplication.delayCall += SetDefaultStartScene;
    }

    private static void SetDefaultStartScene()
    {
        if (EditorSceneManager.playModeStartScene == null)
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MenuPath);
    }
}
