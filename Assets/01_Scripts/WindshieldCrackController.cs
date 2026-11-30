
using UnityEngine;
using UnityEngine.InputSystem;

public class WindshieldCrackController : MonoBehaviour
{
    [Header("Referensi Retakan Kaca")]
    public GameObject windshieldCrack;

    [Header("Referensi Radiator")]
    public RadiatorTemperatureNeedle radiatorTemperature;

    [Header("Audio Kaca Retak")]
    public AudioSource glassCrackAudio;

    [Range(0f, 1f)]
    public float glassCrackVolume = 1f;

    [Header("Pengaturan Tabrakan")]
    public LayerMask crashLayers;
    public float minimumImpactSpeed = 4f;
    public bool requireOverheat = false;

    [Header("Pengujian")]
    public bool testWithKKey = true;
    public bool testCrack = false;

    [Header("Status Retakan")]
    [SerializeField] private bool hasCracked;
    [SerializeField] private float lastImpactSpeed;
    [SerializeField] private float lastImpactSpeedKmh;
    [SerializeField] private string collidedObject;

    public bool HasCracked => hasCracked;

    void Awake()
    {
        hasCracked = false;
        lastImpactSpeed = 0f;
        lastImpactSpeedKmh = 0f;
        collidedObject = "";

        if (windshieldCrack != null)
        {
            windshieldCrack.SetActive(false);
        }

        if (glassCrackAudio != null)
        {
            glassCrackAudio.playOnAwake = false;
            glassCrackAudio.loop = false;
            glassCrackAudio.Stop();
        }
    }

    void Update()
    {
        if (testCrack)
        {
            testCrack = false;
            ShowCrack();
        }

        Keyboard keyboard = Keyboard.current;

        if (testWithKKey &&
            keyboard != null &&
            keyboard.kKey.wasPressedThisFrame)
        {
            ShowCrack();
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (hasCracked)
            return;

        int hitLayer =
            collision.collider.gameObject.layer;

        if ((crashLayers.value &
            (1 << hitLayer)) == 0)
            return;

        lastImpactSpeed =
            collision.relativeVelocity.magnitude;

        lastImpactSpeedKmh =
            lastImpactSpeed * 3.6f;

        collidedObject =
            collision.collider.gameObject.name;

        if (lastImpactSpeed < minimumImpactSpeed)
            return;

        if (requireOverheat)
        {
            if (radiatorTemperature == null ||
                !radiatorTemperature.IsOverheat)
                return;
        }

        ShowCrack();
    }

    public void ShowCrack()
    {
        if (hasCracked)
            return;

        if (windshieldCrack == null)
            return;

        hasCracked = true;

        windshieldCrack.SetActive(true);

        if (glassCrackAudio != null &&
            glassCrackAudio.clip != null &&
            glassCrackAudio.isActiveAndEnabled)
        {
            glassCrackAudio.PlayOneShot(
                glassCrackAudio.clip,
                glassCrackVolume
            );
        }
    }

    public void ResetCrack()
    {
        hasCracked = false;
        lastImpactSpeed = 0f;
        lastImpactSpeedKmh = 0f;
        collidedObject = "";

        if (windshieldCrack != null)
        {
            windshieldCrack.SetActive(false);
        }

        if (glassCrackAudio != null)
        {
            glassCrackAudio.Stop();
        }
    }
}
