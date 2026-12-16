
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
    [SerializeField, Min(0.1f)] private float fallbackRideHeight = 0.45f;

    [Header("Pengaturan Jalur")]
    public bool loopRoute = false;
    public bool stopAtSharpCorners = true;
    public int startWaypointIndex = 0;
    public NPCVehicleRouteId routeId = NPCVehicleRouteId.Main;

    [Header("Status NPC")]
    [SerializeField] private int currentWaypoint;
    [SerializeField] private float currentSpeed;
    private bool routeFinished;
    public bool IsRouteFinished => routeFinished;
    private bool blockingCollision;
    private Quaternion travelRotation = Quaternion.identity;
    private float currentSteeringAngle;
    private float vehicleRideHeight;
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
            Debug.LogWarning(name + " belum memiliki Waypoints!");
            enabled = false;
            return;
        }

        currentWaypoint = Mathf.Clamp(
            startWaypointIndex,
            0,
            waypoints.Length - 1
        );

        AlignSpawnHeightToRoad();
        currentSpeed = Mathf.Clamp(
            speed * Mathf.Clamp01(initialSpeedFraction),
            0f,
            speed
        );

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
                if (nextIndex < waypoints.Length && waypoints[nextIndex] != null)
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
    }

    private void FixedUpdate()
    {
        if (blockingCollision)
        {
            // Berhenti memberi tenaga saat menempel pada penghalang. Kontak,
            // pantulan, dan pergeseran bodi tetap ditangani oleh Rigidbody.
            blockingCollision = false;
            rb.linearVelocity = Vector3.zero;
            currentSpeed = 0f;
            return;
        }

        if (routeFinished || waypoints == null || waypoints.Length == 0)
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
            rb.linearVelocity = Vector3.zero;
            return;
        }

        Transform target = waypoints[currentWaypoint];

        // Tetap aman untuk konfigurasi rute satu titik atau jika start index
        // diarahkan langsung ke titik terakhir.
        if (currentWaypoint >= waypoints.Length - 1)
        {
            Vector3 endpointPosition = target.position + Vector3.up * vehicleRideHeight;
            Vector3 endpointOffset = endpointPosition - rb.position;
            if (endpointOffset.sqrMagnitude <= 0.0064f)
            {
                routeFinished = true;
                currentSpeed = 0f;
                rb.linearVelocity = Vector3.zero;
                return;
            }

            Vector3 endpointDirection = endpointOffset.normalized;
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

        Vector3 targetVehiclePosition = target.position + Vector3.up * vehicleRideHeight;
        Vector3 toTarget = targetVehiclePosition - rb.position;
        Vector3 direction = new Vector3(toTarget.x, 0f, toTarget.z);
        float horizontalDistance = direction.magnitude;

        if (HasReachedCurrentWaypoint(targetVehiclePosition, horizontalDistance))
        {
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
            return;
        }

        direction.Normalize();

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
        Vector3 gradeDirection = new Vector3(
            direction.x,
            incomingSegment >= 0
                ? GetWaypointSlope(incomingSegment, incomingProgress)
                : 0f,
            direction.z
        ).normalized;
        Quaternion desiredTravelRotation =
            Quaternion.LookRotation(gradeDirection, Vector3.up);
        travelRotation = Quaternion.RotateTowards(
            travelRotation,
            desiredTravelRotation,
            rotationSpeed * Time.fixedDeltaTime
        );

        Vector3 forward = travelRotation * Vector3.forward;
        forward.y = 0f;
        forward.Normalize();

        float turnError = Vector3.SignedAngle(forward, direction, Vector3.up);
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
        currentSpeed = Mathf.MoveTowards(
            currentSpeed,
            targetSpeed,
            Mathf.Max(0f, acceleration) * Time.fixedDeltaTime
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

        // Waypoint heights provide the smooth route profile; this raycast
        // corrects it against the actual road collider and ignores traffic,
        // buildings, and trigger volumes by querying Ground only.
        if (TryGetRoadHeight(nextPosition, out float roadHeight))
        {
            float targetGroundY = roadHeight + vehicleRideHeight;
            nextPosition.y = Mathf.MoveTowards(
                nextPosition.y,
                targetGroundY,
                groundFollowSpeed * Time.fixedDeltaTime
            );
        }

        // Memberi kecepatan target melalui Rigidbody dinamis memungkinkan
        // solver fisika menahan gerak saat collider bersentuhan.
        rb.linearVelocity =
            (nextPosition - rb.position) / Time.fixedDeltaTime;
        AnimateWheels(distanceMoved);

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
        float lateralTolerance = Mathf.Max(3f, arrivalDistance * 2f);
        return lateralOffset.magnitude <= lateralTolerance;
    }

    private void OnCollisionEnter(Collision collision)
    {
        DetectBlockingContact(collision);
    }

    private void OnCollisionStay(Collision collision)
    {
        DetectBlockingContact(collision);
    }

    private void DetectBlockingContact(Collision collision)
    {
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
        spawnPosition.y = roadHeight + vehicleRideHeight;
        rb.position = spawnPosition;
    }

    private bool TryGetRoadHeight(Vector3 position, out float roadHeight)
    {
        int mask = roadSurfaceMask.value;
        if (mask == 0)
            mask = LayerMask.GetMask("Ground");

        float rayHeight = Mathf.Max(5f, groundRayOriginHeight);
        float rayDistance = Mathf.Max(30f, groundRayDistance);
        Vector3 origin = position + Vector3.up * rayHeight;
        if (mask != 0 && Physics.Raycast(
                origin,
                Vector3.down,
                out RaycastHit hit,
                rayDistance + rayHeight,
                mask,
                QueryTriggerInteraction.Ignore))
        {
            roadHeight = hit.point.y;
            return true;
        }

        roadHeight = 0f;
        return false;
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

        wheelTransforms = foundWheels.ToArray();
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

    private void AnimateWheels(float distanceMoved)
    {
        if (wheelRestRotations.Count == 0)
            return;

        float radius = Mathf.Max(0.01f, wheelRadius);
        Vector3 axis = localWheelAxis.sqrMagnitude > 0.001f
            ? localWheelAxis.normalized
            : Vector3.right;
        float spinDelta = distanceMoved / radius * Mathf.Rad2Deg;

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
            name + " menuju Waypoint_" +
            (currentWaypoint + 1)
        );
    }
}
