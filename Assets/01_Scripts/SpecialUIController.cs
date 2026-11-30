
using UnityEngine;

public class SpecialUIController : MonoBehaviour
{
    [Header("Referensi Mobil")]
    public CarIgnitionController carEngine;
    public CarMovementController carMovement;

    [Header("Panel Special UI")]
    public GameObject panelStartEngine;
    public GameObject panelStartingEngine;
    public GameObject panelCheckIndicator;
    public GameObject panelStartDriving;

    [Header("Pengaturan Waktu")]
    public float indicatorDuration = 4f;
    public float drivingInstructionDuration = 3f;
    public float minimumDrivingSpeed = 5f;

    [Header("Status UI")]
    [SerializeField] private int currentStep;
    [SerializeField] private float stepTimer;
    [SerializeField] private bool tutorialCompleted;
    [SerializeField] private string activePanel;

    void Start()
    {
        currentStep = 0;
        stepTimer = 0f;
        tutorialCompleted = false;

        ShowPanel(panelStartEngine);
    }

    void Update()
    {
        if (carEngine == null || tutorialCompleted)
            return;

        switch (currentStep)
        {
            case 0:

                if (carEngine.IsEngineRunning)
                {
                    ChangeStep(
                        2,
                        panelCheckIndicator
                    );
                }
                else if (carEngine.IsStarting)
                {
                    ChangeStep(
                        1,
                        panelStartingEngine
                    );
                }

                break;

            case 1:

                if (carEngine.IsEngineRunning)
                {
                    ChangeStep(
                        2,
                        panelCheckIndicator
                    );
                }
                else if (!carEngine.IsStarting)
                {
                    ChangeStep(
                        0,
                        panelStartEngine
                    );
                }

                break;

            case 2:

                stepTimer += Time.deltaTime;

                if (stepTimer >= indicatorDuration)
                {
                    ChangeStep(
                        3,
                        panelStartDriving
                    );
                }

                break;

            case 3:

                if (carMovement != null &&
                    Mathf.Abs(
                        carMovement.CurrentSpeedKmh
                    ) >= minimumDrivingSpeed)
                {
                    stepTimer += Time.deltaTime;
                }
                else
                {
                    stepTimer = 0f;
                }

                if (stepTimer >= drivingInstructionDuration)
                {
                    currentStep = 4;
                    stepTimer = 0f;
                    tutorialCompleted = true;

                    ShowPanel(null);
                }

                break;
        }
    }

    private void ChangeStep(
        int step,
        GameObject targetPanel)
    {
        currentStep = step;
        stepTimer = 0f;

        ShowPanel(targetPanel);
    }

    private void ShowPanel(GameObject targetPanel)
    {
        if (panelStartEngine != null)
            panelStartEngine.SetActive(
                targetPanel == panelStartEngine
            );

        if (panelStartingEngine != null)
            panelStartingEngine.SetActive(
                targetPanel == panelStartingEngine
            );

        if (panelCheckIndicator != null)
            panelCheckIndicator.SetActive(
                targetPanel == panelCheckIndicator
            );

        if (panelStartDriving != null)
            panelStartDriving.SetActive(
                targetPanel == panelStartDriving
            );

        activePanel = targetPanel != null
            ? targetPanel.name
            : "None";
    }
}
