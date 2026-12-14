
using UnityEngine;
using UnityEngine.InputSystem;

public class WindshieldCrackController : MonoBehaviour
{
    [Header("Referensi Retakan Kaca")]
    public GameObject windshieldCrack;

    [Header("Audio Kaca Retak")]
    public AudioSource glassCrackAudio;

    [Range(0f, 1f)]
    public float glassCrackVolume = 1f;

    [Header("Pengaturan Tabrakan NPC")]
    public float minimumImpactSpeed = 4f;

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

        // Efek kecelakaan ini khusus untuk NPC mobil. Komponen dicari pada
        // parent agar tetap terdeteksi saat collider berada pada child model.
        NPCVehicleController npcVehicle =
            collision.collider.GetComponentInParent<NPCVehicleController>();
        if (npcVehicle == null)
            return;

        lastImpactSpeed =
            collision.relativeVelocity.magnitude;

        lastImpactSpeedKmh =
            lastImpactSpeed * 3.6f;

        collidedObject =
            collision.collider.gameObject.name;

        if (lastImpactSpeed < minimumImpactSpeed)
            return;

        ShowCrack();

        CarExplosionController explosionController =
            GetComponent<CarExplosionController>();
        if (explosionController != null)
        {
            Vector3 impactPoint = collision.contactCount > 0
                ? collision.GetContact(0).point
                : transform.position;
            explosionController.TriggerCollisionExplosion(impactPoint);
        }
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
