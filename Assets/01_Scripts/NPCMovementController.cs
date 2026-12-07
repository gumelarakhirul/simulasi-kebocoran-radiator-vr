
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
    public Transform[] returnWaypoints;

    [Min(0)]
    public int startWaypointIndex = 0;

    [Header("Pengaturan Pergerakan")]
    public float walkingSpeed = 1.4f;
    public float rotationSpeed = 360f;
    public float acceleration = 4f;
    public float arrivalDistance = 0.3f;
    public bool pingPong = true;

    [Header("Pengaturan NavMesh")]
    public float sampleDistance = 1f;
    public float retryInterval = 1f;
    public bool requireDirectPath;
    [Min(0f)] public float passingSideOffset;

    [Header("Pengaturan Animasi")]
    public float animationSpeed = 1f;

    [Header("Status NPC")]
    [SerializeField] private bool isOnNavMesh;
    [SerializeField] private bool isWalking;
    [SerializeField] private bool usingReturnRoute;
    [SerializeField] private int currentWaypoint;
    [SerializeField] private float currentSpeed;
    [SerializeField] private float remainingDistance;

    private int direction = 1;

    private bool hasDestination;
    private bool alreadyAtTarget;

    private float retryTimer;
    private float blockedTimer;

    private Transform[] activeRoute;
    private NavMeshPath reusablePath;
    private NavMeshPath passingPath;

    void Awake()
    {
        if (agent == null)
            agent = GetComponent<NavMeshAgent>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        agent.speed = walkingSpeed;
        agent.angularSpeed = rotationSpeed;
        agent.acceleration = acceleration;
        agent.stoppingDistance = arrivalDistance;

        agent.autoBraking = true;
        agent.autoRepath = !requireDirectPath;
        if (requireDirectPath)
            agent.autoTraverseOffMeshLink = false;

        reusablePath = new NavMeshPath();
        if (passingSideOffset > 0f)
            passingPath = new NavMeshPath();

        if (animator != null)
        {
            animator.applyRootMotion = false;
            animator.speed = 0f;
        }
    }

    void Start()
    {
        activeRoute = waypoints;

        usingReturnRoute = false;
        direction = 1;

        currentWaypoint = activeRoute != null &&
                          activeRoute.Length > 0
            ? Mathf.Clamp(
                startWaypointIndex,
                0,
                activeRoute.Length - 1
            )
            : 0;

        if (!agent.isOnNavMesh)
        {
            NavMeshQueryFilter filter =
                new NavMeshQueryFilter
                {
                    agentTypeID = agent.agentTypeID,
                    areaMask = agent.areaMask
                };

            if (NavMesh.SamplePosition(
                transform.position,
                out NavMeshHit hit,
                sampleDistance,
                filter))
            {
                agent.Warp(hit.position);
            }
        }

        isOnNavMesh = agent.isOnNavMesh;

        if (isOnNavMesh)
        {
            MoveToWaypoint();
        }
    }

    void Update()
    {
        isOnNavMesh =
            agent != null &&
            agent.enabled &&
            agent.isOnNavMesh;

        if (!isOnNavMesh)
        {
            isWalking = false;
            currentSpeed = 0f;

            if (animator != null)
                animator.speed = 0f;

            return;
        }

        currentSpeed = agent.velocity.magnitude;
        isWalking = currentSpeed > 0.05f;

        remainingDistance =
            agent.hasPath && !agent.pathPending
            ? agent.remainingDistance
            : 0f;

        if (animator != null)
        {
            animator.speed = isWalking
                ? animationSpeed
                : 0f;
        }

        if (activeRoute == null ||
            activeRoute.Length < 2)
            return;

        // Coba kembali jika jalur tidak ditemukan.
        if (!hasDestination)
        {
            retryTimer += Time.deltaTime;

            if (retryTimer >= retryInterval)
            {
                retryTimer = 0f;
                MoveToWaypoint();
            }

            return;
        }

        if (alreadyAtTarget)
        {
            NextWaypoint();
            return;
        }

        if (agent.pathPending)
            return;

        if (agent.pathStatus !=
            NavMeshPathStatus.PathComplete)
        {
            hasDestination = false;
            agent.ResetPath();
            return;
        }

        if (agent.remainingDistance <=
            Mathf.Max(
                arrivalDistance,
                agent.stoppingDistance))
        {
            NextWaypoint();
            return;
        }

        if (passingPath == null || activeRoute.Length != 2)
            return;

        blockedTimer = currentSpeed < 0.12f ? blockedTimer + Time.deltaTime : 0f;
        // NPC berprioritas rendah berbalik lebih dulu jika jalur tetap buntu.
        float yieldDelay = 2.4f + (99 - agent.avoidancePriority) * 0.045f;
        if (blockedTimer >= yieldDelay)
            NextWaypoint();
    }

    private void MoveToWaypoint()
    {
        hasDestination = false;
        alreadyAtTarget = false;
        blockedTimer = 0f;

        if (activeRoute == null ||
            activeRoute.Length == 0 ||
            !agent.isOnNavMesh)
            return;

        Transform target =
            activeRoute[currentWaypoint];

        if (target == null)
            return;

        NavMeshQueryFilter filter =
            new NavMeshQueryFilter
            {
                agentTypeID = agent.agentTypeID,
                areaMask = agent.areaMask
            };

        if (!NavMesh.SamplePosition(
            target.position,
            out NavMeshHit hit,
            sampleDistance,
            filter))
        {
            return;
        }

        Vector3 difference =
            hit.position - agent.nextPosition;

        float verticalDistance =
            Mathf.Abs(difference.y);

        difference.y = 0f;

        // Jika NPC sudah berada di waypoint,
        // langsung lanjut ke waypoint berikutnya.
        if (difference.magnitude <= arrivalDistance &&
            verticalDistance <= 1f)
        {
            agent.ResetPath();

            hasDestination = true;
            alreadyAtTarget = true;

            return;
        }

        if (agent.CalculatePath(
            hit.position,
            reusablePath) &&
            reusablePath.status == NavMeshPathStatus.PathComplete &&
            (!requireDirectPath || reusablePath.corners.Length == 2))
        {
            hasDestination = agent.SetPath(GetPreferredPath(hit.position, filter));
        }
    }

    private NavMeshPath GetPreferredPath(Vector3 destination, NavMeshQueryFilter filter)
    {
        if (passingPath == null)
            return reusablePath;

        Vector3[] corners = reusablePath.corners;
        if (corners.Length < 2)
            return reusablePath;

        Vector3 right = Vector3.Cross(Vector3.up, destination - corners[corners.Length - 2]).normalized;
        Vector3 sideDestination = destination + right * passingSideOffset;
        if (!NavMesh.SamplePosition(sideDestination, out NavMeshHit sideHit, 0.15f, filter) ||
            NavMesh.Raycast(destination, sideHit.position, out _, filter) ||
            !agent.CalculatePath(sideHit.position, passingPath) ||
            passingPath.status != NavMeshPathStatus.PathComplete)
            return reusablePath;

        return passingPath;
    }

    private void NextWaypoint()
    {
        if (activeRoute == null ||
            activeRoute.Length <= 1)
        {
            hasDestination = false;
            agent.ResetPath();
            return;
        }

        bool hasReturnRoute =
            returnWaypoints != null &&
            returnWaypoints.Length >= 2;

        // Menggunakan dua jalur berbeda.
        if (hasReturnRoute)
        {
            currentWaypoint++;

            if (currentWaypoint >=
                activeRoute.Length)
            {
                Transform lastWaypoint = activeRoute[activeRoute.Length - 1];
                usingReturnRoute =
                    !usingReturnRoute;

                activeRoute = usingReturnRoute
                    ? returnWaypoints
                    : waypoints;

                currentWaypoint = activeRoute[0] == lastWaypoint ? 1 : 0;
            }
        }
        // Kompatibilitas dengan NPC lama.
        else if (pingPong)
        {
            if (currentWaypoint >=
                activeRoute.Length - 1)
            {
                direction = -1;
            }
            else if (currentWaypoint <= 0)
            {
                direction = 1;
            }

            currentWaypoint += direction;
        }
        else
        {
            currentWaypoint =
                (currentWaypoint + 1)
                % activeRoute.Length;
        }

        MoveToWaypoint();
    }
}
