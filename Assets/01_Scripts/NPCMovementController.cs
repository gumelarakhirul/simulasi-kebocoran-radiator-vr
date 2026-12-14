
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class NPCMovementController : MonoBehaviour
{
    [Header("Referensi NPC")]
    public NavMeshAgent agent;
    public Animator animator;

    [Header("Waypoint")]
    public Transform[] waypoints;
    public int startWaypointIndex = 0;

    [Header("Pengaturan Pergerakan")]
    public float walkingSpeed = 1.4f;
    public float rotationSpeed = 360f;
    public float acceleration = 4f;
    public float arrivalDistance = 0.3f;
    public bool pingPong = true;

    [Header("Pengaturan Animasi")]
    public float animationSpeed = 1f;

    [Header("Pengaturan NavMesh")]
    public float navMeshSearchDistance = 5f;
    public float waypointSearchDistance = 3f;
    public float retryInterval = 0.5f;

    [Header("Status NPC")]
    [SerializeField] private bool isOnNavMesh;
    [SerializeField] private bool isWalking;
    [SerializeField] private int currentWaypoint;
    [SerializeField] private float currentSpeed;
    [SerializeField] private float remainingDistance;

    private int direction = 1;
    private bool hasDestination;
    private float retryTimer;

    void Awake()
    {
        if (agent == null)
            agent = GetComponent<NavMeshAgent>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);

        if (animator != null)
        {
            animator.applyRootMotion = false;
        }
    }

    void Start()
    {
        // Terapkan pengaturan setelah NPCSpawner
        // selesai mengatur referensi dan kecepatan.

        agent.speed = walkingSpeed;
        agent.angularSpeed = rotationSpeed;
        agent.acceleration = acceleration;
        agent.stoppingDistance = arrivalDistance;
        agent.autoBraking = true;
        agent.updatePosition = true;
        agent.updateRotation = true;

        if (animator != null)
            animator.speed = 0f;

        currentWaypoint = 0;

        if (waypoints != null && waypoints.Length > 0)
        {
            currentWaypoint = Mathf.Clamp(
                startWaypointIndex,
                0,
                waypoints.Length - 1
            );
        }

        TryJoinNavMesh();
    }

    void Update()
    {
        if (agent == null || !agent.enabled)
            return;

        isOnNavMesh = agent.isOnNavMesh;

        // Coba mencari NavMesh kembali
        // jika NPC belum terhubung.

        if (!isOnNavMesh)
        {
            isWalking = false;
            currentSpeed = 0f;

            if (animator != null)
                animator.speed = 0f;

            retryTimer += Time.deltaTime;

            if (retryTimer >= retryInterval)
            {
                retryTimer = 0f;
                TryJoinNavMesh();
            }

            return;
        }

        currentSpeed = agent.velocity.magnitude;
        isWalking = currentSpeed > 0.05f;

        remainingDistance =
            agent.hasPath && !agent.pathPending
            ? agent.remainingDistance
            : 0f;

        // Kontrol animasi
        if (animator != null)
        {
            animator.speed =
                isWalking ? animationSpeed : 0f;
        }

        if (!hasDestination || agent.pathPending)
            return;

        // Periksa apakah jalur berhasil ditemukan
        if (agent.pathStatus != NavMeshPathStatus.PathComplete)
        {
            hasDestination = false;
            agent.ResetPath();

            Debug.LogWarning(
                name + " tidak menemukan jalur waypoint yang lengkap."
            );

            return;
        }

        // Periksa kedatangan NPC
        if (agent.hasPath &&
            agent.remainingDistance <=
            Mathf.Max(arrivalDistance, agent.stoppingDistance))
        {
            NextWaypoint();
        }
    }

    private void TryJoinNavMesh()
    {
        if (!agent.enabled)
            return;

        NavMeshQueryFilter filter =
            new NavMeshQueryFilter();

        filter.agentTypeID = agent.agentTypeID;
        filter.areaMask = agent.areaMask;

        if (NavMesh.SamplePosition(
            transform.position,
            out NavMeshHit hit,
            navMeshSearchDistance,
            filter))
        {
            if (agent.Warp(hit.position))
            {
                isOnNavMesh = agent.isOnNavMesh;

                if (isOnNavMesh)
                {
                    Debug.Log(name + " berhasil masuk NavMesh.");

                    MoveToWaypoint();
                    return;
                }
            }
        }

        isOnNavMesh = false;

        Debug.LogWarning(
            name + " belum menemukan NavMesh. Mencoba kembali."
        );
    }

    private void MoveToWaypoint()
    {
        hasDestination = false;

        if (waypoints == null ||
            waypoints.Length == 0 ||
            !agent.isOnNavMesh)
            return;

        if (waypoints[currentWaypoint] == null)
        {
            Debug.LogWarning(
                name + " Waypoint " + currentWaypoint + " kosong."
            );
            return;
        }

        Vector3 target =
            waypoints[currentWaypoint].position;

        NavMeshQueryFilter filter =
            new NavMeshQueryFilter();

        filter.agentTypeID = agent.agentTypeID;
        filter.areaMask = agent.areaMask;

        if (NavMesh.SamplePosition(
            target,
            out NavMeshHit hit,
            waypointSearchDistance,
            filter))
        {
            NavMeshPath path = new NavMeshPath();

            if (agent.CalculatePath(hit.position, path) &&
                path.status == NavMeshPathStatus.PathComplete)
            {
                hasDestination = agent.SetPath(path);

                if (hasDestination)
                {
                    Debug.Log(
                        name + " menuju Waypoint_" +
                        (currentWaypoint + 1)
                    );
                }
            }
            else
            {
                Debug.LogWarning(
                    name + " tidak dapat mencapai Waypoint_" +
                    (currentWaypoint + 1)
                );
            }
        }
        else
        {
            Debug.LogWarning(
                name + " tidak menemukan NavMesh di waypoint."
            );
        }
    }

    private void NextWaypoint()
    {
        if (waypoints == null || waypoints.Length <= 1)
        {
            hasDestination = false;
            agent.ResetPath();
            return;
        }

        if (pingPong)
        {
            if (currentWaypoint >= waypoints.Length - 1)
                direction = -1;
            else if (currentWaypoint <= 0)
                direction = 1;

            currentWaypoint += direction;
        }
        else
        {
            currentWaypoint =
                (currentWaypoint + 1) % waypoints.Length;
        }

        MoveToWaypoint();
    }
}
