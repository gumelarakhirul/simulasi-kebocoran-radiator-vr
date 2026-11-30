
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

    [Header("Pengaturan Pergerakan")]
    public float walkingSpeed = 1.4f;
    public float rotationSpeed = 360f;
    public float acceleration = 4f;
    public float arrivalDistance = 0.3f;
    public bool pingPong = true;

    [Header("Pengaturan Animasi")]
    public float animationSpeed = 1f;

    [Header("Status NPC")]
    [SerializeField] private bool isOnNavMesh;
    [SerializeField] private bool isWalking;
    [SerializeField] private int currentWaypoint;
    [SerializeField] private float currentSpeed;
    [SerializeField] private float remainingDistance;

    private int direction = 1;
    private bool hasDestination;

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

        if (animator != null)
        {
            animator.applyRootMotion = false;
            animator.speed = 0f;
        }
    }

    void Start()
    {
        currentWaypoint = 0;

        if (!agent.isOnNavMesh)
        {
            if (NavMesh.SamplePosition(
                transform.position,
                out NavMeshHit hit,
                2f,
                agent.areaMask))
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
        isOnNavMesh = agent.isOnNavMesh;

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
            animator.speed =
                isWalking ? animationSpeed : 0f;
        }

        if (!hasDestination ||
            agent.pathPending)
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
        }
    }

    private void MoveToWaypoint()
    {
        hasDestination = false;

        if (waypoints == null ||
            waypoints.Length == 0 ||
            !agent.isOnNavMesh)
            return;

        if (waypoints[currentWaypoint] == null)
            return;

        Vector3 target =
            waypoints[currentWaypoint].position;

        if (NavMesh.SamplePosition(
            target,
            out NavMeshHit hit,
            1f,
            agent.areaMask))
        {
            NavMeshPath path = new NavMeshPath();

            if (agent.CalculatePath(
                hit.position, path) &&
                path.status ==
                NavMeshPathStatus.PathComplete)
            {
                hasDestination = agent.SetPath(path);
            }
        }
    }

    private void NextWaypoint()
    {
        if (waypoints.Length <= 1)
        {
            hasDestination = false;
            agent.ResetPath();
            return;
        }

        if (pingPong)
        {
            if (currentWaypoint >=
                waypoints.Length - 1)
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
                % waypoints.Length;
        }

        MoveToWaypoint();
    }
}
