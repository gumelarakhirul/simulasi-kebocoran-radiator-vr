
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

public class NPCVehicleSpawner : MonoBehaviour
{
    [Header("Prefab Mobil")]
    public GameObject[] vehiclePrefabs;

    [Header("Spawn Points")]
    public Transform[] spawnPoints;
    [SerializeField] private Transform playerAreaSpawnPoint;

    [Header("Vehicle Waypoints")]
    public Transform[] waypoints;
    public Transform[] alternateWaypoints;

    [Header("Rute Tanjakan")]
    public Transform uphillSpawnPoint;
    public Transform[] uphillWaypoints;
    [Min(0f)] public float uphillSpawnDistance = 5f;

    [Header("Rute Berlawanan Arah")]
    public Transform route03SpawnPoint;
    public Transform route03SpawnWaypoint;
    public Transform[] route03Waypoints;
    [Min(0f)] public float route03SpawnDistance = 5f;
    [Min(0f)] public float route03SpawnClearance = 5f;

    [Header("Rute Route03 Arah Berlawanan")]
    [Tooltip("Opsional. Jika kosong, spawn runtime dibuat di anchor Waypoint_23 pada VehicleWaypoint_03.")]
    public Transform route03ReverseSpawnPoint;
    [Tooltip("Opsional. Jika kosong, rute dibentuk terbalik dari child VehicleWaypoint_03: Waypoint_23 menuju Waypoint_01 lalu Waypoint_24.")]
    public Transform[] route03ReverseWaypoints;
    [Min(0f)] public float route03ReverseSpawnExclusionDistance = 12f;

    [Header("Pengaturan Spawn")]
    [Min(1)] public int maximumVehicles = 8;
    [Min(0.1f)] public float spawnInterval = 3.5f;
    public bool spawnOnStart = true;
    [Tooltip("Aktifkan hanya jika kendaraan umum memang harus memakai VehicleWaypoints.")]
    public bool spawnGeneralRoute;
    [Min(0f)] public float minimumSpawnClearance = 12f;

    [Header("Distribusi Lalu Lintas")]
    [SerializeField, Min(1)] private int initialDistributedVehicles = 8;
    [SerializeField, Min(0.1f)] private float startupSpawnStagger = 0.75f;
    [SerializeField, Min(0f)] private float minimumPlayerSpawnDistance = 15f;
    [SerializeField, Min(1f)] private float despawnDistanceFromPlayer = 150f;
    [SerializeField] private Transform playerVehicle;

    [Header("Performa NPC")]
    [Tooltip("Pengali kecepatan, akselerasi, dan perlambatan dibanding nilai prefab.")]
    [Range(1f, 1.5f)] public float npcPerformanceMultiplier = 1.4f;

    [Header("Performa Rute VehicleWaypoint_03")]
    [SerializeField, Range(1f, 1.5f)] private float route03SpeedMultiplier = 1.25f;
    [SerializeField, Range(1f, 2f)] private float route03AccelerationMultiplier = 1.6f;
    [SerializeField, Range(1f, 1.5f)] private float route03CornerSpeedMultiplier = 1.2f;
    [SerializeField, Range(1f, 1.5f)] private float route03BrakingDistanceMultiplier = 1.25f;
    [SerializeField, Range(0f, 0.5f)] private float route03InitialSpeedFraction = 0.4f;
    [SerializeField, Range(0f, 0.5f)] private float defaultInitialSpeedFraction = 0.12f;
    [SerializeField, Min(0f)] private float route03WaypointPassLateralTolerance = 8f;
    [SerializeField, Min(0f)] private float opposingRouteSpawnClearance = 20f;

    [Header("Audio Mesin Idle NPC")]
    public AudioClip idleEngineClip;
    [Range(0f, 1f)] public float idleEngineVolume = 0.25f;
    [Min(0.1f)] public float idleAudioMinDistance = 8f;
    [Min(0.1f)] public float idleAudioMaxDistance = 60f;

    [Header("Penyelarasan Waypoint ke Jalan")]
    [SerializeField] private LayerMask roadSurfaceMask = 1 << 6;
    [SerializeField, Min(1f)] private float waypointRayOriginHeight = 30f;
    [SerializeField, Min(1f)] private float waypointRayDistance = 80f;
    [SerializeField, Min(0.1f)] private float waypointSurfaceHeightTolerance = 2f;
    [SerializeField] private float waypointRoadOffset = 0.02f;

    [Header("Status")]
    [SerializeField] private int totalSpawned;

    private List<GameObject> activeVehicles =
        new List<GameObject>();
    private HashSet<NPCVehicleRouteId> conflictWarningsLogged =
        new HashSet<NPCVehicleRouteId>();
    private int trafficCycleIndex;
    private int spawnPointCursor;
    private bool route03SpawnPending;

    private void Start()
    {
        ResolveScenePoints();
        EnsureRoute03ReverseSetup();
        AlignAllRoutesToRoad(false);
        ResolvePlayerVehicle();

        if (vehiclePrefabs == null || vehiclePrefabs.Length == 0)
        {
            Debug.LogWarning(
                "NPCVehicleSpawner: prefab kendaraan belum diisi."
            );
            return;
        }

        bool hasVehiclePrefab = false;
        foreach (GameObject prefab in vehiclePrefabs)
        {
            if (prefab == null)
                continue;

            hasVehiclePrefab = true;
            break;
        }

        if (!hasVehiclePrefab)
        {
            Debug.LogWarning(
                "NPCVehicleSpawner: tidak ada prefab kendaraan yang valid.",
                this
            );
            return;
        }

        if (spawnOnStart)
            StartCoroutine(DistributedTrafficRoutine());
    }

    private void Update()
    {
        ResolvePlayerVehicle();
        for (int i = activeVehicles.Count - 1; i >= 0; i--)
        {
            GameObject vehicle = activeVehicles[i];
            if (vehicle == null)
            {
                activeVehicles.RemoveAt(i);
                continue;
            }

            NPCVehicleController controller =
                vehicle.GetComponent<NPCVehicleController>();
            if (controller == null || !controller.IsRouteFinished ||
                playerVehicle == null ||
                Vector3.Distance(vehicle.transform.position,
                    playerVehicle.position) <= despawnDistanceFromPlayer)
            {
                continue;
            }

            // Kendaraan dihapus setelah rutenya selesai dan jaraknya sudah
            // cukup jauh agar tidak lenyap dalam jarak pandang user.
            Destroy(vehicle);
            activeVehicles.RemoveAt(i);
        }
    }

    private void ResolvePlayerVehicle()
    {
        if (playerVehicle != null)
            return;

        GameObject playerObject = GameObject.Find("CarVehicleRoot");
        if (playerObject != null)
            playerVehicle = playerObject.transform;
    }

    private void ResolveScenePoints()
    {
        Transform waypointRoot = transform.Find("VehicleWaypoints");
        if (waypointRoot != null && waypointRoot.childCount > 0)
        {
            waypoints = new Transform[waypointRoot.childCount];
            for (int i = 0; i < waypointRoot.childCount; i++)
                waypoints[i] = waypointRoot.GetChild(i);
        }

        Transform alternateWaypointRoot = transform.Find("VehicleWaypoints_02");
        if (alternateWaypointRoot != null && alternateWaypointRoot.childCount > 0)
        {
            alternateWaypoints =
                new Transform[alternateWaypointRoot.childCount];
            for (int i = 0; i < alternateWaypointRoot.childCount; i++)
                alternateWaypoints[i] = alternateWaypointRoot.GetChild(i);

            // Rute alternate dan tanjakan tetap memiliki daftar waypoint
            // terpisah. Rute tanjakan diisi hanya dari root khususnya.
        }

        Transform uphillSpawnRoot = transform.Find("VehicleSpawnPoints_Uphill");
        if (uphillSpawnRoot != null && uphillSpawnRoot.childCount > 0)
            uphillSpawnPoint = uphillSpawnRoot.GetChild(0);

        Transform uphillWaypointRoot = transform.Find("VehicleWaypoints_Uphill");
        if (uphillWaypointRoot != null && uphillWaypointRoot.childCount > 1)
        {
            uphillWaypoints = new Transform[uphillWaypointRoot.childCount];
            for (int i = 0; i < uphillWaypointRoot.childCount; i++)
                uphillWaypoints[i] = uphillWaypointRoot.GetChild(i);
        }
        else
        {
            uphillWaypoints = null;
        }

        Transform route03Root = transform.Find("VehicleWaypoint_03");
        if (route03Root != null && route03Root.childCount > 0)
        {
            route03SpawnWaypoint = route03Root.Find("Waypoint_24");
            List<Transform> drivingWaypoints = new List<Transform>();
            if (route03SpawnWaypoint != null)
                drivingWaypoints.Add(route03SpawnWaypoint);

            for (int i = 0; i < route03Root.childCount; i++)
            {
                Transform point = route03Root.GetChild(i);
                if (point != route03SpawnWaypoint &&
                    !point.name.StartsWith("Waypoint_03_ReverseExtension_"))
                    drivingWaypoints.Add(point);
            }
            route03Waypoints = drivingWaypoints.ToArray();
            route03SpawnPoint = route03SpawnWaypoint;

            // Rute utama dimulai dari Waypoint_24, lalu Waypoint_01 dan
            // waypoint lain menurut urutan child. Waypoint_24 tidak diulang
            // lagi di bagian akhir rute.
        }

        Transform route03SpawnRoot = transform.Find("VehicleSpawnPoints_Route03");
        if (route03SpawnRoot != null && route03SpawnRoot.childCount > 0)
        {
            Transform reverseSpawn =
                route03SpawnRoot.Find("SpawnPoint_Route03_Reverse");
            if (reverseSpawn != null)
                route03ReverseSpawnPoint = reverseSpawn;
        }

        // Spawn Route03 mengambil Transform Waypoint_24 langsung. Object spawn
        // lama di VehicleSpawnPoints_Route03 tidak dipakai untuk arah utama.
        route03SpawnPoint = route03SpawnWaypoint;

        Transform spawnRoot = transform.Find("VehicleSpawnPoints");
        if (spawnRoot != null && spawnRoot.childCount > 0)
        {
            playerAreaSpawnPoint = spawnRoot.Find("SpawnPoint_PlayerArea");
            List<Transform> generalSpawnPoints = new List<Transform>();
            for (int i = 0; i < spawnRoot.childCount; i++)
            {
                Transform point = spawnRoot.GetChild(i);
                if (point != playerAreaSpawnPoint)
                    generalSpawnPoints.Add(point);
            }
            spawnPoints = generalSpawnPoints.ToArray();
        }
    }

    private void EnsureRoute03ReverseSetup()
    {
        // Jangan percaya array reverse tersimpan di Inspector: array lama
        // pernah menunjuk VehicleWaypoints. Bentuk ulang selalu dari rute
        // utama yang sudah dibangun khusus dari child VehicleWaypoint_03.
        route03ReverseWaypoints = null;
        if (route03Waypoints != null && route03Waypoints.Length > 1)
        {
            int reverseStart = -1;
            for (int i = 0; route03Waypoints != null &&
                            i < route03Waypoints.Length; i++)
            {
                if (route03Waypoints[i] != null &&
                    route03Waypoints[i].name == "Waypoint_23")
                {
                    reverseStart = i;
                    break;
                }
            }

            if (reverseStart >= 1)
            {
                List<Transform> reverseRoute = new List<Transform>();
                for (int i = reverseStart; i >= 0; i--)
                {
                    if (route03Waypoints[i] != null)
                        reverseRoute.Add(route03Waypoints[i]);
                }

                Transform routeRoot = transform.Find("VehicleWaypoint_03");
                if (routeRoot != null)
                {
                    List<Transform> reverseExtensions =
                        new List<Transform>();
                    for (int i = 0; i < routeRoot.childCount; i++)
                    {
                        Transform child = routeRoot.GetChild(i);
                        if (child != null && child.name.StartsWith(
                            "Waypoint_03_ReverseExtension_"))
                        {
                            reverseExtensions.Add(child);
                        }
                    }

                    reverseExtensions.Sort((left, right) =>
                        string.CompareOrdinal(left.name, right.name));
                    reverseRoute.AddRange(reverseExtensions);
                }

                route03ReverseWaypoints = reverseRoute.ToArray();
            }
        }

        if (route03ReverseWaypoints != null &&
            route03ReverseWaypoints.Length > 1 &&
            route03ReverseWaypoints[0] != null)
        {
            if (route03ReverseSpawnPoint == null)
            {
                GameObject runtimeSpawn = new GameObject(
                    "SpawnPoint_Route03_Reverse_Runtime");
                runtimeSpawn.transform.SetParent(transform, true);
                route03ReverseSpawnPoint = runtimeSpawn.transform;
            }

            Vector3 spawnPosition = route03ReverseWaypoints[0].position;
            Vector3 spawnForward =
                route03ReverseWaypoints[1].position - spawnPosition;
            spawnForward.y = 0f;
            route03ReverseSpawnPoint.SetPositionAndRotation(
                spawnPosition,
                spawnForward.sqrMagnitude > 0.001f
                    ? Quaternion.LookRotation(spawnForward.normalized, Vector3.up)
                    : Quaternion.identity
            );
        }
    }

    [ContextMenu("Raycast Align Vehicle Waypoints To Road")]
    private void AlignSceneWaypointsToRoad()
    {
        ResolveScenePoints();
        AlignAllRoutesToRoad(true);
    }

    private void AlignAllRoutesToRoad(bool recordUndo)
    {
        Physics.SyncTransforms();
        int missed = 0;
        int aligned = AlignRouteToRoad(waypoints, recordUndo, ref missed);
        aligned += AlignRouteToRoad(alternateWaypoints, recordUndo, ref missed);
        aligned += AlignRouteToRoad(uphillWaypoints, recordUndo, ref missed);
        aligned += AlignRouteToRoad(route03Waypoints, recordUndo, ref missed);
        if (route03SpawnWaypoint != null)
            aligned += AlignRouteToRoad(
                new Transform[] { route03SpawnWaypoint },
                recordUndo,
                ref missed);
        aligned += AlignRouteToRoad(route03ReverseWaypoints, recordUndo, ref missed);

        Debug.Log(
            "Waypoint raycast selesai: " + aligned + " titik mengikuti layer Ground.",
            this
        );
        if (missed > 0)
        {
            Debug.LogWarning(
                missed + " waypoint tidak menemukan collider Ground; Y-nya dipertahankan.",
                this
            );
        }
    }

    private int AlignRouteToRoad(
        Transform[] route,
        bool recordUndo,
        ref int missed
    )
    {
        if (route == null || route.Length == 0)
            return 0;

        int mask = roadSurfaceMask.value;
        if (mask == 0)
            mask = LayerMask.GetMask("Ground");

        if (mask == 0)
        {
            Debug.LogWarning("Layer Ground tidak tersedia; waypoint tidak diubah.", this);
            return 0;
        }

        int aligned = 0;
        float rayHeight = Mathf.Max(30f, waypointRayOriginHeight);
        float rayDistance = Mathf.Max(80f, waypointRayDistance);
        foreach (Transform point in route)
        {
            if (point == null)
                continue;

            Vector3 position = point.position;
            Vector3 rayOrigin = position + Vector3.up * rayHeight;
            RaycastHit[] hits = Physics.RaycastAll(
                    rayOrigin,
                    Vector3.down,
                    rayDistance,
                    mask,
                    QueryTriggerInteraction.Ignore);
            RaycastHit bestHit = default(RaycastHit);
            float bestHeightDifference = float.PositiveInfinity;
            float maxHeightDifference = Mathf.Max(
                0.1f,
                waypointSurfaceHeightTolerance
            );
            foreach (RaycastHit hit in hits)
            {
                float heightDifference = Mathf.Abs(hit.point.y - position.y);
                if (heightDifference <= maxHeightDifference &&
                    heightDifference < bestHeightDifference)
                {
                    bestHit = hit;
                    bestHeightDifference = heightDifference;
                }
            }

            if (bestHeightDifference == float.PositiveInfinity)
            {
                missed++;
                continue;
            }

            if (recordUndo)
            {
#if UNITY_EDITOR
                Undo.RecordObject(point, "Align Vehicle Waypoint To Road");
#endif
            }

            point.position = new Vector3(
                position.x,
                bestHit.point.y + waypointRoadOffset,
                position.z
            );

#if UNITY_EDITOR
            if (recordUndo)
            {
                EditorUtility.SetDirty(point);
                EditorSceneManager.MarkSceneDirty(point.gameObject.scene);
            }
#endif
            aligned++;
        }

        return aligned;
    }

    private IEnumerator SpawnRoutine()
    {
        yield return new WaitForSeconds(GetInitialSpawnDelay());

        while (true)
        {
            activeVehicles.RemoveAll(
                vehicle => vehicle == null
            );

            if (activeVehicles.Count < maximumVehicles)
            {
                SpawnVehicle();
            }

            yield return new WaitForSeconds(GetRandomSpawnInterval());
        }
    }

    private IEnumerator UphillSpawnRoutine()
    {
        yield return new WaitForSeconds(GetInitialSpawnDelay());

        while (true)
        {
            activeVehicles.RemoveAll(vehicle => vehicle == null);

            if (activeVehicles.Count < maximumVehicles)
                SpawnVehicle(true);

            yield return new WaitForSeconds(GetRandomSpawnInterval());
        }
    }

    private IEnumerator Route03SpawnRoutine()
    {
        yield return new WaitForSeconds(GetInitialSpawnDelay());

        while (true)
        {
            activeVehicles.RemoveAll(vehicle => vehicle == null);

            if (activeVehicles.Count < maximumVehicles)
                SpawnVehicle(false, true);

            yield return new WaitForSeconds(GetRandomSpawnInterval());
        }
    }

    private IEnumerator Route03ReverseSpawnRoutine()
    {
        yield return new WaitForSeconds(GetInitialSpawnDelay());

        while (true)
        {
            activeVehicles.RemoveAll(vehicle => vehicle == null);

            if (activeVehicles.Count < maximumVehicles)
                SpawnVehicle(false, false, true);

            yield return new WaitForSeconds(GetRandomSpawnInterval());
        }
    }

    private IEnumerator DistributedTrafficRoutine()
    {
        yield return new WaitForSeconds(Random.Range(0.35f, 0.75f));

        int startupTarget = Mathf.Min(
            Mathf.Max(1, initialDistributedVehicles),
            Mathf.Max(1, maximumVehicles)
        );
        if (activeVehicles.Count < startupTarget && spawnGeneralRoute)
            SpawnVehicle();
        yield return new WaitForSeconds(startupSpawnStagger);

        if (activeVehicles.Count < startupTarget && spawnGeneralRoute)
            SpawnVehicle(false, false, false, false, 0, true);
        yield return new WaitForSeconds(startupSpawnStagger);

        if (activeVehicles.Count < startupTarget)
            SpawnVehicle(false, true);
        yield return new WaitForSeconds(startupSpawnStagger);

        if (activeVehicles.Count < startupTarget)
            SpawnVehicle(false, false, true);
        yield return new WaitForSeconds(startupSpawnStagger);

        if (activeVehicles.Count < startupTarget)
            SpawnVehicle(true);
        yield return new WaitForSeconds(startupSpawnStagger);

        if (activeVehicles.Count < startupTarget && waypoints != null)
        {
            SpawnVehicle(
                false,
                false,
                false,
                false,
                waypoints.Length / 2
            );
        }
        yield return new WaitForSeconds(startupSpawnStagger);

        if (activeVehicles.Count < startupTarget &&
            alternateWaypoints != null)
        {
            SpawnVehicle(
                false,
                false,
                false,
                true,
                alternateWaypoints.Length / 2
            );
        }
        yield return new WaitForSeconds(startupSpawnStagger);

        if (activeVehicles.Count < startupTarget && uphillWaypoints != null)
        {
            SpawnVehicle(
                true,
                false,
                false,
                false,
                uphillWaypoints.Length / 2
            );
        }

        while (true)
        {
            activeVehicles.RemoveAll(vehicle => vehicle == null);
            if (activeVehicles.Count < maximumVehicles)
                SpawnNextDistributedVehicle();

            yield return new WaitForSeconds(GetRandomSpawnInterval());
        }
    }

    private bool SpawnNextDistributedVehicle()
    {
        // Jika titik tetap Waypoint_24 sempat tertutup kendaraan lain, coba
        // rute ini lagi pada siklus berikutnya sebelum memilih rute lain.
        if (route03SpawnPending && route03Waypoints != null &&
            SpawnVehicle(false, true))
        {
            return true;
        }

        for (int attempt = 0; attempt < 6; attempt++)
        {
            int routeChoice = trafficCycleIndex++ % 6;
            bool spawned;
            switch (routeChoice)
            {
                case 0:
                    spawned = spawnGeneralRoute && waypoints != null &&
                        SpawnVehicle(false, false, false, false, 0, true);
                    break;
                case 1:
                    spawned = spawnGeneralRoute && waypoints != null &&
                        SpawnVehicle(
                            false, false, false, false,
                            GetDistributedRouteIndex(waypoints));
                    break;
                case 2:
                    spawned = alternateWaypoints != null &&
                        SpawnVehicle(
                            false, false, false, true,
                            GetDistributedRouteIndex(alternateWaypoints));
                    break;
                case 3:
                    spawned = uphillWaypoints != null &&
                        SpawnVehicle(
                            true, false, false, false,
                            GetDistributedRouteIndex(uphillWaypoints));
                    break;
                case 4:
                    spawned = route03Waypoints != null &&
                        SpawnVehicle(false, true);
                    break;
                default:
                    spawned = route03ReverseWaypoints != null &&
                        SpawnVehicle(false, false, true);
                    break;
            }

            if (spawned)
                return true;
        }

        return false;
    }

    private int GetDistributedRouteIndex(Transform[] route)
    {
        if (route == null || route.Length < 3)
            return 0;

        int section = (trafficCycleIndex / 6) % 3;
        int index = Mathf.RoundToInt(
            Mathf.Lerp(1f, route.Length - 2f, (section + 1) / 4f)
        );
        return Mathf.Clamp(index, 1, route.Length - 2);
    }

    private float GetInitialSpawnDelay()
    {
        return Random.Range(0.25f, Mathf.Max(0.5f, spawnInterval));
    }

    private float GetRandomSpawnInterval()
    {
        return Mathf.Max(0.1f, spawnInterval * Random.Range(0.85f, 1.15f));
    }

    private bool SpawnVehicle(
        bool uphillRoute = false,
        bool route03 = false,
        bool route03Reverse = false,
        bool alternateRoute = false,
        int routeStartIndex = 0,
        bool playerAreaSpawn = false)
    {
        Transform[] selectedRoute = route03Reverse
            ? route03ReverseWaypoints
            : route03
                ? route03Waypoints
                : uphillRoute
                    ? uphillWaypoints
                    : alternateRoute ? alternateWaypoints : waypoints;
        int selectedStartIndex = route03
            ? 0
            : route03Reverse ? 1
            : playerAreaSpawn
                ? FindWaypointIndexByName(selectedRoute, "Waypoint_04")
                : routeStartIndex;

        if ((route03 || route03Reverse) &&
            !IsRoute03WaypointRoute(selectedRoute))
        {
            Debug.LogError(
                "Spawn Route03 dibatalkan: seluruh waypoint wajib merupakan child langsung VehicleWaypoint_03.",
                this
            );
            return false;
        }

        if (selectedRoute == null || selectedRoute.Length < 2)
            return false;

        NPCVehicleRouteId selectedRouteId = route03
            ? NPCVehicleRouteId.VehicleWaypoint03Forward
            : route03Reverse
                ? NPCVehicleRouteId.VehicleWaypoint03Reverse
                : uphillRoute
                    ? NPCVehicleRouteId.Uphill
                    : alternateRoute
                        ? NPCVehicleRouteId.Alternate
                        : NPCVehicleRouteId.Main;
        if (!IsRouteOwnedByExpectedRoot(selectedRoute, selectedRouteId))
        {
            Debug.LogError(
                "NPCVehicleSpawner: spawn dibatalkan karena daftar waypoint " +
                selectedRouteId + " berisi waypoint dari root rute lain.",
                this
            );
            return false;
        }

        GameObject selectedPrefab = GetRandomValidPrefab();
        Transform spawnPoint = null;
        Vector3 spawnPosition = Vector3.zero;
        Quaternion spawnRotation = Quaternion.identity;
        bool validSpawn;

        if (route03)
        {
            validSpawn = TryGetRoute03SpawnPose(
                route03SpawnWaypoint,
                route03Waypoints,
                route03SpawnClearance,
                out spawnPosition,
                out spawnRotation
            );
        }
        else if (route03Reverse)
        {
            spawnPoint = PrepareRoute03ReverseSpawnPoint(
                route03ReverseSpawnPoint,
                route03ReverseWaypoints,
                route03ReverseSpawnExclusionDistance,
                route03SpawnClearance);
            validSpawn = spawnPoint != null;
            if (validSpawn)
            {
                spawnPosition = spawnPoint.position;
                spawnRotation = spawnPoint.rotation;
            }
        }
        else if (playerAreaSpawn)
        {
            validSpawn = TryGetPlayerAreaSpawnPose(
                selectedRoute,
                selectedStartIndex,
                out spawnPosition,
                out spawnRotation
            );
        }
        else if (selectedStartIndex > 0)
        {
            validSpawn = TryGetRouteSectionSpawnPose(
                selectedRoute,
                selectedStartIndex,
                out spawnPosition,
                out spawnRotation
            );
        }
        else
        {
            spawnPoint = uphillRoute
                    ? PrepareDedicatedSpawnPoint(
                        uphillSpawnPoint,
                        uphillWaypoints,
                        uphillSpawnDistance)
                    : GetNearestValidSpawnPoint(
                        selectedRoute[0].position);
            validSpawn = spawnPoint != null;
            if (validSpawn)
            {
                spawnPosition = spawnPoint.position;
                Vector3 toFirstWaypoint = selectedRoute[0].position -
                    spawnPosition;
                toFirstWaypoint.y = 0f;
                if (toFirstWaypoint.sqrMagnitude > 0.001f)
                    spawnRotation = Quaternion.LookRotation(
                        toFirstWaypoint.normalized,
                        Vector3.up
                    );
                else
                    spawnRotation = spawnPoint.rotation;
            }
        }

        if (selectedPrefab == null || !validSpawn)
        {
            if (selectedPrefab == null)
            {
                Debug.LogWarning(
                    "NPCVehicleSpawner: tidak ada prefab kendaraan yang valid untuk rute " +
                    selectedRouteId + ".",
                    this
                );
            }
            return false;
        }

        if (HasOpposingVehicleOnSharedLane(
                selectedRouteId,
                spawnPosition,
                out string opposingVehicle,
                out float opposingDistance))
        {
            if (route03)
                route03SpawnPending = true;
            if (conflictWarningsLogged.Add(selectedRouteId))
            {
                Debug.Log(
                    "NPCVehicleSpawner: spawn " + selectedRouteId +
                    " ditunda; kendaraan lawan " + opposingVehicle +
                    " berada " + opposingDistance.ToString("F1") +
                    " m dari titik spawn.",
                    this
                );
            }
            return false;
        }

        // Prefab mobil di scene memakai koreksi orientasi sumbu X/Z dari model
        // impor. Rotation argumen Instantiate mengganti rotasi root sepenuhnya,
        // jadi ambil koreksi X/Z prefab lalu gabungkan dengan arah spawn.
        Vector3 prefabEuler = selectedPrefab.transform.rotation.eulerAngles;
        Quaternion modelCorrection = Quaternion.Euler(
            prefabEuler.x,
            0f,
            prefabEuler.z
        );
        GameObject newVehicle = Instantiate(
            selectedPrefab,
            spawnPosition,
            spawnRotation * modelCorrection
        );

        EnsureVehiclePhysics(newVehicle);

        if (!newVehicle.activeSelf)
            newVehicle.SetActive(true);

        ConfigureIdleEngineAudio(newVehicle);

        NPCVehicleController controller =
            newVehicle.GetComponent<NPCVehicleController>();

        if (controller == null)
        {
            controller =
                newVehicle.AddComponent<NPCVehicleController>();
        }

        controller.waypoints = selectedRoute;
        controller.loopRoute = false;
        controller.stopAtSharpCorners = !(route03 || route03Reverse);
        controller.waypointPassLateralTolerance = route03 || route03Reverse
            ? Mathf.Max(0f, route03WaypointPassLateralTolerance)
            : 0f;
        controller.startWaypointIndex = selectedStartIndex;
        controller.routeId = selectedRouteId;
        controller.initialSpeedFraction = route03 || route03Reverse
            ? Mathf.Clamp(route03InitialSpeedFraction, 0f, 0.5f)
            : Mathf.Clamp(defaultInitialSpeedFraction, 0f, 0.5f);
        float performanceMultiplier = Mathf.Clamp(
            npcPerformanceMultiplier,
            1f,
            1.5f
        );
        controller.speed = Mathf.Max(controller.speed, 10f) *
            performanceMultiplier;
        controller.acceleration = Mathf.Max(controller.acceleration, 4.5f) *
            performanceMultiplier;
        controller.cornerSpeed = Mathf.Max(controller.cornerSpeed, 5f) *
            Mathf.Lerp(1f, performanceMultiplier, 0.5f);
        controller.deceleration = Mathf.Max(controller.deceleration, 6f) *
            performanceMultiplier;
        controller.brakingDistance = Mathf.Max(controller.brakingDistance, 12f) *
            performanceMultiplier;
        if (route03 || route03Reverse)
        {
            controller.speed *= Mathf.Clamp(route03SpeedMultiplier, 1f, 1.5f);
            controller.acceleration *= Mathf.Clamp(
                route03AccelerationMultiplier,
                1f,
                2f
            );
            controller.cornerSpeed *= Mathf.Clamp(
                route03CornerSpeedMultiplier,
                1f,
                1.5f
            );
            controller.brakingDistance *= Mathf.Clamp(
                route03BrakingDistanceMultiplier,
                1f,
                1.5f
            );
        }
        controller.lookAheadDistance = Mathf.Max(controller.lookAheadDistance, 8f);
        controller.rotationSpeed = Mathf.Min(controller.rotationSpeed, 60f);
        if (selectedPrefab.name.Contains("NPC_Car_03"))
        {
            // Sumbu depan model Hilux berlawanan dengan arah +Z controller.
            controller.modelForwardYawOffset = 180f;
        }
        else if (selectedPrefab.name.Contains("NPC_Car_04"))
        {
            // Model Crown menghadap menyamping terhadap arah sumbu jalur.
            controller.modelForwardYawOffset = 270f;
        }
        else if (selectedPrefab.name.Contains("NPC_Car_05"))
        {
            // Model Offroad sudah menghadap sumbu jalur setelah koreksi impor.
            controller.modelForwardYawOffset = 0f;
        }
        else
        {
            controller.modelForwardYawOffset = 0f;
        }

        // Prefab dapat menyimpan controller dalam keadaan disabled. Pastikan
        // rute dan semua parameter sudah terpasang sebelum lifecycle mulai.
        controller.enabled = true;
        controller.InitializeForSpawn();

        activeVehicles.Add(newVehicle);
        if (route03)
            route03SpawnPending = false;
        conflictWarningsLogged.Remove(selectedRouteId);
        totalSpawned++;

        Debug.Log(
            "Mobil NPC berhasil spawn: " + newVehicle.name +
            " pada rute " + selectedRouteId +
            " pada posisi " + spawnPosition +
            " dengan kecepatan maksimum " + controller.speed.ToString("F1") + " m/s" +
            (route03
                ? " dari " + route03SpawnWaypoint.name +
                  " di parent " + route03SpawnWaypoint.parent.name
                : "") +
            " dengan " + selectedRoute.Length + " waypoint" +
            (route03 && selectedRoute.Length > 1
                ? "; target pertama " + selectedRoute[1].name
                : "") +
            (uphillRoute ? " pada rute tanjakan" :
                route03 ? " pada rute VehicleWaypoint_03" :
                route03Reverse ? " pada rute reverse VehicleWaypoint_03" :
                alternateRoute ? " pada rute VehicleWaypoints_02" :
                " pada rute VehicleWaypoints"),
            newVehicle
        );
        return true;
    }

    private bool TryGetRouteSectionSpawnPose(
        Transform[] route,
        int targetIndex,
        out Vector3 position,
        out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        if (route == null || route.Length < 2)
            return false;

        targetIndex = Mathf.Clamp(targetIndex, 1, route.Length - 1);
        Transform previous = route[targetIndex - 1];
        Transform target = route[targetIndex];
        if (previous == null || target == null)
            return false;

        position = previous.position;
        Vector3 direction = target.position - position;
        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.001f ||
            !IsSpawnPositionClear(position))
        {
            return false;
        }

        rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        return IsSpawnPoseClearOfPlayer(position);
    }

    private bool TryGetPlayerAreaSpawnPose(
        Transform[] route,
        int targetIndex,
        out Vector3 position,
        out Quaternion rotation)
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        if (playerAreaSpawnPoint == null || route == null ||
            targetIndex < 0 || targetIndex >= route.Length ||
            route[targetIndex] == null)
        {
            return false;
        }

        position = playerAreaSpawnPoint.position;
        Vector3 direction = route[targetIndex].position - position;
        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.001f ||
            !IsSpawnPositionClear(position))
        {
            return false;
        }

        rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        return true;
    }

    private static int FindWaypointIndexByName(
        Transform[] route,
        string waypointName)
    {
        if (route != null)
        {
            for (int i = 0; i < route.Length; i++)
            {
                if (route[i] != null && route[i].name == waypointName)
                    return i;
            }
        }

        return 0;
    }

    private bool IsSpawnPoseClearOfPlayer(Vector3 position)
    {
        return playerVehicle == null ||
               Vector3.Distance(position, playerVehicle.position) >=
                   minimumPlayerSpawnDistance;
    }

    private bool IsRoute03WaypointRoute(Transform[] route)
    {
        Transform expectedRoot = transform.Find("VehicleWaypoint_03");
        if (expectedRoot == null || route == null || route.Length < 2)
            return false;

        HashSet<Transform> uniqueWaypoints = new HashSet<Transform>();
        foreach (Transform waypoint in route)
        {
            if (waypoint == null || waypoint.parent != expectedRoot ||
                !uniqueWaypoints.Add(waypoint))
                return false;
        }

        return true;
    }

    private bool IsRouteOwnedByExpectedRoot(
        Transform[] route,
        NPCVehicleRouteId routeId)
    {
        string rootName;
        switch (routeId)
        {
            case NPCVehicleRouteId.Alternate:
                rootName = "VehicleWaypoints_02";
                break;
            case NPCVehicleRouteId.Uphill:
                rootName = "VehicleWaypoints_Uphill";
                break;
            case NPCVehicleRouteId.VehicleWaypoint03Forward:
            case NPCVehicleRouteId.VehicleWaypoint03Reverse:
                return IsRoute03WaypointRoute(route);
            default:
                rootName = "VehicleWaypoints";
                break;
        }

        Transform expectedRoot = transform.Find(rootName);
        if (expectedRoot == null || route == null || route.Length < 2)
            return false;

        HashSet<Transform> uniqueWaypoints = new HashSet<Transform>();
        foreach (Transform waypoint in route)
        {
            if (waypoint == null || waypoint.parent != expectedRoot ||
                !uniqueWaypoints.Add(waypoint))
            {
                return false;
            }
        }

        return true;
    }

    private bool HasOpposingVehicleOnSharedLane(
        NPCVehicleRouteId routeId,
        Vector3 spawnPosition,
        out string blockingVehicle,
        out float nearestDistance)
    {
        blockingVehicle = string.Empty;
        nearestDistance = float.PositiveInfinity;
        bool conflictsWithMain = routeId == NPCVehicleRouteId.Uphill;
        bool conflictsWithUphill = routeId == NPCVehicleRouteId.Main;
        bool conflictsWithRoute03Forward =
            routeId == NPCVehicleRouteId.VehicleWaypoint03Reverse;
        bool conflictsWithRoute03Reverse =
            routeId == NPCVehicleRouteId.VehicleWaypoint03Forward;

        foreach (GameObject vehicle in activeVehicles)
        {
            if (vehicle == null)
                continue;

            NPCVehicleController controller =
                vehicle.GetComponent<NPCVehicleController>();
            if (controller == null)
                continue;

            bool opposingRoute = (conflictsWithMain &&
                    controller.routeId == NPCVehicleRouteId.Main) ||
                (conflictsWithUphill &&
                    controller.routeId == NPCVehicleRouteId.Uphill) ||
                (conflictsWithRoute03Forward &&
                    controller.routeId ==
                        NPCVehicleRouteId.VehicleWaypoint03Forward) ||
                (conflictsWithRoute03Reverse &&
                    controller.routeId ==
                        NPCVehicleRouteId.VehicleWaypoint03Reverse);
            if (opposingRoute)
            {
                Vector3 offset = vehicle.transform.position - spawnPosition;
                offset.y = 0f;
                float distance = offset.magnitude;
                if (distance <= Mathf.Max(0f, opposingRouteSpawnClearance) &&
                    distance < nearestDistance)
                {
                    blockingVehicle = vehicle.name;
                    nearestDistance = distance;
                }
            }
        }

        return !string.IsNullOrEmpty(blockingVehicle);
    }

    private void ConfigureIdleEngineAudio(GameObject vehicle)
    {
        if (vehicle == null || idleEngineClip == null)
            return;

        AudioSource idleSource = null;
        AudioSource[] existingSources =
            vehicle.GetComponentsInChildren<AudioSource>(true);

        foreach (AudioSource source in existingSources)
        {
            if (source != null &&
                (source.clip == idleEngineClip ||
                 source.gameObject.name == "NPC_EngineIdleAudio"))
            {
                idleSource = source;
                break;
            }
        }

        foreach (AudioSource source in existingSources)
        {
            if (source != null && source != idleSource &&
                (source.clip == idleEngineClip ||
                 source.gameObject.name == "NPC_EngineIdleAudio"))
            {
                source.Stop();
                Destroy(source);
            }
        }

        if (idleSource == null)
        {
            Transform audioTransform =
                vehicle.transform.Find("NPC_EngineIdleAudio");
            GameObject audioObject;
            if (audioTransform != null)
            {
                audioObject = audioTransform.gameObject;
            }
            else
            {
                audioObject = new GameObject("NPC_EngineIdleAudio");
                audioObject.transform.SetParent(vehicle.transform, false);
            }

            idleSource = audioObject.AddComponent<AudioSource>();
        }

        idleSource.clip = idleEngineClip;
        idleSource.playOnAwake = false;
        idleSource.loop = true;
        idleSource.volume = Mathf.Clamp01(idleEngineVolume);
        idleSource.spatialBlend = 1f;
        idleSource.minDistance = Mathf.Max(0.1f, idleAudioMinDistance);
        idleSource.maxDistance = Mathf.Max(
            idleSource.minDistance,
            idleAudioMaxDistance
        );
        idleSource.dopplerLevel = 0f;
        idleSource.priority = 180;
        idleSource.rolloffMode = AudioRolloffMode.Logarithmic;

        if (!idleSource.isPlaying)
            idleSource.Play();
    }

    private static void EnsureVehiclePhysics(GameObject vehicle)
    {
        Rigidbody body = vehicle.GetComponent<Rigidbody>();
        if (body == null)
            body = vehicle.AddComponent<Rigidbody>();

        body.mass = 1500f;
        body.linearDamping = 0.05f;
        body.angularDamping = 2f;
        body.useGravity = false;
        body.isKinematic = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

        Collider bodyCollider = vehicle.GetComponent<Collider>();
        if (bodyCollider == null)
        {
            BoxCollider box = vehicle.AddComponent<BoxCollider>();
            FitBodyCollider(vehicle.transform, box);
            bodyCollider = box;
        }

        bodyCollider.isTrigger = false;
    }

    private static void FitBodyCollider(Transform vehicleRoot, BoxCollider box)
    {
        Renderer[] renderers = vehicleRoot.GetComponentsInChildren<Renderer>(true);
        Bounds localBounds = new Bounds();
        bool hasBounds = false;

        foreach (Renderer modelRenderer in renderers)
        {
            if (modelRenderer == null || !modelRenderer.enabled)
                continue;

            Bounds worldBounds = modelRenderer.bounds;
            Vector3 extents = worldBounds.extents;
            for (int corner = 0; corner < 8; corner++)
            {
                Vector3 worldPoint = worldBounds.center + new Vector3(
                    (corner & 1) == 0 ? -extents.x : extents.x,
                    (corner & 2) == 0 ? -extents.y : extents.y,
                    (corner & 4) == 0 ? -extents.z : extents.z
                );
                Vector3 localPoint = vehicleRoot.InverseTransformPoint(worldPoint);
                if (!hasBounds)
                {
                    localBounds = new Bounds(localPoint, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    localBounds.Encapsulate(localPoint);
                }
            }
        }

        Vector3 scale = vehicleRoot.lossyScale;
        float scaleX = Mathf.Max(0.0001f, Mathf.Abs(scale.x));
        float scaleY = Mathf.Max(0.0001f, Mathf.Abs(scale.y));
        float scaleZ = Mathf.Max(0.0001f, Mathf.Abs(scale.z));
        Vector3 worldSize = new Vector3(
            localBounds.size.x * scaleX,
            localBounds.size.y * scaleY,
            localBounds.size.z * scaleZ
        );

        if (!hasBounds || worldSize.sqrMagnitude < 0.01f)
        {
            box.center = Vector3.zero;
            box.size = new Vector3(
                2f / scaleX,
                1.2f / scaleY,
                4.5f / scaleZ
            );
            return;
        }

        Vector3 minimum = localBounds.min;
        Vector3 maximum = localBounds.max;
        minimum.x -= 0.04f / scaleX;
        maximum.x += 0.04f / scaleX;
        // Jangan perluas sisi bawah supaya collider tidak lebih rendah dari
        // batas visual yang dipakai untuk menghitung tinggi kendaraan.
        maximum.y += 0.04f / scaleY;
        minimum.z -= 0.06f / scaleZ;
        maximum.z += 0.06f / scaleZ;
        localBounds.SetMinMax(minimum, maximum);
        box.center = localBounds.center;
        box.size = Vector3.Max(localBounds.size, new Vector3(
            0.5f / scaleX,
            0.5f / scaleY,
            0.8f / scaleZ
        ));
    }

    private Transform PrepareDedicatedSpawnPoint(
        Transform spawnPoint,
        Transform[] route,
        float distanceBeforeStart,
        float spawnClearance = -1f)
    {
        if (spawnPoint == null || route == null ||
            route.Length < 2 || route[0] == null || route[1] == null)
            return null;

        Vector3 direction = route[1].position - route[0].position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return null;

        direction.Normalize();
        Vector3 position = route[0].position -
                           direction * Mathf.Max(0f, distanceBeforeStart);
        position.y = route[0].position.y;
        spawnPoint.SetPositionAndRotation(
            position,
            Quaternion.LookRotation(direction, Vector3.up)
        );

        return IsSpawnPositionClear(position, spawnClearance) ? spawnPoint : null;
    }

    private bool TryGetRoute03SpawnPose(
        Transform spawnWaypoint,
        Transform[] route,
        float spawnClearance,
        out Vector3 position,
        out Quaternion rotation
    )
    {
        position = Vector3.zero;
        rotation = Quaternion.identity;
        Transform expectedRouteRoot = transform.Find("VehicleWaypoint_03");
        if (spawnWaypoint == null ||
            spawnWaypoint.name != "Waypoint_24" ||
            spawnWaypoint.parent != expectedRouteRoot ||
            route == null || route.Length < 2 ||
            route[0] != spawnWaypoint || route[1] == null ||
            route[1].name != "Waypoint_01")
        {
            Debug.LogWarning(
                "Route03 spawn ditolak: sumber harus VehicleWaypoint_03/Waypoint_24 dan tujuan pertama Waypoint_01.",
                this
            );
            return false;
        }

        position = spawnWaypoint.position;
        Vector3 direction = route[1].position - position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return false;

        rotation = Quaternion.LookRotation(direction.normalized, Vector3.up);

        if (!IsSpawnPoseClearOfPlayer(position))
        {
            route03SpawnPending = true;
            if (conflictWarningsLogged.Add(
                    NPCVehicleRouteId.VehicleWaypoint03Forward))
            {
                Debug.LogWarning(
                    "Spawn Route03 di VehicleWaypoint_03/Waypoint_24 ditunda karena terlalu dekat dengan mobil user.",
                    this
                );
            }
            return false;
        }

        float clearance = Mathf.Max(0f, spawnClearance);
        foreach (GameObject vehicle in activeVehicles)
        {
            if (vehicle == null)
                continue;

            float distance = Vector3.Distance(vehicle.transform.position, position);
            if (distance < clearance)
            {
                route03SpawnPending = true;
                if (conflictWarningsLogged.Add(
                        NPCVehicleRouteId.VehicleWaypoint03Forward))
                {
                    Debug.LogWarning(
                        "Spawn Route03 di VehicleWaypoint_03/Waypoint_24 ditunda karena " +
                        vehicle.name + " masih berjarak " + distance.ToString("F1") +
                        " m dari titik spawn. Rute akan dicoba kembali.",
                        this
                    );
                }
                return false;
            }
        }

        if (!IsRoute03SpawnPositionClear(position, rotation))
        {
            route03SpawnPending = false;
            Debug.LogWarning(
                "Spawn Route03 di VehicleWaypoint_03/Waypoint_24 ditolak karena collider lingkungan menghalangi posisi mobil.",
                this
            );
            return false;
        }

        return true;
    }

    private Transform PrepareRoute03ReverseSpawnPoint(
        Transform spawnPoint,
        Transform[] route,
        float exclusionDistance,
        float spawnClearance)
    {
        if (spawnPoint == null || route == null ||
            route.Length < 2 || route[0] == null || route[1] == null)
        {
            return null;
        }

        Transform routeRoot = transform.Find("VehicleWaypoint_03");
        Transform[] forbiddenWaypoints = routeRoot == null
            ? new Transform[0]
            : new Transform[]
            {
                routeRoot.Find("Waypoint_24"),
                routeRoot.Find("Waypoint_01"),
                routeRoot.Find("Waypoint_02")
            };
        float exclusionSqr = Mathf.Max(0f, exclusionDistance);
        exclusionSqr *= exclusionSqr;
        foreach (Transform forbidden in forbiddenWaypoints)
        {
            if (forbidden == null)
                continue;

            Vector3 offset = spawnPoint.position - forbidden.position;
            offset.y = 0f;
            if (offset.sqrMagnitude <= exclusionSqr)
            {
                Debug.LogWarning(
                    "Spawn Route03 arah berlawanan ditolak karena terlalu dekat dengan " + forbidden.name + ".",
                    this
                );
                return null;
            }
        }

        Vector3 position = spawnPoint.position;
        int roadMask = roadSurfaceMask.value != 0
            ? roadSurfaceMask.value
            : LayerMask.GetMask("Ground");
        RaycastHit[] roadHits = roadMask == 0
            ? new RaycastHit[0]
            : Physics.RaycastAll(
                position + Vector3.up * Mathf.Max(30f, waypointRayOriginHeight),
                Vector3.down,
                Mathf.Max(80f, waypointRayDistance),
                roadMask,
                QueryTriggerInteraction.Ignore);
        float closestHeightDifference = float.PositiveInfinity;
        float roadHeight = position.y;
        foreach (RaycastHit roadHit in roadHits)
        {
            float difference = Mathf.Abs(roadHit.point.y - position.y);
            if (difference <= waypointSurfaceHeightTolerance &&
                difference < closestHeightDifference)
            {
                roadHeight = roadHit.point.y;
                closestHeightDifference = difference;
            }
        }
        if (closestHeightDifference < float.PositiveInfinity)
            position.y = roadHeight + waypointRoadOffset;

        Vector3 direction = route[1].position - position;
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return null;

        spawnPoint.SetPositionAndRotation(
            position,
            Quaternion.LookRotation(direction.normalized, Vector3.up)
        );

        if (!IsSpawnPositionClear(position, spawnClearance) ||
            !IsRoute03SpawnPositionClear(position, spawnPoint.rotation))
        {
            return null;
        }

        return spawnPoint;
    }

    private bool IsRoute03SpawnPositionClear(
        Vector3 position,
        Quaternion rotation)
    {
        int groundLayer = LayerMask.NameToLayer("Ground");
        int obstacleMask = groundLayer >= 0
            ? ~(1 << groundLayer)
            : Physics.DefaultRaycastLayers;

        // Volume pemeriksaan dimulai di atas permukaan roda. CheckSphere yang
        // lama menjulur menembus jalan dan menolak spawn jika collider jalan
        // memakai layer Default, meskipun jalan tidak berada di layer Ground.
        Vector3 bodyCenter = position + Vector3.up * 1.2f;
        Vector3 halfExtents = new Vector3(1.0f, 0.65f, 2.2f);
        return !Physics.CheckBox(
            bodyCenter,
            halfExtents,
            rotation,
            obstacleMask,
            QueryTriggerInteraction.Ignore
        );
    }

    private static bool SameRoute(Transform[] left, Transform[] right)
    {
        if (left == null || right == null || left.Length != right.Length)
            return false;

        for (int i = 0; i < left.Length; i++)
        {
            if (left[i] != right[i])
                return false;
        }

        return true;
    }

    private GameObject GetRandomValidPrefab()
    {
        if (vehiclePrefabs == null || vehiclePrefabs.Length == 0)
            return null;

        int startIndex = Random.Range(0, vehiclePrefabs.Length);
        for (int offset = 0; offset < vehiclePrefabs.Length; offset++)
        {
            int index = (startIndex + offset) % vehiclePrefabs.Length;
            if (vehiclePrefabs[index] != null)
                return vehiclePrefabs[index];
        }

        return null;
    }

    private Transform GetNearestValidSpawnPoint(Vector3 routeStart)
    {
        if (spawnPoints == null || spawnPoints.Length == 0)
            return null;

        Transform nearest = null;
        float nearestDistance = float.PositiveInfinity;
        int startIndex = spawnPointCursor;
        int nearestIndex = startIndex;
        for (int offset = 0; offset < spawnPoints.Length; offset++)
        {
            int index = (startIndex + offset) % spawnPoints.Length;
            Transform candidate = spawnPoints[index];
            if (candidate == null ||
                !IsSpawnPositionClear(candidate.position))
            {
                continue;
            }

            Vector3 offsetToRoute = candidate.position - routeStart;
            offsetToRoute.y = 0f;
            float distance = offsetToRoute.sqrMagnitude;
            if (distance < nearestDistance)
            {
                nearest = candidate;
                nearestDistance = distance;
                nearestIndex = index;
            }
        }

        if (nearest != null)
            spawnPointCursor = (nearestIndex + 1) % spawnPoints.Length;
        return nearest;
    }

    private bool IsSpawnPositionClear(Vector3 position, float clearanceOverride = -1f)
    {
        if (!IsSpawnPoseClearOfPlayer(position))
            return false;

        float clearance = Mathf.Max(
            0f,
            clearanceOverride >= 0f ? clearanceOverride : minimumSpawnClearance
        );
        foreach (GameObject vehicle in activeVehicles)
        {
            if (vehicle == null)
                continue;

            if (Vector3.Distance(vehicle.transform.position, position) < clearance)
                return false;
        }

        return true;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        DrawWaypointGizmoRoute(waypoints, new Color(0.2f, 0.9f, 0.25f));
        DrawWaypointGizmoRoute(
            GetGizmoRoute("VehicleWaypoints_02", alternateWaypoints),
            new Color(1f, 0.65f, 0.1f));
        DrawWaypointGizmoRoute(uphillWaypoints, Color.cyan);
        DrawWaypointGizmoRoute(route03Waypoints, new Color(0.2f, 0.55f, 1f));
        DrawWaypointGizmoRoute(GetRoute03ReversePreview(), new Color(1f, 0.25f, 0.25f));
    }

    private Transform[] GetGizmoRoute(
        string rootName,
        Transform[] configuredRoute)
    {
        if (configuredRoute != null && configuredRoute.Length > 0)
            return configuredRoute;

        Transform root = transform.Find(rootName);
        if (root == null || root.childCount == 0)
            return null;

        Transform[] children = new Transform[root.childCount];
        for (int i = 0; i < root.childCount; i++)
            children[i] = root.GetChild(i);
        return children;
    }

    private Transform[] GetRoute03ReversePreview()
    {
        if (route03ReverseWaypoints != null && route03ReverseWaypoints.Length > 1)
            return route03ReverseWaypoints;

        int reverseStart = -1;
        for (int i = 0; route03Waypoints != null && i < route03Waypoints.Length; i++)
        {
            if (route03Waypoints[i] != null &&
                route03Waypoints[i].name == "Waypoint_23")
            {
                reverseStart = i;
                break;
            }
        }

        if (reverseStart < 1)
            return null;

        List<Transform> reversePreview = new List<Transform>();
        for (int i = reverseStart; i >= 0; i--)
        {
            if (route03Waypoints[i] != null)
                reversePreview.Add(route03Waypoints[i]);
        }

        return reversePreview.ToArray();
    }

    private static void DrawWaypointGizmoRoute(
        Transform[] route,
        Color color)
    {
        if (route == null || route.Length == 0)
            return;

        Gizmos.color = color;
        for (int i = 0; i < route.Length; i++)
        {
            if (route[i] == null)
                continue;

            Vector3 point = route[i].position;
            Gizmos.DrawSphere(point, 0.45f);
            if (i + 1 >= route.Length || route[i + 1] == null)
                continue;

            Vector3 next = route[i + 1].position;
            Vector3 segment = next - point;
            Gizmos.DrawLine(point, next);
            if (segment.sqrMagnitude <= 0.01f)
                continue;

            Vector3 direction = segment.normalized;
            Vector3 side = Vector3.Cross(direction, Vector3.up).normalized;
            Vector3 arrowBase = next - direction * 1.2f;
            Gizmos.DrawLine(next, arrowBase + side * 0.45f);
            Gizmos.DrawLine(next, arrowBase - side * 0.45f);
        }
    }
#endif
}
