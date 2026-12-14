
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

    [Header("Vehicle Waypoints")]
    public Transform[] waypoints;
    public Transform[] alternateWaypoints;

    [Header("Rute Tanjakan")]
    public Transform uphillSpawnPoint;
    public Transform[] uphillWaypoints;
    [Min(0f)] public float uphillSpawnDistance = 5f;

    [Header("Rute Berlawanan Arah")]
    public Transform route03SpawnPoint;
    public Transform[] route03Waypoints;
    [Min(0f)] public float route03SpawnDistance = 5f;
    [Min(0f)] public float route03SpawnClearance = 5f;

    [Header("Pengaturan Spawn")]
    [Min(1)] public int maximumVehicles = 8;
    [Min(0.1f)] public float spawnInterval = 3.5f;
    public bool spawnOnStart = true;
    [Min(0f)] public float minimumSpawnClearance = 12f;

    [Header("Audio Mesin Idle NPC")]
    public AudioClip idleEngineClip;
    [Range(0f, 1f)] public float idleEngineVolume = 0.25f;
    [Min(0.1f)] public float idleAudioMinDistance = 8f;
    [Min(0.1f)] public float idleAudioMaxDistance = 60f;

    [Header("Penyelarasan Waypoint ke Jalan")]
    [SerializeField] private LayerMask roadSurfaceMask = 1 << 6;
    [SerializeField, Min(1f)] private float waypointRayOriginHeight = 30f;
    [SerializeField, Min(1f)] private float waypointRayDistance = 80f;
    [SerializeField] private float waypointRoadOffset = 0.02f;

    [Header("Status")]
    [SerializeField] private int totalSpawned;

    private List<GameObject> activeVehicles =
        new List<GameObject>();

    private void Start()
    {
        ResolveScenePoints();
        AlignAllRoutesToRoad(false);
        NormalizeUphillRouteDirection();

        if (vehiclePrefabs == null || vehiclePrefabs.Length == 0 ||
            spawnPoints == null || spawnPoints.Length == 0 ||
            waypoints == null || waypoints.Length == 0)
        {
            Debug.LogWarning(
                "Prefab, Spawn Point, atau Waypoint belum diisi!"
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

        bool hasSpawnPoint = false;
        foreach (Transform point in spawnPoints)
        {
            if (point == null)
                continue;

            hasSpawnPoint = true;
            break;
        }

        if (!hasVehiclePrefab || !hasSpawnPoint)
        {
            Debug.LogWarning(
                "NPCVehicleSpawner: Prefab atau Spawn Point tidak memiliki referensi valid.",
                this
            );
            return;
        }

        if (spawnOnStart)
        {
            StartCoroutine(SpawnRoutine());

            if (uphillSpawnPoint != null &&
                uphillWaypoints != null &&
                uphillWaypoints.Length > 1)
            {
                StartCoroutine(UphillSpawnRoutine());
            }

            if (route03SpawnPoint != null &&
                route03Waypoints != null &&
                route03Waypoints.Length > 1)
            {
                StartCoroutine(Route03SpawnRoutine());
            }
        }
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

            // Rute ini memiliki spawn tersendiri dan tidak dipilih oleh
            // kendaraan yang memakai spawn point rute lama.
            uphillWaypoints = alternateWaypoints;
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

        Transform route03Root = transform.Find("VehicleWaypoint_03");
        if (route03Root != null && route03Root.childCount > 0)
        {
            route03Waypoints = new Transform[route03Root.childCount];
            for (int i = 0; i < route03Root.childCount; i++)
                route03Waypoints[i] = route03Root.GetChild(i);
        }

        Transform route03SpawnRoot = transform.Find("VehicleSpawnPoints_Route03");
        if (route03SpawnRoot != null && route03SpawnRoot.childCount > 0)
        {
            Transform waypoint01Spawn =
                route03SpawnRoot.Find("SpawnPoint_Route03_Waypoint01");
            route03SpawnPoint = waypoint01Spawn != null
                ? waypoint01Spawn
                : route03SpawnRoot.GetChild(0);
        }

        Transform spawnRoot = transform.Find("VehicleSpawnPoints");
        if (spawnRoot != null && spawnRoot.childCount > 0)
        {
            spawnPoints = new Transform[spawnRoot.childCount];
            for (int i = 0; i < spawnRoot.childCount; i++)
                spawnPoints[i] = spawnRoot.GetChild(i);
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
        aligned += AlignRouteToRoad(route03Waypoints, recordUndo, ref missed);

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

    private void NormalizeUphillRouteDirection()
    {
        if (uphillWaypoints == null || uphillWaypoints.Length < 2)
            return;

        Transform first = uphillWaypoints[0];
        Transform last = uphillWaypoints[uphillWaypoints.Length - 1];
        if (first == null || last == null)
            return;

        // Waypoint sudah diproyeksikan ke collider jalan di atas. Bila titik
        // akhir lebih rendah, balik urutan array agar kendaraan bergerak naik.
        if (last.position.y < first.position.y)
            System.Array.Reverse(uphillWaypoints);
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
            if (!Physics.Raycast(
                    rayOrigin,
                    Vector3.down,
                    out RaycastHit hit,
                    rayDistance,
                    mask,
                    QueryTriggerInteraction.Ignore))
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
                hit.point.y + waypointRoadOffset,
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

    private float GetInitialSpawnDelay()
    {
        return Random.Range(0.25f, Mathf.Max(0.5f, spawnInterval));
    }

    private float GetRandomSpawnInterval()
    {
        return Mathf.Max(0.1f, spawnInterval * Random.Range(0.85f, 1.15f));
    }

    private void SpawnVehicle(bool uphillRoute = false, bool route03 = false)
    {
        GameObject selectedPrefab = GetRandomValidPrefab();
        Transform spawnPoint = route03
            ? PrepareDedicatedSpawnPoint(
                route03SpawnPoint, route03Waypoints, route03SpawnDistance,
                route03SpawnClearance)
            : uphillRoute
                ? PrepareDedicatedSpawnPoint(
                    uphillSpawnPoint, uphillWaypoints, uphillSpawnDistance)
                : GetRandomValidSpawnPoint();

        if (selectedPrefab == null || spawnPoint == null)
        {
            Debug.LogWarning(
                "NPCVehicleSpawner: Tidak ada prefab atau spawn point yang valid.",
                this
            );
            return;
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
            spawnPoint.position,
            spawnPoint.rotation * modelCorrection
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

        Transform[] selectedRoute = route03
            ? route03Waypoints
            : uphillRoute ? uphillWaypoints : waypoints;
        if (!uphillRoute && !route03 && !SameRoute(alternateWaypoints, uphillWaypoints) &&
            alternateWaypoints != null && alternateWaypoints.Length > 0 &&
            Random.value >= 0.5f)
        {
            selectedRoute = alternateWaypoints;
        }

        controller.waypoints = selectedRoute;
        controller.loopRoute = false;
        controller.speed = Mathf.Max(controller.speed, 10f);
        controller.acceleration = Mathf.Max(controller.acceleration, 4.5f);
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

        activeVehicles.Add(newVehicle);
        totalSpawned++;

        Debug.Log(
            "Mobil NPC berhasil spawn: " + newVehicle.name +
            " pada posisi " + spawnPoint.position +
            " dengan " + selectedRoute.Length + " waypoint" +
            (uphillRoute ? " pada rute tanjakan" :
                route03 ? " pada rute VehicleWaypoint_03" : ""),
            newVehicle
        );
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

    private Transform GetRandomValidSpawnPoint()
    {
        if (spawnPoints == null || spawnPoints.Length == 0)
            return null;

        int startIndex = Random.Range(0, spawnPoints.Length);
        for (int offset = 0; offset < spawnPoints.Length; offset++)
        {
            int index = (startIndex + offset) % spawnPoints.Length;
            if (spawnPoints[index] != null &&
                IsSpawnPositionClear(spawnPoints[index].position))
                return spawnPoints[index];
        }

        return null;
    }

    private bool IsSpawnPositionClear(Vector3 position, float clearanceOverride = -1f)
    {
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
}
