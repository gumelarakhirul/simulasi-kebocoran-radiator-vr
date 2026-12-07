
using System.Collections;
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
    public Transform trafficZonesRoot;
    public Camera playerCamera;

    [Header("Cakupan Kota")]
    [SerializeField] private NavMeshData sidewalkNavMesh;
    [SerializeField] private NavMeshData starterStreetNavMesh;
    [SerializeField] private Transform[] sidewalkRouteExtensions;
    [SerializeField] private bool requireSidewalkNavMesh;
    public bool populateCityNavMesh;
    [Min(5f)] public float cityZoneSpacing = 25f;
    [Min(1)] public int maximumCityZones = 48;

    [Header("Pengaturan Spawn")]
    [Min(1)]
    public int maximumNPC = 30;

    [Min(1)]
    public int maximumNPCPerZone = 5;

    [Min(0.1f)]
    public float spawnInterval = 0.5f;

    [Min(0.1f)]
    public float minimumSpawnDistance = 2f;

    [Min(0f)]
    public float npcLifetime = 120f;

    public bool spawnImmediately = true;
    public bool avoidVisibleSpawn = false;

    [Header("Pengaturan Initial Spawn")]
    [Min(0)]
    public int initialNPCPerZone = 5;

    [SerializeField, Min(1)] private int initialSpawnBudgetPerFrame = 3;

    [Header("Kepadatan Trotoar Jalan Awal")]
    [SerializeField] private Transform[] starterSidewalkZones;
    [SerializeField, Min(0)] private int starterSidewalkInitialNPC = 8;
    [SerializeField, Min(1)] private int starterSidewalkMaximumNPC = 10;

    [Min(1)]
    public int spawnAttempts = 10;

    [Min(0.1f)]
    public float sampleDistance = 1f;

    [Header("Kecepatan NPC")]
    public float minimumWalkingSpeed = 1.1f;
    public float maximumWalkingSpeed = 1.6f;

    [Header("Status Spawner")]
    [SerializeField] private int activeNPC;
    [SerializeField] private int totalSpawned;
    [SerializeField] private int detectedZones;
    [SerializeField] private float spawnTimer;
    [SerializeField] private string lastSpawnedPrefab;
    [SerializeField] private string lastSpawnedZone;
    [SerializeField] private bool initialSpawning;

    private const int SidewalkAgentType = -887442656;
    private const int SidewalkExtensionAgentType = -1369296372;
    private const int WalkableAreaMask = 1;

    private NavMeshDataInstance sidewalkInstance;
    private NavMeshDataInstance starterStreetInstance;
    private readonly List<NavMeshDataInstance> sidewalkExtensionInstances = new();
    private readonly List<NavMeshData> sidewalkExtensionData = new();
    private NavMeshQueryFilter SpawnFilter => new NavMeshQueryFilter
    {
        agentTypeID = sidewalkInstance.valid ? SidewalkAgentType : agentTemplate.agentTypeID,
        areaMask = sidewalkInstance.valid ? WalkableAreaMask : agentTemplate.areaMask
    };

    private Transform setupContainer;
    private int nextZoneIndex;

    private class TrafficZone
    {
        public string zoneName;
        public bool isStarterSidewalk;
        public bool usesSidewalkExtension;

        public bool useEndpointSpawn;
        public bool nextFromA = true;

        public List<Transform[]> routesAtoB =
            new List<Transform[]>();

        public List<Transform[]> routesBtoA =
            new List<Transform[]>();
    }

    private class SpawnedNPC
    {
        public GameObject instance;
        public TrafficZone zone;
        public float spawnTime;
    }

    private readonly List<TrafficZone> zones =
        new List<TrafficZone>();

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

    IEnumerator Start()
    {
        activeNPC = 0;
        totalSpawned = 0;
        spawnTimer = 0f;
        nextZoneIndex = 0;

        if (playerCamera == null)
            playerCamera = Camera.main;

        if (trafficZonesRoot == null)
        {
            trafficZonesRoot =
                transform.Find("TrafficZones");
        }

        if (npcPrefabs == null ||
            npcPrefabs.Length == 0 ||
            animatorController == null ||
            agentTemplate == null ||
            (trafficZonesRoot == null && !populateCityNavMesh))
        {
            Debug.LogError(
                "NPCSpawner: Referensi belum lengkap!",
                this
            );

            enabled = false;
            yield break;
        }

        if (sidewalkNavMesh != null)
            sidewalkInstance = NavMesh.AddNavMeshData(sidewalkNavMesh);

        if (requireSidewalkNavMesh &&
            (!sidewalkInstance.valid || NavMesh.GetSettingsByID(SidewalkAgentType).agentTypeID != SidewalkAgentType))
        {
            Debug.LogError("NPCSpawner: NavMesh trotoar tidak tersedia.", this);
            enabled = false;
            yield break;
        }

        if (sidewalkInstance.valid && starterStreetNavMesh != null)
            starterStreetInstance = NavMesh.AddNavMeshData(starterStreetNavMesh);

        if (sidewalkInstance.valid && sidewalkRouteExtensions != null)
        {
            NavMeshData bakedSidewalks = Resources.Load<NavMeshData>("NavMesh-TengahSidewalks");
            if (bakedSidewalks != null)
                sidewalkExtensionInstances.Add(NavMesh.AddNavMeshData(bakedSidewalks));

            foreach (Transform zone in sidewalkRouteExtensions)
            {
                if (zone != null)
                    AddSidewalkRouteExtension(zone);
            }
        }

        initialSpawning = true;
        CollectTrafficZones();
        if (populateCityNavMesh)
            yield return CollectCityZones();


        if (zones.Count == 0)
        {
            Debug.LogWarning(
                "NPCSpawner: Tidak ada Traffic Zone valid.",
                this
            );

            enabled = false;
            yield break;
        }

        if (spawnImmediately)
        {
            int initialCount = 0;
            foreach (TrafficZone zone in zones)
                initialCount = Mathf.Max(initialCount, GetInitialCount(zone));

            int zonesProcessedThisFrame = 0;

            // Initial Spawn dilakukan bertahap per frame
            // agar tidak membuat satu frame terlalu berat.
            for (int round = 0;
                 round < initialCount;
                 round++)
            {
                foreach (TrafficZone zone in zones)
                {
                    if (spawnedNPCs.Count >= maximumNPC)
                        break;

                    if (round < initialCount - GetInitialCount(zone))
                        continue;

                    TrySpawnNPC(zone, true);

                    if (++zonesProcessedThisFrame >= Mathf.Max(1, initialSpawnBudgetPerFrame))
                    {
                        zonesProcessedThisFrame = 0;
                        yield return null;
                    }
                }

                if (spawnedNPCs.Count >= maximumNPC)
                    break;
            }

        }

        initialSpawning = false;
    }

    private void AddSidewalkRouteExtension(Transform zone)
    {
        NavMeshBuildSettings settings = NavMesh.GetSettingsByID(SidewalkExtensionAgentType);
        Transform start = zone.Find("Point_A");
        Transform end = zone.Find("Point_B");
        Transform routes = zone.Find("Routes_A_to_B");
        if (settings.agentTypeID != SidewalkExtensionAgentType || start == null || end == null || routes == null)
            return;

        List<Transform[]> paths = CollectRoutes(routes, start, end);
        if (paths.Count == 0)
            return;

        var filter = new NavMeshQueryFilter
        {
            agentTypeID = SidewalkExtensionAgentType,
            areaMask = WalkableAreaMask
        };
        var existingPath = new NavMeshPath();
        bool alreadyCovered = true;
        foreach (Transform[] path in paths)
        {
            for (int i = 1; i < path.Length; i++)
            {
                if (!NavMesh.SamplePosition(path[i - 1].position, out NavMeshHit from, 0.45f, filter) ||
                    !NavMesh.SamplePosition(path[i].position, out NavMeshHit to, 0.45f, filter) ||
                    !NavMesh.CalculatePath(from.position, to.position, filter, existingPath) ||
                    existingPath.status != NavMeshPathStatus.PathComplete)
                {
                    alreadyCovered = false;
                    break;
                }
            }
            if (!alreadyCovered)
                break;
        }

        if (alreadyCovered)
            return;

        const float width = 2.2f;
        const float thickness = 0.2f;
        var sources = new List<NavMeshBuildSource>();
        var bounds = new Bounds(start.position, Vector3.zero);
        foreach (Transform[] path in paths)
        {
            for (int i = 1; i < path.Length; i++)
            {
                Vector3 from = path[i - 1].position;
                Vector3 to = path[i].position;
                Vector3 direction = to - from;
                float length = direction.magnitude;
                if (length < 0.1f)
                    continue;

                Quaternion rotation = Quaternion.LookRotation(direction);
                Vector3 midpoint = (from + to) * 0.5f;
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Box,
                    transform = Matrix4x4.TRS(midpoint - rotation * Vector3.up * (thickness * 0.5f),
                        rotation, Vector3.one),
                    size = new Vector3(width, thickness, length + 1.5f),
                    area = 0
                });
                bounds.Encapsulate(to);
            }
        }

        if (sources.Count == 0)
            return;

        bounds.Expand(new Vector3(width + 2f, 4f, width + 2f));
        NavMeshData data = NavMeshBuilder.BuildNavMeshData(
            settings, sources,
            new Bounds(Vector3.zero, bounds.size), bounds.center, Quaternion.identity);
        if (data != null)
        {
            sidewalkExtensionData.Add(data);
            sidewalkExtensionInstances.Add(NavMesh.AddNavMeshData(data));
        }
    }

    private void OnDestroy()
    {
        foreach (NavMeshDataInstance instance in sidewalkExtensionInstances)
            instance.Remove();
        foreach (NavMeshData data in sidewalkExtensionData)
            Destroy(data);
        if (starterStreetInstance.valid)
            starterStreetInstance.Remove();
        if (sidewalkInstance.valid)
            sidewalkInstance.Remove();
    }

    void Update()
    {
        UpdateNPCList();

        activeNPC = spawnedNPCs.Count;

        if (initialSpawning ||
            zones.Count == 0 ||
            activeNPC >= maximumNPC)
        {
            return;
        }

        spawnTimer += Time.deltaTime;

        if (spawnTimer >=
            Mathf.Max(0.1f, spawnInterval))
        {
            spawnTimer = 0f;

            SpawnFromAvailableZone();
        }
    }

    private void CollectTrafficZones()
    {
        zones.Clear();

        if (trafficZonesRoot == null)
            return;

        foreach (Transform zoneObject
                 in trafficZonesRoot)
        {
            if (!zoneObject.gameObject.activeInHierarchy)
                continue;

            Transform pointA =
                zoneObject.Find("Point_A");

            Transform pointB =
                zoneObject.Find("Point_B");

            Transform routesAtoB =
                zoneObject.Find("Routes_A_to_B");

            Transform routesBtoA =
                zoneObject.Find("Routes_B_to_A");

            // Lewati zona kosong atau belum selesai.
            if (pointA == null ||
                pointB == null ||
                routesAtoB == null ||
                routesBtoA == null)
            {
                continue;
            }

            TrafficZone zone = new TrafficZone
            {
                zoneName = zoneObject.name,
                usesSidewalkExtension = sidewalkRouteExtensions != null &&
                    System.Array.IndexOf(sidewalkRouteExtensions, zoneObject) >= 0,
                isStarterSidewalk = starterSidewalkZones != null &&
                    System.Array.IndexOf(starterSidewalkZones, zoneObject) >= 0
            };

            zone.routesAtoB =
                CollectRoutes(
                    routesAtoB,
                    pointA,
                    pointB
                );

            zone.routesBtoA =
                CollectRoutes(
                    routesBtoA,
                    pointB,
                    pointA
                );

            if (zone.routesAtoB.Count == 0 ||
                zone.routesBtoA.Count == 0)
            {
                continue;
            }

            zones.Add(zone);
        }

        detectedZones = zones.Count;

        Debug.Log(
            "Traffic Zone terdeteksi: " +
            detectedZones,
            this
        );
    }

    private List<Transform[]> CollectRoutes(
        Transform routesParent,
        Transform startPoint,
        Transform endPoint)
    {
        List<Transform[]> routes =
            new List<Transform[]>();

        if (routesParent.Find("Route_Direct") != null)
        {
            routes.Add(new[] { startPoint, endPoint });
            return routes;
        }

        foreach (Transform routeObject
                 in routesParent)
        {
            if (routeObject.childCount == 0)
                continue;

            List<Transform> route =
                new List<Transform>();

            // Titik awal dimasukkan otomatis.
            route.Add(startPoint);

            // Mengambil waypoint berdasarkan
            // urutan Hierarchy.
            foreach (Transform waypoint
                     in routeObject)
            {
                route.Add(waypoint);
            }

            // Titik akhir dimasukkan otomatis.
            route.Add(endPoint);

            routes.Add(route.ToArray());
        }

        return routes;
    }

    private IEnumerator CollectCityZones()
    {
        NavMeshTriangulation mesh = NavMesh.CalculateTriangulation();
        var cells = new HashSet<Vector2Int>();
        var path = new NavMeshPath();
        float spacing = Mathf.Max(5f, cityZoneSpacing);
        int limit = Mathf.Max(1, maximumCityZones);
        NavMeshQueryFilter filter = SpawnFilter;

        // Mulai dari berbagai bagian NavMesh sebelum mengisi sela-selanya.
        int triangleCount = mesh.indices.Length / 3;
        int initialStride = Mathf.NextPowerOfTwo(Mathf.Max(1, triangleCount));
        for (int stride = initialStride;
             stride > 0 && cells.Count < limit; stride /= 2)
        {
            int first = stride == initialStride ? 0 : stride;
            int checkedTriangles = 0;
            for (int triangle = first; triangle < triangleCount && cells.Count < limit;
                 triangle += stride * 2)
            {
                if (++checkedTriangles % 64 == 0)
                    yield return null;

                int index = triangle * 3;
                Vector3 center = (mesh.vertices[mesh.indices[index]] +
                    mesh.vertices[mesh.indices[index + 1]] +
                    mesh.vertices[mesh.indices[index + 2]]) / 3f;
                var cell = new Vector2Int(Mathf.FloorToInt(center.x / spacing),
                    Mathf.FloorToInt(center.z / spacing));

                if (cells.Contains(cell) ||
                    !NavMesh.SamplePosition(center, out NavMeshHit start, sampleDistance, filter))
                    continue;

                for (int direction = 0; direction < 8; direction++)
                {
                    Vector3 offset = Quaternion.Euler(0f, direction * 45f, 0f) *
                        Vector3.forward * (spacing * 0.45f);
                    if (!NavMesh.SamplePosition(start.position + offset, out NavMeshHit end,
                            spacing * 0.25f, filter) ||
                        (end.position - start.position).sqrMagnitude < 16f ||
                        !NavMesh.CalculatePath(start.position, end.position, filter, path) ||
                        path.status != NavMeshPathStatus.PathComplete)
                        continue;

                    string zoneName = $"City_{cell.x}_{cell.y}";
                    Transform pointA = CreateCityWaypoint(zoneName + "_A", start.position);
                    Transform pointB = CreateCityWaypoint(zoneName + "_B", end.position);
                    var zone = new TrafficZone
                    {
                        zoneName = zoneName,
                        useEndpointSpawn = true
                    };
                    zone.routesAtoB.Add(new[] { pointA, pointB });
                    zone.routesBtoA.Add(new[] { pointB, pointA });
                    zones.Add(zone);
                    cells.Add(cell);
                    break;
                }
            }
        }

        detectedZones = zones.Count;
        Debug.Log($"NPCSpawner: {cells.Count} zona tambahan dari NavMesh kota.", this);
    }

    private Transform CreateCityWaypoint(string name, Vector3 position)
    {
        var point = new GameObject(name).transform;
        point.SetParent(setupContainer, false);
        point.position = position;
        return point;
    }


    private void SpawnFromAvailableZone()
    {
        for (int i = 0; i < zones.Count; i++)
        {
            int index =
                (nextZoneIndex + i) % zones.Count;

            TrafficZone zone = zones[index];

            if (GetZoneNPCCount(zone) >= GetZoneLimit(zone))
            {
                continue;
            }

            if (TrySpawnNPC(zone, false))
            {
                nextZoneIndex =
                    (index + 1) % zones.Count;

                return;
            }
        }
    }

    private bool TrySpawnNPC(
        TrafficZone zone,
        bool initialSpawn)
    {
        if (spawnedNPCs.Count >= maximumNPC ||
            GetZoneNPCCount(zone) >= GetZoneLimit(zone))
        {
            return false;
        }

        NavMeshQueryFilter filter = GetZoneFilter(zone);

        NavMeshPath validationPath =
            new NavMeshPath();

        for (int attempt = 0;
             attempt < Mathf.Max(1, spawnAttempts);
             attempt++)
        {
            GameObject selectedPrefab =
                npcPrefabs[
                    Random.Range(
                        0,
                        npcPrefabs.Length
                    )
                ];

            if (selectedPrefab == null)
                continue;

            // Menentukan arah perjalanan NPC.
            bool fromA = attempt % 2 == 0 ? zone.nextFromA : !zone.nextFromA;

            List<Transform[]> primaryRoutes =
                fromA
                ? zone.routesAtoB
                : zone.routesBtoA;

            List<Transform[]> secondaryRoutes =
                fromA
                ? zone.routesBtoA
                : zone.routesAtoB;

            Transform[] selectedRoute =
                primaryRoutes[
                    Random.Range(
                        0,
                        primaryRoutes.Count
                    )
                ];

            Transform[] returnRoute =
                secondaryRoutes[
                    Random.Range(
                        0,
                        secondaryRoutes.Count
                    )
                ];

            Vector3 spawnPosition;

            int startWaypoint = 1;

            if (initialSpawn && !zone.useEndpointSpawn && selectedRoute.Length > 2)
            {
                // NPC awal ditempatkan di antara waypoint,
                // bukan hanya pada Point A atau Point B.
                int segment = Random.Range(
                    0,
                    selectedRoute.Length - 1
                );

                float progress =
                    Random.Range(0.15f, 0.85f);

                spawnPosition = Vector3.Lerp(
                    selectedRoute[segment].position,
                    selectedRoute[segment + 1].position,
                    progress
                );

                startWaypoint = segment + 1;
            }
            else
            {
                // Spawn biasa dimulai dari ujung jalur.
                spawnPosition =
                    selectedRoute[0].position;
            }

            float snapDistance = sidewalkInstance.valid ? Mathf.Min(sampleDistance, 0.45f) : sampleDistance;
            if (sidewalkInstance.valid && selectedRoute.Length == 2 && attempt < spawnAttempts - 2 &&
                NavMesh.SamplePosition(selectedRoute[1].position, out NavMeshHit end, snapDistance, filter) &&
                NavMesh.CalculatePath(spawnPosition, end.position, filter, validationPath) &&
                validationPath.status == NavMeshPathStatus.PathComplete)
            {
                Vector3[] corners = validationPath.corners;
                if (corners.Length > 1)
                {
                    int segment = Random.Range(0, corners.Length - 1);
                    spawnPosition = Vector3.Lerp(corners[segment], corners[segment + 1], Random.Range(0.15f, 0.75f));
                }
            }

            if (!NavMesh.SamplePosition(
                spawnPosition,
                out NavMeshHit hit,
                snapDistance,
                filter))
            {
                continue;
            }

            if (IsSpawnOccupied(hit.position))
                continue;

            // Initial Spawn boleh terlihat oleh kamera.
            if (!initialSpawn &&
                avoidVisibleSpawn &&
                IsVisibleToCamera(hit.position))
            {
                continue;
            }

            Vector3 targetPosition =
                selectedRoute[startWaypoint].position;

            if (!NavMesh.SamplePosition(
                targetPosition,
                out NavMeshHit targetHit,
                snapDistance,
                filter))
            {
                continue;
            }

            // Memastikan NPC dapat mencapai
            // waypoint tujuan pertamanya.
            if (!NavMesh.CalculatePath(
                hit.position,
                targetHit.position,
                filter,
                validationPath) ||
                validationPath.status !=
                NavMeshPathStatus.PathComplete)
            {
                continue;
            }

            if (!sidewalkInstance.valid && selectedRoute.Length == 2 && validationPath.corners.Length != 2)
                continue;

            Vector3[] pathCorners = validationPath.corners;
            Vector3 lookDirection = (pathCorners.Length > 1 ? pathCorners[1] : targetHit.position) - hit.position;

            lookDirection.y = 0f;

            Quaternion rotation =
                lookDirection.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(
                    lookDirection.normalized,
                    Vector3.up
                )
                : selectedRoute[0].rotation;

            if (CreateNPC(
                selectedPrefab,
                hit.position,
                rotation,
                zone,
                selectedRoute,
                returnRoute,
                startWaypoint))
            {
                zone.nextFromA = !fromA;
                return true;
            }
        }

        return false;
    }

    private bool CreateNPC(
        GameObject prefab,
        Vector3 position,
        Quaternion rotation,
        TrafficZone zone,
        Transform[] route,
        Transform[] returnRoute,
        int startWaypoint)
    {
        GameObject npc = Instantiate(
            prefab,
            position,
            rotation,
            setupContainer
        );

        // Konfigurasi NPC sebelum diaktifkan.
        npc.SetActive(false);

        Animator animator =
            npc.GetComponentInChildren<Animator>(true);

        if (animator == null ||
            animator.avatar == null ||
            !animator.avatar.isValid ||
            !animator.avatar.isHuman)
        {
            Debug.LogWarning(
                "Avatar NPC tidak valid: " + prefab.name,
                this
            );

            Destroy(npc);
            return false;
        }

        animator.runtimeAnimatorController =
            animatorController;

        animator.applyRootMotion = false;

        animator.cullingMode =
            AnimatorCullingMode.CullUpdateTransforms;

        NavMeshAgent agent =
            npc.GetComponent<NavMeshAgent>();

        if (agent == null)
        {
            agent =
                npc.AddComponent<NavMeshAgent>();
        }

        float randomSpeed = Random.Range(
            minimumWalkingSpeed,
            maximumWalkingSpeed
        );

        NavMeshQueryFilter filter = GetZoneFilter(zone);
        agent.agentTypeID = filter.agentTypeID;
        agent.areaMask = filter.areaMask;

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
        if (sidewalkInstance.valid)
            agent.autoTraverseOffMeshLink = false;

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

        movement.waypoints = route;
        movement.returnWaypoints = returnRoute;
        movement.requireDirectPath = !sidewalkInstance.valid && route.Length == 2;
        movement.passingSideOffset = sidewalkInstance.valid ? 0.35f : 0f;

        movement.startWaypointIndex =
            startWaypoint;

        movement.walkingSpeed = randomSpeed;
        movement.rotationSpeed = 360f;
        movement.acceleration = 4f;
        movement.arrivalDistance = 0.3f;

        movement.sampleDistance = sidewalkInstance.valid ? Mathf.Min(sampleDistance, 0.45f) : sampleDistance;

        movement.animationSpeed =
            randomSpeed / 1.4f;

        movement.pingPong = true;
        movement.enabled = true;

        // Pindahkan ke NPCSystem sebelum diaktifkan.
        npc.transform.SetParent(transform, true);

        npc.SetActive(true);

        // Memastikan NPC berada pada NavMesh.
        if (!agent.isOnNavMesh)
        {
            if (!agent.Warp(position))
            {
                npc.SetActive(false);
                Destroy(npc);

                return false;
            }
        }

        totalSpawned++;

        npc.name =
            "NPC_Spawned_" +
            totalSpawned.ToString("000");

        spawnedNPCs.Add(new SpawnedNPC
        {
            instance = npc,
            zone = zone,
            spawnTime = Time.time
        });

        lastSpawnedPrefab = prefab.name;
        lastSpawnedZone = zone.zoneName;

        activeNPC = spawnedNPCs.Count;

        return true;
    }

    private NavMeshQueryFilter GetZoneFilter(TrafficZone zone)
    {
        NavMeshQueryFilter filter = SpawnFilter;
        if (zone.usesSidewalkExtension)
        {
            filter.agentTypeID = SidewalkExtensionAgentType;
            filter.areaMask = WalkableAreaMask;
        }
        return filter;
    }

    private int GetZoneLimit(TrafficZone zone) =>
        zone.isStarterSidewalk ? starterSidewalkMaximumNPC : maximumNPCPerZone;

    private int GetInitialCount(TrafficZone zone) =>
        Mathf.Min(zone.isStarterSidewalk ? starterSidewalkInitialNPC : initialNPCPerZone,
            GetZoneLimit(zone));

    private int GetZoneNPCCount(TrafficZone zone)
    {
        int count = 0;

        foreach (SpawnedNPC npc in spawnedNPCs)
        {
            if (npc.instance != null &&
                npc.zone == zone)
            {
                count++;
            }
        }

        return count;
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
             i >= 0;
             i--)
        {
            SpawnedNPC npc = spawnedNPCs[i];

            if (npc.instance == null)
            {
                spawnedNPCs.RemoveAt(i);
                continue;
            }

            // Lifetime 0 berarti NPC tidak memiliki
            // batas waktu keberadaan.
            if (npcLifetime <= 0f)
                continue;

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
