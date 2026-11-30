
using UnityEngine;

public class AutoSteeringHands : MonoBehaviour
{
    [Header("Visual Tangan Setir")]
    public GameObject leftHand;
    public GameObject rightHand;

    void Start()
    {
        // Tangan otomatis muncul ketika Play
        if (leftHand != null)
            leftHand.SetActive(true);

        if (rightHand != null)
            rightHand.SetActive(true);

        Debug.Log("Kedua tangan setir aktif!");
    }
}
