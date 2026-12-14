
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class NPCSpawner : MonoBehaviour
{
    [Header("Referensi NPC")]
    public GameObject[] npcPrefabs;
    public RuntimeAnimatorController animatorController;
    public NavMeshAgent agentTemplate;

    [Header("Referensi Lokasi")]
    public Transform[] spawnPoints;
    public Transform[] waypoints;
    public Camera playerCamera;

    [Header("Pengaturan Spawn")]
    public int maximumNPC = 10;
    public float spawnInterval = 3f;
    public float minimumSpawnDistance = 2f;
    public float npcLifetime = 60f;
    public bool spawnImmediately = true;
    public bool avoidVisibleSpawn = false;

    [Header("Kecepatan NPC")]
    public float minimumWalkingSpeed = 1.1f;
    public float maximumWalkingSpeed = 1.6f;

    [Header("Status Spawner")]
    [SerializeField] private int activeNPC;
    [SerializeField] private int totalSpawned;
    [SerializeField] private float spawnTimer;
    [SerializeField] private string lastSpawnedPrefab;

    private Transform setupContainer;

    private class SpawnedNPC
    {
        public GameObject instance;
        public float spawnTime;
    }

    private readonly List<SpawnedNPC> spawnedNPCs =
        new List<SpawnedNPC>();

    void Awake()
    {
        GameObject container =
            new GameObject("NPC_SetupContainer");

        container.transform.SetParent(
            transform, false
        );

        container.SetActive(false);

        setupContainer = container.transform;
    }

    void Start()
    {
        if (playerCamera == null)
            playerCamera = Camera.main;

        activeNPC = 0;
        totalSpawned = 0;

        spawnTimer = spawnImmediately
            ? spawnInterval
            : 0f;
    }

    void Update()
    {
        UpdateNPCList();

        activeNPC = spawnedNPCs.Count;

        if (activeNPC >= maximumNPC)
            return;

        spawnTimer += Time.deltaTime;

        if (spawnTimer >=
            Mathf.Max(0.1f, spawnInterval))
        {
            spawnTimer = 0f;
            SpawnNPC();
        }
    }

    private void SpawnNPC()
    {
        if (npcPrefabs == null ||
            npcPrefabs.Length == 0 ||
            spawnPoints == null ||
            spawnPoints.Length == 0 ||
            waypoints == null ||
            waypoints.Length < 2 ||
            animatorController == null ||
            agentTemplate == null)
            return;

        GameObject selectedPrefab =
            npcPrefabs[
                Random.Range(0, npcPrefabs.Length)
            ];

        if (selectedPrefab == null)
            return;

        NavMeshQueryFilter filter =
            new NavMeshQueryFilter
            {
                agentTypeID = agentTemplate.agentTypeID,
                areaMask = agentTemplate.areaMask
            };

        int randomIndex =
            Random.Range(0, spawnPoints.Length);

        for (int i = 0; i < spawnPoints.Length; i++)
        {
            int index =
                (randomIndex + i) % spawnPoints.Length;

            Transform point = spawnPoints[index];

            if (point == null)
                continue;

            if (!NavMesh.SamplePosition(
                point.position,
                out NavMeshHit hit,
                2f,
                filter))
                continue;

            if (IsSpawnOccupied(hit.position))
                continue;

            if (avoidVisibleSpawn &&
                IsVisibleToCamera(hit.position))
                continue;

            CreateNPC(
                selectedPrefab,
                hit.position,
                point.rotation
            );

            return;
        }
    }

    private void CreateNPC(
        GameObject prefab,
        Vector3 position,
        Quaternion rotation)
    {
        GameObject npc = Instantiate(
            prefab,
            position,
            rotation,
            setupContainer
        );

        Animator animator =
            npc.GetComponentInChildren<Animator>(true);

        if (animator == null ||
            animator.avatar == null ||
            !animator.avatar.isValid ||
            !animator.avatar.isHuman)
        {
            Destroy(npc);
            return;
        }

        animator.runtimeAnimatorController =
            animatorController;

        animator.applyRootMotion = false;

        animator.cullingMode =
            AnimatorCullingMode.AlwaysAnimate;

        NavMeshAgent agent =
            npc.GetComponent<NavMeshAgent>();

        if (agent == null)
            agent = npc.AddComponent<NavMeshAgent>();

        float randomSpeed = Random.Range(
            minimumWalkingSpeed,
            maximumWalkingSpeed
        );

        agent.agentTypeID =
            agentTemplate.agentTypeID;

        agent.areaMask =
            agentTemplate.areaMask;

        agent.baseOffset =
            agentTemplate.baseOffset;

        agent.radius = agentTemplate.radius;
        agent.height = agentTemplate.height;

        agent.speed = randomSpeed;
        agent.angularSpeed = 360f;
        agent.acceleration = 4f;
        agent.stoppingDistance = 0.3f;

        agent.autoBraking = true;
        agent.autoRepath = true;

        agent.obstacleAvoidanceType =
            ObstacleAvoidanceType
                .HighQualityObstacleAvoidance;

        agent.avoidancePriority =
            Random.Range(30, 70);

        agent.enabled = true;

        NPCMovementController movement =
            npc.GetComponent<NPCMovementController>();

        if (movement == null)
        {
            movement =
                npc.AddComponent<NPCMovementController>();
        }

        movement.agent = agent;
        movement.animator = animator;

        movement.waypoints =
            CreateWaypointRoute(position);

        movement.walkingSpeed = randomSpeed;
        movement.rotationSpeed = 360f;
        movement.acceleration = 4f;
        movement.arrivalDistance = 0.3f;

        movement.animationSpeed =
            randomSpeed / 1.4f;

        movement.pingPong = true;
        movement.enabled = true;

        totalSpawned++;

        npc.name =
            "NPC_" + totalSpawned.ToString("000");

        npc.transform.SetParent(transform, true);

        npc.SetActive(true);

        spawnedNPCs.Add(new SpawnedNPC
        {
            instance = npc,
            spawnTime = Time.time
        });

        lastSpawnedPrefab = prefab.name;

        activeNPC = spawnedNPCs.Count;
    }

    private Transform[] CreateWaypointRoute(
        Vector3 spawnPosition)
    {
        Transform[] route =
            (Transform[])waypoints.Clone();

        if (route.Length < 2 ||
            route[0] == null ||
            route[route.Length - 1] == null)
            return route;

        float distanceFirst = Vector3.Distance(
            spawnPosition,
            route[0].position
        );

        float distanceLast = Vector3.Distance(
            spawnPosition,
            route[route.Length - 1].position
        );

        if (distanceLast < distanceFirst)
        {
            System.Array.Reverse(route);
        }

        return route;
    }

    private bool IsSpawnOccupied(Vector3 position)
    {
        foreach (SpawnedNPC npc in spawnedNPCs)
        {
            if (npc.instance == null)
                continue;

            float distance = Vector3.Distance(
                position,
                npc.instance.transform.position
            );

            if (distance < minimumSpawnDistance)
                return true;
        }

        return false;
    }

    private bool IsVisibleToCamera(Vector3 position)
    {
        if (playerCamera == null)
            return false;

        Vector3 viewport =
            playerCamera.WorldToViewportPoint(
                position + Vector3.up
            );

        return viewport.z > 0f &&
               viewport.x >= -0.1f &&
               viewport.x <= 1.1f &&
               viewport.y >= -0.1f &&
               viewport.y <= 1.1f;
    }

    private void UpdateNPCList()
    {
        for (int i = spawnedNPCs.Count - 1;
            i >= 0; i--)
        {
            SpawnedNPC npc = spawnedNPCs[i];

            if (npc.instance == null)
            {
                spawnedNPCs.RemoveAt(i);
                continue;
            }

            float lifetime =
                Time.time - npc.spawnTime;

            if (lifetime >= npcLifetime &&
                !IsVisibleToCamera(
                    npc.instance.transform.position))
            {
                Destroy(npc.instance);
                spawnedNPCs.RemoveAt(i);
            }
        }
    }
}
