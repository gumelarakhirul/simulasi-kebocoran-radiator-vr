
using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenuSceneController : MonoBehaviour
{
    [Header("Nama Scene Simulasi")]
    public string radiatorScene = "RadiatorSimulation";

    private bool isLoading = false;

    public void OpenRadiator()
    {
        LoadScene(radiatorScene);
    }

    public void LoadScene(string sceneName)
    {
        if (isLoading)
            return;

        if (string.IsNullOrWhiteSpace(sceneName))
        {
            Debug.LogError("Nama scene belum diisi!");
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(sceneName))
        {
            Debug.LogError(
                "Scene " + sceneName +
                " belum terdaftar di Build Profiles!"
            );

            return;
        }

        isLoading = true;

        Time.timeScale = 1f;

        Debug.Log("Membuka scene: " + sceneName);

        SceneManager.LoadSceneAsync(
            sceneName,
            LoadSceneMode.Single
        );
    }
}
