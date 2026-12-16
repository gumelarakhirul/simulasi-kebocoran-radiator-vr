
using System.Collections.Generic;
using UnityEngine;

public enum NPCVehicleRouteId
{
    Main,
    Alternate,
    Uphill,
    VehicleWaypoint03Forward,
    VehicleWaypoint03Reverse
}

[RequireComponent(typeof(Rigidbody))]
public class NPCVehicleController : MonoBehaviour
{
    [Header("Referensi Mobil")]
    public Rigidbody rb;

    [Header("Vehicle Waypoints")]
    public Transform[] waypoints;

    [Header("Pengaturan Pergerakan")]
    [Min(0f)] public float speed = 10f;
    [Min(0f)] public float acceleration = 4.5f;
    [Range(0f, 0.5f)] public float initialSpeedFraction;
    public float rotationSpeed = 60f;
    public float arrivalDistance = 2f;
    [Min(0f)] public float waypointPassLateralTolerance;
    [Min(0f)] public float lookAheadDistance = 8f;
    [Min(0f)] public float brakingDistance = 12f;
    [Min(0f)] public float cornerSpeed = 5f;
    [Min(0f)] public float deceleration = 6f;
    [Tooltip("Koreksi arah depan model pada sumbu Y.")]
    public float modelForwardYawOffset;

    [Header("Fisika Kendaraan")]
    [SerializeField, Min(100f)] private float vehicleMass = 1500f;
    [SerializeField, Min(0f)] private float linearDamping = 0.05f;
    [SerializeField, Min(0f)] private float angularDamping = 2f;
    [SerializeField, Min(0f)] private float centerOfMassDrop = 0.3f;

    [Header("Animasi Ban")]
    [Tooltip("Isi manual jika nama pivot ban pada model tidak dikenali otomatis.")]
    public Transform[] wheelTransforms;
    [Tooltip("Pivot ban depan. Jika kosong, dua pivot terdepan akan dipilih otomatis.")]
    public Transform[] steeringWheelTransforms;
    [Min(0.01f)] public float wheelRadius = 0.35f;
    public Vector3 localWheelAxis = Vector3.right;
    [Min(1f)] public float maximumSteeringAngle = 30f;
    [Min(1f)] public float steeringResponse = 90f;

    [Header("Kontak Permukaan Jalan")]
    [SerializeField] private LayerMask roadSurfaceMask = 1 << 6;
    [SerializeField, Min(0f)] private float groundClearance = 0.06f;
    [SerializeField, Min(0.1f)] private float groundRayOriginHeight = 5f;
    [SerializeField, Min(0.1f)] private float groundRayDistance = 30f;
    [SerializeField, Min(0.1f)] private float groundFollowSpeed = 5f;
    [SerializeField, Min(0.01f)] private float groundHeightSmoothTime = 0.08f;
    [SerializeField, Min(0.1f)] private float roadHeightSearchTolerance = 2f;
    [SerializeField, Min(0.01f)] private float groundNormalSmoothTime = 0.12f;
    [SerializeField, Min(0.1f)] private float groundProbeForwardDistance = 1.2f;
    [SerializeField, Min(0.1f)] private float groundProbeSideDistance = 0.65f;
    [SerializeField, Min(0.1f)] private float fallbackRideHeight = 0.45f;

    [Header("Obstacle Detection dan Stuck Recovery")]
    [SerializeField, Min(0.1f)] private float obstacleProbeRadius = 0.75f;
    [SerializeField, Min(0f)] private float obstacleStopBuffer = 2.5f;
    [SerializeField, Range(3f, 5f)] private float stuckDetectionDuration = 4f;
    [SerializeField, Min(0f)] private float stuckProgressThreshold = 0.2f;
    [SerializeField, Min(0f)] private float stuckSpeedThreshold = 0.35f;
    [SerializeField, Min(0f)] private float stuckTargetSpeedThreshold = 1f;
    [SerializeField, Min(0f)] private float recoveryCooldownDuration = 2f;

    [Header("Pengaturan Jalur")]
    public bool loopRoute = false;
    public bool stopAtSharpCorners = true;
    public int startWaypointIndex = 0;
    public NPCVehicleRouteId routeId = NPCVehicleRouteId.Main;

    [Header("Status NPC")]
    [SerializeField] private int currentWaypoint;
    [SerializeField] private float currentSpeed;
    [SerializeField] private float currentTargetSpeed;
    [SerializeField] private float actualSpeed;
    [SerializeField] private bool obstacleDetected;
    [SerializeField] private string blockingObjectName;
    [SerializeField] private string movementStopReason;
    [SerializeField] private float stuckTimer;
    [SerializeField] private int stuckRecoveryCount;
    private bool routeFinished;
    [SerializeField] private bool spawnStateInitialized;
    public bool IsRouteFinished => routeFinished;
    private bool blockingCollision;
    private Quaternion travelRotation = Quaternion.identity;
    private float currentSteeringAngle;
    private float vehicleRideHeight;
    private float groundHeightVelocity;
    private float obstacleReleaseTime;
    private float lastSafeObstacleSpeed = float.PositiveInfinity;
    private float recoveryAvailableTime;
    private Vector3 lastProgressPosition;
    private Collider sensedObstacle;
    private Collider blockingCollider;
    private Vector3 smoothedGroundNormal = Vector3.up;
    private bool hasSmoothedGroundNormal;
    private readonly RaycastHit[] roadHitBuffer = new RaycastHit[16];
    private readonly RaycastHit[] obstacleHitBuffer = new RaycastHit[16];
    private readonly Dictionary<Transform, Quaternion> wheelRestRotations =
        new Dictionary<Transform, Quaternion>();
    private readonly Dictionary<Transform, float> wheelSpinAngles =
        new Dictionary<Transform, float>();

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();

        // Pertahankan koreksi kemiringan model (misalnya rotasi X -90° dari
        // model hasil impor). Arah perjalanan tetap dihitung sebagai rotasi Y.
        Vector3 initialEuler = transform.rotation.eulerAngles;
        modelRotationCorrection = Quaternion.Euler(
            initialEuler.x,
            0f,
            initialEuler.z
        );

        // Gerak rute tetap diarahkan oleh controller, tetapi Rigidbody dinamis
        // agar kontak dengan mobil dan lingkungan diproses oleh PhysX.
        rb.mass = Mathf.Max(100f, vehicleMass);
        rb.linearDamping = Mathf.Max(0f, linearDamping);
        rb.angularDamping = Mathf.Max(0f, angularDamping);
        rb.useGravity = false;
        rb.isKinematic = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        rb.centerOfMass = transform.InverseTransformVector(
            Vector3.down * Mathf.Max(0f, centerOfMassDrop)
        );

        vehicleRideHeight = EstimateRideHeight();

        FindWheelTransformsIfNeeded();
    }

    private void Start()
    {
        if (waypoints == null || waypoints.Length == 0)
        {
            Debug.LogWarning(
                name + " (ID " + GetEntityId() +
                ") tidak bergerak: controller tidak menerima waypoint saat Start.",
                this
            );
            enabled = false;
            return;
        }

        if (!spawnStateInitialized)
            InitializeForSpawn();

        string initialTargetName = currentWaypoint >= 0 &&
                                   currentWaypoint < waypoints.Length &&
                                   waypoints[currentWaypoint] != null
            ? waypoints[currentWaypoint].name
            : "(tidak ada)";
        Debug.Log(
            name + " (ID " + GetEntityId() + ") siap bergerak; route=" +
            routeId + ", enabled=" + enabled + ", initialized=" +
            spawnStateInitialized + ", waypoint=" + currentWaypoint +
            "/" + initialTargetName + ", speed=" + currentSpeed.ToString("F2") +
            "/" + speed.ToString("F2") + " m/s, rute=" + waypoints.Length +
            " waypoint.",
            this
        );

        if (waypoints.Length > 1 && waypoints[0] != null &&
            waypoints[1] != null &&
            waypoints[0].name == "Waypoint_24" &&
            waypoints[0].parent != null &&
            waypoints[0].parent.name == "VehicleWaypoint_03")
        {
            Debug.Log(
                name + " mulai di VehicleWaypoint_03/Waypoint_24 pada " +
                rb.position + "; tujuan berikutnya " + waypoints[1].name +
                "; kecepatan awal " + currentSpeed.ToString("F1") +
                " dari maksimum " + speed.ToString("F1") + " m/s.",
                this
            );
        }

        if (wheelTransforms == null || wheelTransforms.Length < 4)
        {
            Debug.LogWarning(
                name + " hanya menemukan " +
                (wheelTransforms == null ? 0 : wheelTransforms.Length) +
                " pivot roda. Isi Wheel Transforms pada Inspector untuk model ini.",
                this
            );
        }
    }

    public void InitializeForSpawn()
    {
        if (rb == null)
            rb = GetComponent<Rigidbody>();
        if (rb == null || waypoints == null || waypoints.Length == 0)
            return;

        currentWaypoint = Mathf.Clamp(
            startWaypointIndex,
            0,
            waypoints.Length - 1
        );

        groundHeightVelocity = 0f;
        smoothedGroundNormal = Vector3.up;
        hasSmoothedGroundNormal = false;
        obstacleReleaseTime = 0f;
        lastSafeObstacleSpeed = float.PositiveInfinity;
        recoveryAvailableTime = 0f;
        sensedObstacle = null;
        blockingCollider = null;
        blockingObjectName = string.Empty;
        movementStopReason = string.Empty;
        obstacleDetected = false;
        actualSpeed = 0f;
        currentTargetSpeed = 0f;
        stuckTimer = 0f;
        stuckRecoveryCount = 0;
        routeFinished = false;
        blockingCollision = false;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        // Arahkan mobil ke waypoint pertama saat spawn agar tidak terlihat
        // berputar tajam pada beberapa frame awal.
        Transform firstTarget = waypoints[currentWaypoint];
        if (firstTarget != null)
        {
            Vector3 initialDirection = firstTarget.position - rb.position;
            initialDirection.y = 0f;
            if (initialDirection.sqrMagnitude <= 0.001f)
            {
                int nextIndex = currentWaypoint + 1;
                if (nextIndex < waypoints.Length &&
                    waypoints[nextIndex] != null)
                {
                    initialDirection = waypoints[nextIndex].position - rb.position;
                    initialDirection.y = 0f;
                }
            }

            if (initialDirection.sqrMagnitude > 0.001f)
            {
                travelRotation = Quaternion.LookRotation(
                    initialDirection.normalized,
                    Vector3.up
                );
                rb.rotation = GetModelRotation(travelRotation);
                CacheWheelRotations(initialDirection.normalized);
            }
        }

        // Hitung ride height setelah rotasi awal diterapkan. Pada tanjakan,
        // jejak bawah BoxCollider berubah saat bodi mengikuti kemiringan.
        AlignSpawnHeightToRoad();
        lastProgressPosition = rb.position;

        // Beberapa rute khusus boleh mulai dengan kecepatan rendah agar mobil
        // langsung bergerak, lalu akselerasi tetap dibatasi secara halus.
        currentSpeed = Mathf.Clamp(
            speed * Mathf.Clamp01(initialSpeedFraction),
            0f,
            speed
        );
        spawnStateInitialized = true;
    }

    private void FixedUpdate()
    {
        if (blockingCollision)
        {
            // Validasi ulang kontak sebelum menghentikan controller. Callback
            // kontak dapat tertinggal satu langkah setelah collider terlepas.
            Vector3 contactCheckDirection = travelRotation * Vector3.forward;
            contactCheckDirection.y = 0f;
            bool obstacleStillAhead = TryFindForwardObstacle(
                contactCheckDirection,
                out RaycastHit contactObstacle
            );
            blockingCollision = false;
            if (obstacleStillAhead)
            {
                obstacleDetected = true;
                blockingObjectName = contactObstacle.collider.name;
                string collisionReason = "Collision: " + blockingObjectName;
                bool reportCollision = movementStopReason != collisionReason;
                rb.linearVelocity = Vector3.zero;
                currentSpeed = 0f;
                currentTargetSpeed = 0f;
                movementStopReason = collisionReason;
                if (reportCollision)
                {
                    Debug.LogWarning(
                        name + " (ID " + GetEntityId() + ") berhenti karena kontak " +
                        blockingObjectName + "; route=" + routeId + ", waypoint=" +
                        currentWaypoint + ", speed=" + actualSpeed.ToString("F2") +
                        " m/s, target=" + currentTargetSpeed.ToString("F2") + " m/s.",
                        this
                    );
                }
                stuckTimer = 0f;
                lastProgressPosition = rb.position;
                return;
            }

            // Kontak sudah tidak berada di jalur depan; jangan biarkan flag
            // kontak lama mengunci kendaraan. Sensor kecepatan di bawah tetap
            // membatasi gerak jika penghalang benar-benar masih ada.
            blockingObjectName = string.Empty;
            obstacleDetected = false;
            movementStopReason = string.Empty;
        }

        if (routeFinished || waypoints == null || waypoints.Length == 0)
        {
            currentTargetSpeed = 0f;
            return;
        }

        actualSpeed = new Vector3(
            rb.linearVelocity.x,
            0f,
            rb.linearVelocity.z
        ).magnitude;
        if (UpdateStuckRecovery())
            return;

        // Lewati referensi kosong jika ada waypoint yang dihapus di Editor
        // tetapi array rute belum diperbarui.
        while (currentWaypoint < waypoints.Length &&
               waypoints[currentWaypoint] == null)
        {
            currentWaypoint++;
        }

        if (currentWaypoint >= waypoints.Length)
        {
            routeFinished = true;
            currentSpeed = 0f;
            currentTargetSpeed = 0f;
            rb.linearVelocity = Vector3.zero;
            return;
        }

        Transform target = waypoints[currentWaypoint];

        // Tetap aman untuk konfigurasi rute satu titik atau jika start index
        // diarahkan langsung ke titik terakhir.
        if (!loopRoute && currentWaypoint >= waypoints.Length - 1)
        {
            Vector3 endpointPosition = target.position;
            if (TryGetRoadHeight(target.position, out float endpointRoadHeight))
            {
                Vector3 endpointNormal = hasSmoothedGroundNormal
                    ? smoothedGroundNormal
                    : Vector3.up;
                endpointPosition.y = endpointRoadHeight +
                    GetRideHeightForRotation(rb.rotation, endpointNormal);
            }
            else
            {
                endpointPosition.y += GetRideHeightForRotation(
                    rb.rotation,
                    smoothedGroundNormal
                );
            }
            Vector3 endpointOffset = endpointPosition - rb.position;
            if (endpointOffset.sqrMagnitude <= 0.0064f)
            {
                routeFinished = true;
                currentSpeed = 0f;
                currentTargetSpeed = 0f;
                rb.linearVelocity = Vector3.zero;
                return;
            }

            Vector3 endpointDirection = endpointOffset.normalized;
            currentTargetSpeed = Mathf.Max(0f, speed);
            currentSpeed = Mathf.MoveTowards(
                currentSpeed,
                Mathf.Max(0f, speed),
                Mathf.Max(0f, acceleration) * Time.fixedDeltaTime
            );
            Vector3 endpointStep = Vector3.MoveTowards(
                rb.position,
                endpointPosition,
                currentSpeed * Time.fixedDeltaTime
            );
            rb.linearVelocity =
                (endpointStep - rb.position) / Time.fixedDeltaTime;
            Vector3 endpointForward = new Vector3(
                endpointDirection.x,
                0f,
                endpointDirection.z
            );
            if (endpointForward.sqrMagnitude > 0.001f)
                rb.MoveRotation(GetModelRotation(Quaternion.LookRotation(
                    endpointForward,
                    Vector3.up
                )));
            currentSpeed = speed;
            return;
        }

        Vector3 targetVehiclePosition = target.position + Vector3.up *
            GetRideHeightForRotation(rb.rotation, smoothedGroundNormal);
        Vector3 toTarget = targetVehiclePosition - rb.position;
        Vector3 direction = new Vector3(toTarget.x, 0f, toTarget.z);
        float horizontalDistance = direction.magnitude;

        if (HasReachedCurrentWaypoint(targetVehiclePosition, horizontalDistance))
        {
            if (stopAtSharpCorners && TryPauseAndAlignForSharpCorner(target))
                return;

            currentTargetSpeed = 0f;
            NextWaypoint();
            return;
        }

        // Jika posisi horizontal sudah tepat, selesaikan sisa beda tinggi
        // secara bertahap tanpa mengubah arah kendaraan.
        if (horizontalDistance <= 0.001f)
        {
            Vector3 verticalPosition = rb.position;
            verticalPosition.y = Mathf.MoveTowards(
                verticalPosition.y,
                targetVehiclePosition.y,
                speed * Time.fixedDeltaTime
            );
            rb.linearVelocity =
                (verticalPosition - rb.position) / Time.fixedDeltaTime;
            currentSpeed = 0f;
            currentTargetSpeed = 0f;
            return;
        }

        direction.Normalize();

        Vector3 steeringDirection = direction;
        float upcomingCornerAngle = 0f;
        int nextWaypointIndex = currentWaypoint + 1;
        if (nextWaypointIndex >= waypoints.Length && loopRoute)
            nextWaypointIndex = 0;

        if (nextWaypointIndex < waypoints.Length &&
            waypoints[nextWaypointIndex] != null)
        {
            Vector3 outgoingDirection =
                waypoints[nextWaypointIndex].position - target.position;
            outgoingDirection.y = 0f;
            if (outgoingDirection.sqrMagnitude > 0.001f)
            {
                outgoingDirection.Normalize();
                upcomingCornerAngle = Vector3.Angle(
                    direction,
                    outgoingDirection
                );

                float turnStartDistance = Mathf.Max(
                    lookAheadDistance,
                    brakingDistance * Mathf.InverseLerp(
                        10f,
                        75f,
                        upcomingCornerAngle
                    )
                );
                float anticipation = turnStartDistance > 0.001f
                    ? 1f - Mathf.InverseLerp(
                        0f,
                        turnStartDistance,
                        horizontalDistance
                    )
                    : 0f;
                steeringDirection = Vector3.Slerp(
                    direction,
                    outgoingDirection,
                    anticipation
                ).normalized;
            }
        }

        // Arahkan badan mobil secara bertahap, lalu gerakkan mobil mengikuti
        // arah badannya agar tidak bergeser menyamping saat berbelok.
        // Arahkan bodi mengikuti grade antar-waypoint. Arah gerak tetap
        // diproyeksikan ke bidang horizontal di bawah, sementara rotasi bodi
        // memakai beda tinggi agar mobil menunduk/menanjak secara halus.
        // Kendaraan sedang mendekati waypoint tujuan. Gunakan segmen dari
        // waypoint sebelumnya menuju waypoint saat ini agar pitch dan profil
        // Y tidak mendahului target berikutnya.
        int incomingSegment = currentWaypoint - 1;
        float incomingProgress = incomingSegment >= 0
            ? GetSegmentProgress(rb.position, incomingSegment)
            : 0f;
        bool groundNormalAvailable = TryGetGroundNormal(
            rb.position,
            steeringDirection,
            out Vector3 sampledGroundNormal
        );
        if (groundNormalAvailable)
        {
            float normalBlend = 1f - Mathf.Exp(
                -Time.fixedDeltaTime /
                Mathf.Max(0.01f, groundNormalSmoothTime)
            );
            smoothedGroundNormal = Vector3.Slerp(
                smoothedGroundNormal,
                sampledGroundNormal,
                normalBlend
            ).normalized;
            hasSmoothedGroundNormal = true;
        }

        Vector3 desiredForward = new Vector3(
            steeringDirection.x,
            incomingSegment >= 0
                ? GetWaypointSlope(incomingSegment, incomingProgress)
                : 0f,
            steeringDirection.z
        ).normalized;
        Vector3 desiredUp = Vector3.up;
        if (hasSmoothedGroundNormal)
        {
            desiredUp = smoothedGroundNormal;
            Vector3 forwardOnGround = Vector3.ProjectOnPlane(
                steeringDirection,
                desiredUp
            );
            if (forwardOnGround.sqrMagnitude > 0.001f)
                desiredForward = forwardOnGround.normalized;
        }

        Quaternion desiredTravelRotation = Quaternion.LookRotation(
            desiredForward,
            desiredUp
        );
        travelRotation = Quaternion.RotateTowards(
            travelRotation,
            desiredTravelRotation,
            rotationSpeed * Time.fixedDeltaTime
        );

        Vector3 forward = travelRotation * Vector3.forward;
        forward.y = 0f;
        forward.Normalize();

        float turnError = Vector3.SignedAngle(
            forward,
            steeringDirection,
            Vector3.up
        );
        float targetSteeringAngle = Mathf.Clamp(
            turnError,
            -maximumSteeringAngle,
            maximumSteeringAngle
        );
        currentSteeringAngle = Mathf.MoveTowards(
            currentSteeringAngle,
            targetSteeringAngle,
            steeringResponse * Time.fixedDeltaTime
        );

        float turnAmount = Mathf.InverseLerp(10f, 55f, Mathf.Abs(turnError));
        float turnSpeedFactor = Mathf.Lerp(1f, 0.65f, turnAmount);
        float targetSpeed = Mathf.Max(0f, speed * turnSpeedFactor);
        float cornerSeverity = Mathf.InverseLerp(
            15f,
            75f,
            upcomingCornerAngle
        );
        if (cornerSeverity > 0f && brakingDistance > 0f)
        {
            float brakingProgress = 1f - Mathf.InverseLerp(
                0f,
                brakingDistance,
                horizontalDistance
            );
            float safeCornerSpeed = Mathf.Lerp(
                Mathf.Max(0f, speed),
                Mathf.Clamp(cornerSpeed, 0f, Mathf.Max(0f, speed)),
                cornerSeverity
            );
            targetSpeed = Mathf.Min(
                targetSpeed,
                Mathf.Lerp(speed, safeCornerSpeed, brakingProgress)
            );

            if (stopAtSharpCorners && upcomingCornerAngle >= 70f &&
                brakingDistance > arrivalDistance)
            {
                float stopProgress = 1f - Mathf.InverseLerp(
                    arrivalDistance,
                    brakingDistance,
                    horizontalDistance
                );
                float approachSpeed = Mathf.Lerp(
                    Mathf.Clamp(cornerSpeed, 0f, Mathf.Max(0f, speed)),
                    0f,
                    stopProgress
                );
                targetSpeed = Mathf.Min(targetSpeed, approachSpeed);
            }
        }

        targetSpeed = ApplyObstacleSpeedLimit(
            steeringDirection,
            targetSpeed
        );
        currentTargetSpeed = targetSpeed;
        currentSpeed = Mathf.MoveTowards(
            currentSpeed,
            targetSpeed,
            Mathf.Max(
                0f,
                (targetSpeed < currentSpeed ? deceleration : acceleration) *
                Time.fixedDeltaTime
            )
        );
        float distanceMoved = Mathf.Min(
            horizontalDistance,
            currentSpeed * Time.fixedDeltaTime
        );

        rb.MoveRotation(GetModelRotation(travelRotation));

        // Ikuti kemiringan garis antar-waypoint secara proporsional terhadap
        // jarak horizontal yang ditempuh. Dengan demikian perubahan Y tidak
        // diterapkan sekaligus saat mencapai waypoint.
        Vector3 nextPosition = rb.position + forward * distanceMoved;
        if (incomingSegment >= 0)
        {
            float segmentLength = GetWaypointSegmentLength(incomingSegment);
            float nextProgress = Mathf.Clamp01(
                incomingProgress + distanceMoved / Mathf.Max(0.001f, segmentLength)
            );
            float currentPathY = GetSmoothedWaypointY(
                incomingSegment,
                incomingProgress
            );
            float nextPathY = GetSmoothedWaypointY(
                incomingSegment,
                nextProgress
            );
            float correction = Mathf.Clamp(
                currentPathY - rb.position.y,
                -0.35f * Time.fixedDeltaTime,
                0.35f * Time.fixedDeltaTime
            );
            nextPosition.y += nextPathY - currentPathY + correction;
        }

        // Saat collider jalan ditemukan, profil raycast menjadi satu-satunya
        // pengendali tinggi. Kurva waypoint dipakai hanya sebagai fallback
        // agar dua target Y tidak saling mengoreksi dan menimbulkan getaran.
        if (TryGetRoadHeight(nextPosition, out float roadHeight))
        {
            Vector3 supportNormal = hasSmoothedGroundNormal
                ? smoothedGroundNormal
                : Vector3.up;
            float targetGroundY = roadHeight +
                GetRideHeightForRotation(
                    GetModelRotation(travelRotation), supportNormal);
            float grade = Mathf.Clamp(
                Mathf.Sqrt(
                    supportNormal.x * supportNormal.x +
                    supportNormal.z * supportNormal.z
                ) / Mathf.Max(0.25f, supportNormal.y),
                0f,
                1.5f
            );
            // Jangan biarkan perubahan collider atau Raycast membuat posisi
            // Y melonjak mengikuti kecepatan horizontal mobil. Kenaikan yang
            // diizinkan mengikuti grade permukaan yang sedang diukur.
            float verticalFollowSpeed = targetGroundY > rb.position.y
                ? Mathf.Clamp(
                    currentSpeed * grade + 0.5f,
                    1f,
                    Mathf.Max(1f, currentSpeed * 0.65f)
                )
                : Mathf.Max(1f, groundFollowSpeed);
            nextPosition.y = Mathf.SmoothDamp(
                rb.position.y,
                targetGroundY,
                ref groundHeightVelocity,
                Mathf.Max(0.01f, groundHeightSmoothTime),
                verticalFollowSpeed,
                Time.fixedDeltaTime
            );
        }
        else
        {
            groundHeightVelocity = 0f;
        }

        // Memberi kecepatan target melalui Rigidbody dinamis memungkinkan
        // solver fisika menahan gerak saat collider bersentuhan.
        rb.linearVelocity =
            (nextPosition - rb.position) / Time.fixedDeltaTime;

    }

    private float ApplyObstacleSpeedLimit(
        Vector3 direction,
        float desiredSpeed)
    {
        if (TryFindForwardObstacle(direction, out RaycastHit obstacleHit))
        {
            sensedObstacle = obstacleHit.collider;
            obstacleDetected = true;
            blockingObjectName = obstacleHit.collider.name;
            obstacleReleaseTime = Time.time + 0.25f;
            float obstacleSpeed = 0f;
            Rigidbody obstacleBody = obstacleHit.rigidbody;
            if (obstacleBody != null && obstacleBody != rb)
            {
                obstacleSpeed = Vector3.Dot(
                    obstacleBody.linearVelocity,
                    direction
                );
            }

            float availableDistance = Mathf.Max(
                0f,
                obstacleHit.distance - Mathf.Max(0f, obstacleStopBuffer)
            );
            float safeClosingSpeed = Mathf.Sqrt(
                2f * Mathf.Max(0.5f, deceleration) * availableDistance
            );
            lastSafeObstacleSpeed = Mathf.Clamp(
                obstacleSpeed + safeClosingSpeed,
                0f,
                Mathf.Max(0f, speed)
            );
            if (lastSafeObstacleSpeed < desiredSpeed - 0.05f)
            {
                string obstacleReason = "Obstacle: " + blockingObjectName;
                bool reportObstacleStop = lastSafeObstacleSpeed < 0.1f &&
                                          movementStopReason != obstacleReason;
                movementStopReason = obstacleReason;
                if (reportObstacleStop)
                {
                    Debug.LogWarning(
                        name + " (ID " + GetEntityId() + ") target speed 0 karena " +
                        "obstacle " + blockingObjectName + "; route=" + routeId +
                        ", waypoint=" + currentWaypoint + ", jarak=" +
                        obstacleHit.distance.ToString("F1") + " m, speed aktual=" +
                        actualSpeed.ToString("F2") + " m/s.",
                        this
                    );
                }
            }
            return Mathf.Min(desiredSpeed, lastSafeObstacleSpeed);
        }

        if (sensedObstacle != null && Time.time < obstacleReleaseTime)
        {
            obstacleDetected = true;
            return Mathf.Min(desiredSpeed, lastSafeObstacleSpeed);
        }

        sensedObstacle = null;
        obstacleDetected = false;
        blockingObjectName = string.Empty;
        movementStopReason = string.Empty;
        lastSafeObstacleSpeed = float.PositiveInfinity;
        return desiredSpeed;
    }

    private bool TryFindForwardObstacle(
        Vector3 direction,
        out RaycastHit nearestHit)
    {
        nearestHit = default(RaycastHit);
        direction.y = 0f;
        if (direction.sqrMagnitude <= 0.001f || rb == null)
            return false;

        direction.Normalize();
        int obstacleMask = Physics.DefaultRaycastLayers;
        if (roadSurfaceMask.value != 0)
            obstacleMask &= ~roadSurfaceMask.value;
        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer >= 0)
            obstacleMask &= ~(1 << groundLayer);
        if (obstacleMask == 0)
            return false;

        Collider bodyCollider = GetComponent<Collider>();
        float halfLength = 1.5f;
        if (bodyCollider != null)
        {
            Vector3 extents = bodyCollider.bounds.extents;
            halfLength = Mathf.Abs(Vector3.Dot(direction, Vector3.right)) * extents.x +
                         Mathf.Abs(Vector3.Dot(direction, Vector3.up)) * extents.y +
                         Mathf.Abs(Vector3.Dot(direction, Vector3.forward)) * extents.z;
        }

        Vector3 origin = rb.worldCenterOfMass +
                         Vector3.up * 0.45f +
                         direction * (halfLength + 0.1f);
        float castDistance = Mathf.Max(
            3f,
            Mathf.Max(brakingDistance, currentSpeed)
        );
        int hitCount = Physics.SphereCastNonAlloc(
            origin,
            Mathf.Max(0.1f, obstacleProbeRadius),
            direction,
            obstacleHitBuffer,
            castDistance,
            obstacleMask,
            QueryTriggerInteraction.Ignore
        );

        float nearestDistance = float.PositiveInfinity;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = obstacleHitBuffer[i];
            Collider candidate = hit.collider;
            if (candidate == null || candidate.isTrigger ||
                candidate.attachedRigidbody == rb ||
                candidate.transform == transform ||
                candidate.transform.IsChildOf(transform))
            {
                continue;
            }

            if (hit.distance < nearestDistance)
            {
                nearestDistance = hit.distance;
                nearestHit = hit;
            }
        }

        return nearestHit.collider != null;
    }

    private bool UpdateStuckRecovery()
    {
        if (currentTargetSpeed < stuckTargetSpeedThreshold ||
            actualSpeed > stuckSpeedThreshold ||
            blockingCollision || obstacleDetected ||
            Time.time < recoveryAvailableTime)
        {
            stuckTimer = 0f;
            lastProgressPosition = rb.position;
            return false;
        }

        float progress = Vector3.Distance(rb.position, lastProgressPosition);
        if (progress >= stuckProgressThreshold)
        {
            stuckTimer = 0f;
            lastProgressPosition = rb.position;
            return false;
        }

        stuckTimer += Time.fixedDeltaTime;
        if (stuckTimer < Mathf.Clamp(stuckDetectionDuration, 3f, 5f))
            return false;

        stuckTimer = 0f;
        recoveryAvailableTime = Time.time + recoveryCooldownDuration;
        stuckRecoveryCount++;
        float stalledTargetSpeed = currentTargetSpeed;

        string targetName = currentWaypoint >= 0 &&
                            currentWaypoint < waypoints.Length &&
                            waypoints[currentWaypoint] != null
            ? waypoints[currentWaypoint].name
            : "(tidak ada)";
        bool advancedPastWaypoint = false;
        if (currentWaypoint >= 0 && currentWaypoint < waypoints.Length &&
            waypoints[currentWaypoint] != null)
        {
            Transform target = waypoints[currentWaypoint];
            Vector3 targetPosition = target.position + Vector3.up *
                GetRideHeightForRotation(rb.rotation, smoothedGroundNormal);
            Vector3 targetOffset = targetPosition - rb.position;
            float horizontalDistance = new Vector2(
                targetOffset.x,
                targetOffset.z
            ).magnitude;
            if (HasReachedCurrentWaypoint(targetPosition, horizontalDistance))
            {
                NextWaypoint();
                advancedPastWaypoint = true;
            }
        }

        currentSpeed = 0f;
        currentTargetSpeed = 0f;
        blockingCollision = false;
        rb.linearVelocity = Vector3.zero;
        lastProgressPosition = rb.position;
        Debug.LogWarning(
            name + " recovery setelah macet tanpa obstacle terdeteksi; rute " +
            routeId + ", waypoint " + targetName + ", speed aktual " +
            actualSpeed.ToString("F2") + " m/s, target " +
            stalledTargetSpeed.ToString("F2") + " m/s, waypoint dilewati=" +
            advancedPastWaypoint + ".",
            this
        );
        return true;
    }

    private void LateUpdate()
    {
        // Animasi visual berjalan per frame setelah Rigidbody interpolation,
        // sehingga roda tidak terlihat tersendat di antara langkah fisika.
        AnimateWheels(Time.deltaTime);
    }

    private bool HasReachedCurrentWaypoint(
        Vector3 targetVehiclePosition,
        float horizontalDistance
    )
    {
        // Waypoint adalah target jalur XZ. Jangan menahan pergantian target
        // hanya karena bodi masih mengoreksi tinggi lewat Rigidbody/raycast.
        if (horizontalDistance <= Mathf.Max(0f, arrivalDistance))
        {
            return true;
        }

        // Jika kendaraan sedikit melewati titik akibat momentum Rigidbody,
        // lanjutkan ke waypoint berikutnya saat sudah melewati bidang tegak
        // di titik itu dan masih berada dekat koridor rute.
        Vector3 segmentDirection;
        if (currentWaypoint > 0 && waypoints[currentWaypoint - 1] != null)
        {
            segmentDirection = targetVehiclePosition -
                waypoints[currentWaypoint - 1].position;
        }
        else
        {
            segmentDirection = travelRotation * Vector3.forward;
        }

        segmentDirection.y = 0f;
        if (segmentDirection.sqrMagnitude <= 0.001f)
            return false;

        segmentDirection.Normalize();
        Vector3 offsetPastTarget = rb.position - targetVehiclePosition;
        offsetPastTarget.y = 0f;
        float distancePastTarget = Vector3.Dot(
            offsetPastTarget,
            segmentDirection
        );
        if (distancePastTarget <= 0f)
            return false;

        Vector3 lateralOffset = offsetPastTarget -
            segmentDirection * distancePastTarget;
        float lateralTolerance = waypointPassLateralTolerance > 0f
            ? waypointPassLateralTolerance
            : Mathf.Max(3f, arrivalDistance * 2f);
        return lateralOffset.magnitude <= lateralTolerance;
    }

    private bool TryPauseAndAlignForSharpCorner(Transform target)
    {
        if (target == null || waypoints == null || waypoints.Length < 2)
            return false;

        int nextIndex = currentWaypoint + 1;
        if (nextIndex >= waypoints.Length)
        {
            if (!loopRoute)
                return false;
            nextIndex = 0;
        }

        Transform next = waypoints[nextIndex];
        if (next == null)
            return false;

        Vector3 outgoing = next.position - target.position;
        outgoing.y = 0f;
        Vector3 incoming = currentWaypoint > 0 &&
            waypoints[currentWaypoint - 1] != null
                ? target.position - waypoints[currentWaypoint - 1].position
                : travelRotation * Vector3.forward;
        incoming.y = 0f;
        if (incoming.sqrMagnitude <= 0.001f || outgoing.sqrMagnitude <= 0.001f)
            return false;

        incoming.Normalize();
        outgoing.Normalize();
        if (Vector3.Angle(incoming, outgoing) < 70f)
            return false;

        Vector3 surfaceNormal = hasSmoothedGroundNormal
            ? smoothedGroundNormal
            : Vector3.up;
        Vector3 turnForward = Vector3.ProjectOnPlane(outgoing, surfaceNormal);
        if (turnForward.sqrMagnitude <= 0.001f)
            turnForward = outgoing;

        Quaternion turnRotation = Quaternion.LookRotation(
            turnForward.normalized,
            surfaceNormal
        );
        travelRotation = Quaternion.RotateTowards(
            travelRotation,
            turnRotation,
            Mathf.Max(15f, rotationSpeed) * Time.fixedDeltaTime
        );
        rb.MoveRotation(GetModelRotation(travelRotation));
        rb.linearVelocity = Vector3.zero;
        currentSpeed = 0f;
        currentTargetSpeed = 0f;
        movementStopReason = "Menyelaraskan arah di tikungan tajam";
        stuckTimer = 0f;

        Vector3 facing = travelRotation * Vector3.forward;
        facing.y = 0f;
        if (facing.sqrMagnitude > 0.001f &&
            Vector3.Angle(facing.normalized, outgoing) <= 8f)
        {
            NextWaypoint();
        }

        return true;
    }

    private void OnCollisionEnter(Collision collision)
    {
        DetectBlockingContact(collision);
    }

    private void OnCollisionStay(Collision collision)
    {
        DetectBlockingContact(collision);
    }

    private void OnCollisionExit(Collision collision)
    {
        if (collision.collider != null && collision.collider == blockingCollider)
        {
            blockingCollider = null;
            blockingObjectName = string.Empty;
        }
    }

    private void DetectBlockingContact(Collision collision)
    {
        Collider other = collision.collider;
        if (other == null || other.attachedRigidbody == rb ||
            other.transform == transform || other.transform.IsChildOf(transform))
        {
            return;
        }

        if ((roadSurfaceMask.value & (1 << collision.gameObject.layer)) != 0)
            return;

        int groundLayer = LayerMask.NameToLayer("Ground");
        if (groundLayer >= 0 && collision.gameObject.layer == groundLayer)
            return;

        Vector3 travelDirection = travelRotation * Vector3.forward;
        travelDirection.y = 0f;
        if (travelDirection.sqrMagnitude < 0.001f)
        {
            travelDirection = rb.rotation * Vector3.forward;
            travelDirection.y = 0f;
        }

        if (travelDirection.sqrMagnitude < 0.001f)
            return;

        travelDirection.Normalize();

        foreach (ContactPoint contact in collision.contacts)
        {
            // Hentikan penggerak hanya jika normal kontak berlawanan dengan
            // arah maju. Gesekan di sisi bodi tidak lagi membuat NPC terkunci.
            if (Vector3.Dot(contact.normal, travelDirection) < -0.35f)
            {
                blockingCollision = true;
                blockingCollider = other;
                blockingObjectName = other.name;
                obstacleDetected = true;
                return;
            }
        }
    }

    private float GetSegmentProgress(Vector3 position, int segmentIndex)
    {
        if (segmentIndex < 0 || segmentIndex + 1 >= waypoints.Length ||
            waypoints[segmentIndex] == null || waypoints[segmentIndex + 1] == null)
        {
            return 0f;
        }

        Transform start = waypoints[segmentIndex];
        Transform end = waypoints[segmentIndex + 1];
        Vector3 segment = end.position - start.position;
        segment.y = 0f;
        float lengthSquared = segment.sqrMagnitude;
        if (lengthSquared <= 0.000001f)
            return 0f;

        Vector3 fromStart = position - start.position;
        fromStart.y = 0f;
        return Mathf.Clamp01(Vector3.Dot(fromStart, segment) / lengthSquared);
    }

    private float GetWaypointSegmentLength(int segmentIndex)
    {
        Vector3 segment = waypoints[segmentIndex + 1].position -
                          waypoints[segmentIndex].position;
        segment.y = 0f;
        return segment.magnitude;
    }

    // Monotonic cubic Hermite interpolation keeps the path smooth at waypoint
    // joins without overshooting the actual waypoint heights.
    private float GetSmoothedWaypointY(int segmentIndex, float progress)
    {
        Transform start = waypoints[segmentIndex];
        Transform end = waypoints[segmentIndex + 1];
        float length = GetWaypointSegmentLength(segmentIndex);
        float startY = start.position.y;
        float endY = end.position.y;
        if (length <= 0.001f)
            return Mathf.Lerp(startY, endY, progress) + vehicleRideHeight;

        float startTangent = GetWaypointTangent(segmentIndex) * length;
        float endTangent = GetWaypointTangent(segmentIndex + 1) * length;
        float t = Mathf.Clamp01(progress);
        float t2 = t * t;
        float t3 = t2 * t;

        return (2f * t3 - 3f * t2 + 1f) * (startY + vehicleRideHeight) +
               (t3 - 2f * t2 + t) * startTangent +
               (-2f * t3 + 3f * t2) * (endY + vehicleRideHeight) +
               (t3 - t2) * endTangent;
    }

    private float GetWaypointSlope(int segmentIndex, float progress)
    {
        float length = GetWaypointSegmentLength(segmentIndex);
        if (length <= 0.001f)
            return 0f;

        Transform start = waypoints[segmentIndex];
        Transform end = waypoints[segmentIndex + 1];
        float startY = start.position.y;
        float endY = end.position.y;
        float startTangent = GetWaypointTangent(segmentIndex);
        float endTangent = GetWaypointTangent(segmentIndex + 1);
        float t = Mathf.Clamp01(progress);
        float t2 = t * t;

        return ((6f * t2 - 6f * t) * startY +
                (3f * t2 - 4f * t + 1f) * length * startTangent +
                (-6f * t2 + 6f * t) * endY +
                (3f * t2 - 2f * t) * length * endTangent) / length;
    }

    private float GetWaypointTangent(int waypointIndex)
    {
        int last = waypoints.Length - 1;
        if (waypointIndex <= 0)
        {
            float length = GetWaypointSegmentLength(0);
            return length > 0.001f
                ? (waypoints[1].position.y - waypoints[0].position.y) / length
                : 0f;
        }

        if (waypointIndex >= last)
        {
            float length = GetWaypointSegmentLength(last - 1);
            return length > 0.001f
                ? (waypoints[last].position.y - waypoints[last - 1].position.y) / length
                : 0f;
        }

        float previousLength = GetWaypointSegmentLength(waypointIndex - 1);
        float nextLength = GetWaypointSegmentLength(waypointIndex);
        if (previousLength <= 0.001f || nextLength <= 0.001f)
            return 0f;

        float previousSlope =
            (waypoints[waypointIndex].position.y - waypoints[waypointIndex - 1].position.y) /
            previousLength;
        float nextSlope =
            (waypoints[waypointIndex + 1].position.y - waypoints[waypointIndex].position.y) /
            nextLength;

        if (previousSlope * nextSlope <= 0f)
            return 0f;

        float weightPrevious = 2f * nextLength + previousLength;
        float weightNext = nextLength + 2f * previousLength;
        return (weightPrevious + weightNext) /
               (weightPrevious / previousSlope + weightNext / nextSlope);
    }

    private float EstimateRideHeight()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        float lowestPoint = float.PositiveInfinity;
        foreach (Renderer modelRenderer in renderers)
        {
            if (modelRenderer == null || !modelRenderer.enabled ||
                !modelRenderer.gameObject.activeInHierarchy)
                continue;

            lowestPoint = Mathf.Min(lowestPoint, modelRenderer.bounds.min.y);
        }

        if (float.IsInfinity(lowestPoint))
            return Mathf.Max(0.1f, fallbackRideHeight);

        return Mathf.Max(
            0f,
            rb.position.y - lowestPoint + Mathf.Max(0.06f, groundClearance)
        );
    }

    private void AlignSpawnHeightToRoad()
    {
        if (!TryGetRoadHeight(rb.position, out float roadHeight))
            return;

        Vector3 spawnPosition = rb.position;
        Vector3 supportNormal = Vector3.up;
        Vector3 forward = rb.rotation * Vector3.forward;
        if (TryGetGroundNormal(rb.position, forward, out Vector3 sampledNormal))
            supportNormal = sampledNormal;
        spawnPosition.y = roadHeight +
            GetRideHeightForRotation(rb.rotation, supportNormal);
        rb.position = spawnPosition;
    }

    private float GetRideHeightForRotation(
        Quaternion bodyRotation,
        Vector3 surfaceNormal)
    {
        BoxCollider body = GetComponent<BoxCollider>();
        if (body == null)
            return vehicleRideHeight;

        Vector3 normal = surfaceNormal.sqrMagnitude > 0.001f
            ? surfaceNormal.normalized
            : Vector3.up;
        if (normal.y < 0.25f)
            normal = Vector3.up;

        Vector3 scale = transform.lossyScale;
        Vector3 halfSize = Vector3.Scale(
            body.size * 0.5f,
            new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
        Vector3 axisX = bodyRotation * Vector3.right;
        Vector3 axisY = bodyRotation * Vector3.up;
        Vector3 axisZ = bodyRotation * Vector3.forward;
        float projectedHalfExtent =
            Mathf.Abs(Vector3.Dot(normal, axisX)) * halfSize.x +
            Mathf.Abs(Vector3.Dot(normal, axisY)) * halfSize.y +
            Mathf.Abs(Vector3.Dot(normal, axisZ)) * halfSize.z;
        Vector3 colliderCenterOffset = bodyRotation *
            Vector3.Scale(body.center, scale);
        float requiredHeight = (
            projectedHalfExtent - Vector3.Dot(normal, colliderCenterOffset) +
            Mathf.Max(0.02f, groundClearance)
        ) / normal.y;

        return Mathf.Max(0.05f, requiredHeight);
    }

    private bool TryGetRoadHeight(Vector3 position, out float roadHeight)
    {
        int mask = roadSurfaceMask.value;
        if (mask == 0)
            mask = LayerMask.GetMask("Ground");

        float rayHeight = Mathf.Max(5f, groundRayOriginHeight);
        float rayDistance = Mathf.Max(30f, groundRayDistance);
        Vector3 origin = position + Vector3.up * rayHeight;
        int hitCount = mask == 0
            ? 0
            : Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                roadHitBuffer,
                rayDistance + rayHeight,
                mask,
                QueryTriggerInteraction.Ignore);
        float expectedRoadHeight = position.y -
            GetRideHeightForRotation(rb.rotation, smoothedGroundNormal);
        roadHeight = expectedRoadHeight;
        float bestHeightDifference = float.PositiveInfinity;
        float maximumHeightDifference = Mathf.Max(
            0.1f,
            roadHeightSearchTolerance
        );
        for (int i = 0; i < hitCount; i++)
        {
            float heightDifference = Mathf.Abs(
                roadHitBuffer[i].point.y - expectedRoadHeight
            );
            if (heightDifference <= maximumHeightDifference &&
                heightDifference < bestHeightDifference)
            {
                roadHeight = roadHitBuffer[i].point.y;
                bestHeightDifference = heightDifference;
            }
        }

        return bestHeightDifference < float.PositiveInfinity;
    }

    private bool TryGetGroundNormal(
        Vector3 vehiclePosition,
        Vector3 travelDirection,
        out Vector3 groundNormal)
    {
        groundNormal = Vector3.up;
        Vector3 forward = new Vector3(
            travelDirection.x,
            0f,
            travelDirection.z
        );
        if (forward.sqrMagnitude <= 0.001f)
            return false;

        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        float frontOffset = Mathf.Max(0.1f, groundProbeForwardDistance);
        float sideOffset = Mathf.Max(0.1f, groundProbeSideDistance);

        Vector3 frontLeftPosition = vehiclePosition +
            forward * frontOffset - right * sideOffset;
        Vector3 frontRightPosition = vehiclePosition +
            forward * frontOffset + right * sideOffset;
        Vector3 rearLeftPosition = vehiclePosition -
            forward * frontOffset - right * sideOffset;
        Vector3 rearRightPosition = vehiclePosition -
            forward * frontOffset + right * sideOffset;

        if (!TryGetRoadHeight(frontLeftPosition, out float frontLeftHeight) ||
            !TryGetRoadHeight(frontRightPosition, out float frontRightHeight) ||
            !TryGetRoadHeight(rearLeftPosition, out float rearLeftHeight) ||
            !TryGetRoadHeight(rearRightPosition, out float rearRightHeight))
        {
            return false;
        }

        frontLeftPosition.y = frontLeftHeight;
        frontRightPosition.y = frontRightHeight;
        rearLeftPosition.y = rearLeftHeight;
        rearRightPosition.y = rearRightHeight;

        Vector3 frontCenter = (frontLeftPosition + frontRightPosition) * 0.5f;
        Vector3 rearCenter = (rearLeftPosition + rearRightPosition) * 0.5f;
        Vector3 leftCenter = (frontLeftPosition + rearLeftPosition) * 0.5f;
        Vector3 rightCenter = (frontRightPosition + rearRightPosition) * 0.5f;
        Vector3 normal = Vector3.Cross(
            frontCenter - rearCenter,
            rightCenter - leftCenter
        );
        if (normal.sqrMagnitude <= 0.001f)
            return false;

        normal.Normalize();
        if (normal.y < 0f)
            normal = -normal;

        groundNormal = normal;
        return true;
    }

    private Quaternion GetModelRotation(Quaternion heading)
    {
        return heading * Quaternion.Euler(0f, modelForwardYawOffset, 0f) *
               modelRotationCorrection;
    }

    private void FindWheelTransformsIfNeeded()
    {
        if (wheelTransforms != null && wheelTransforms.Length > 0)
            return;

        List<Transform> foundWheels = new List<Transform>();
        Transform[] children = GetComponentsInChildren<Transform>(true);

        foreach (Transform child in children)
        {
            string wheelName = child.name.ToLowerInvariant();
            bool standardPivot = wheelName == "wheel_rf" ||
                                 wheelName == "wheel_lf" ||
                                 wheelName == "wheel_rr" ||
                                 wheelName == "wheel_lr" ||
                                 wheelName == "wheel_fl" ||
                                 wheelName == "wheel_fr" ||
                                 wheelName == "wheel_rl" ||
                                 wheelName == "wheel_wl" ||
                                 wheelName == "wheel_wr";

            // Model Hilux memakai empat pivot bernama wheel_rf, wheel_rf.001, dst.
            bool numberedHiluxPivot = wheelName.StartsWith("wheel_rf.") &&
                                      wheelName.Length == "wheel_rf.000".Length;

            if (standardPivot || numberedHiluxPivot)
                foundWheels.Add(child);
        }

        if (foundWheels.Count < 4)
        {
            Transform[] materialWheels = FindWheelTransformsByMaterial();
            foreach (Transform wheel in materialWheels)
            {
                if (wheel != null && !foundWheels.Contains(wheel))
                    foundWheels.Add(wheel);
            }
        }

        wheelTransforms = foundWheels.ToArray();
    }

    private Transform[] FindWheelTransformsByMaterial()
    {
        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        Bounds vehicleBounds = new Bounds(transform.position, Vector3.zero);
        bool hasBounds = false;
        foreach (Renderer candidate in renderers)
        {
            if (candidate == null || !candidate.enabled ||
                !candidate.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (!hasBounds)
            {
                vehicleBounds = candidate.bounds;
                hasBounds = true;
            }
            else
            {
                vehicleBounds.Encapsulate(candidate.bounds);
            }
        }

        if (!hasBounds)
            return new Transform[0];

        List<KeyValuePair<Transform, Vector3>> wheelCandidates =
            new List<KeyValuePair<Transform, Vector3>>();
        foreach (Renderer candidate in renderers)
        {
            if (candidate == null || !candidate.enabled ||
                !candidate.gameObject.activeInHierarchy ||
                !HasTyreMaterial(candidate))
            {
                continue;
            }

            Vector3 center = candidate.bounds.center;
            float belowBodyTop = vehicleBounds.max.y - center.y;
            if (belowBodyTop < vehicleBounds.size.y * 0.45f ||
                center.y > vehicleBounds.min.y + vehicleBounds.size.y * 0.55f)
            {
                continue;
            }

            wheelCandidates.Add(
                new KeyValuePair<Transform, Vector3>(candidate.transform, center)
            );
        }

        // Deduplicate tyre and rim meshes that share the same wheel center.
        List<KeyValuePair<Transform, Vector3>> uniqueWheels =
            new List<KeyValuePair<Transform, Vector3>>();
        foreach (KeyValuePair<Transform, Vector3> candidate in wheelCandidates)
        {
            bool duplicate = false;
            foreach (KeyValuePair<Transform, Vector3> existing in uniqueWheels)
            {
                if (Vector3.Distance(candidate.Value, existing.Value) < 0.2f)
                {
                    duplicate = true;
                    break;
                }
            }

            if (!duplicate)
                uniqueWheels.Add(candidate);
        }

        if (uniqueWheels.Count < 4)
            return new Transform[0];

        // Ambil empat titik ekstrem sepanjang sumbu depan-belakang/kiri-kanan.
        Vector3 localForward = transform.forward;
        localForward.y = 0f;
        localForward.Normalize();
        uniqueWheels.Sort((left, right) =>
            Vector3.Dot(right.Value - transform.position, localForward).CompareTo(
                Vector3.Dot(left.Value - transform.position, localForward)
            )
        );

        Transform[] result = new Transform[4];
        for (int i = 0; i < result.Length; i++)
        {
            KeyValuePair<Transform, Vector3> candidate = uniqueWheels[i];
            Transform source = candidate.Key;
            if (source.parent == null)
                return new Transform[0];

            Transform pivot = CreateWheelPivot(source, candidate.Value);
            result[i] = pivot;
        }

        return result;
    }

    private static bool HasTyreMaterial(Renderer candidate)
    {
        Material[] materials = candidate.sharedMaterials;
        foreach (Material material in materials)
        {
            if (material == null)
                continue;

            string materialName = material.name.ToLowerInvariant();
            if (materialName.Contains("tyre") ||
                materialName.Contains("tire") ||
                materialName.Contains("rubber"))
            {
                return true;
            }
        }

        return false;
    }

    private Transform CreateWheelPivot(Transform source, Vector3 wheelCenter)
    {
        Transform originalParent = source.parent;
        GameObject pivotObject = new GameObject(source.name + "_WheelPivot");
        Transform pivot = pivotObject.transform;
        pivot.SetParent(originalParent, true);
        pivot.position = wheelCenter;
        pivot.rotation = transform.rotation;
        source.SetParent(pivot, true);
        return pivot;
    }

    private void CacheWheelRotations(Vector3 forward)
    {
        if (wheelTransforms == null)
            wheelTransforms = new Transform[0];

        if (steeringWheelTransforms == null || steeringWheelTransforms.Length == 0)
        {
            List<KeyValuePair<Transform, float>> rankedWheels =
                new List<KeyValuePair<Transform, float>>();

            foreach (Transform wheel in wheelTransforms)
            {
                if (wheel == null)
                    continue;

                Vector3 fromCenter = wheel.position - rb.position;
                rankedWheels.Add(new KeyValuePair<Transform, float>(
                    wheel,
                    Vector3.Dot(fromCenter, forward)
                ));
            }

            rankedWheels.Sort((left, right) => right.Value.CompareTo(left.Value));
            int steeringCount = Mathf.Min(2, rankedWheels.Count);
            steeringWheelTransforms = new Transform[steeringCount];
            for (int i = 0; i < steeringCount; i++)
                steeringWheelTransforms[i] = rankedWheels[i].Key;
        }

        List<Transform> allWheels = new List<Transform>();
        if (wheelTransforms != null)
            allWheels.AddRange(wheelTransforms);
        if (steeringWheelTransforms != null)
        {
            foreach (Transform wheel in steeringWheelTransforms)
            {
                if (wheel != null && !allWheels.Contains(wheel))
                    allWheels.Add(wheel);
            }
        }

        foreach (Transform wheel in allWheels)
        {
            if (wheel == null)
                continue;

            wheelRestRotations[wheel] = wheel.localRotation;
            wheelSpinAngles[wheel] = 0f;
        }
    }

    private void AnimateWheels(float deltaTime)
    {
        if (wheelRestRotations.Count == 0 || rb == null || deltaTime <= 0f)
            return;

        float radius = Mathf.Max(0.01f, wheelRadius);
        Vector3 axis = localWheelAxis.sqrMagnitude > 0.001f
            ? localWheelAxis.normalized
            : Vector3.right;
        Vector3 actualForward = travelRotation * Vector3.forward;
        actualForward.y = 0f;
        if (actualForward.sqrMagnitude <= 0.001f)
            return;
        actualForward.Normalize();
        float signedDistance = Vector3.Dot(
            rb.linearVelocity,
            actualForward
        ) * deltaTime;
        float spinDelta = signedDistance / radius * Mathf.Rad2Deg;

        foreach (KeyValuePair<Transform, Quaternion> entry in wheelRestRotations)
        {
            Transform wheel = entry.Key;
            if (wheel == null)
                continue;

            float spinAngle = wheelSpinAngles[wheel] + spinDelta;
            wheelSpinAngles[wheel] = spinAngle;

            float steeringAngle = IsSteeringWheel(wheel)
                ? currentSteeringAngle
                : 0f;
            Quaternion steeringRotation = Quaternion.AngleAxis(
                steeringAngle,
                Vector3.up
            );
            Quaternion spinRotation = Quaternion.AngleAxis(spinAngle, axis);
            wheel.localRotation = entry.Value * steeringRotation * spinRotation;
        }
    }

    private bool IsSteeringWheel(Transform candidate)
    {
        if (steeringWheelTransforms == null)
            return false;

        foreach (Transform wheel in steeringWheelTransforms)
        {
            if (wheel == candidate)
                return true;
        }

        return false;
    }

    private Quaternion modelRotationCorrection = Quaternion.identity;

    private void NextWaypoint()
    {
        currentTargetSpeed = 0f;
        movementStopReason = string.Empty;
        if (loopRoute)
        {
            currentWaypoint =
                (currentWaypoint + 1) % waypoints.Length;
        }
        else
        {
            if (currentWaypoint >= waypoints.Length - 1)
            {
                routeFinished = true;
                currentSpeed = 0f;
                return;
            }

            currentWaypoint++;
        }

        Debug.Log(
            name + " [" + routeId + "] menuju " +
            waypoints[currentWaypoint].name + " (indeks " +
            currentWaypoint + ")"
        );
    }
}
