using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

/// <summary>Seated reaction, sampled by WomanApproachIntro after her dialogue.</summary>
[DisallowMultipleComponent]
public sealed class ManHeadReaction : MonoBehaviour
{
    private readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
    private readonly Dictionary<Transform, Quaternion> rest = new Dictionary<Transform, Quaternion>();
    private readonly Dictionary<Transform, Quaternion> standingTorso = new Dictionary<Transform, Quaternion>();
    private Animator animator;
    private bool animatorEnabled, initialized, valid;
    private Vector3 shotPosition, shotFocus, bodyRight, bodyForward;
    private float size;
    public float sceneDuration = 2.5f;
    private GameObject caption;
    private SeatedPhonePickup pickup;
    private bool transitionCaptured;
    private Vector3 transitionPosition;
    private Quaternion transitionRotation;
    private float transitionFov;
    private const float ReturnShakeDelay = 0.2f;
    private Vector3 seatedPosition;
    private Quaternion seatedRotation;
    private float chasePovStart = -1f;
    private Renderer doorHandle;
    private DoorScript.Door exitDoor;
    private bool doorOpened;
    // The knob mesh contains the hinges and both levers. This point is on the room-side lever.
    private static readonly Vector3 DoorGripLocal = new Vector3(-0.13f, 0.20f, -0.10f);
    private Vector3 doorShotPosition, doorShotFocus;
    private Renderer[] povHair;
    private Image endingFade;
    private readonly List<Vector3> runPath = new List<Vector3>();
    private float runPathLength;
    private Transform woman;

    private int Depth(Transform bone)
    {
        int result = 0;
        while (bone != null && bone != transform) { result++; bone = bone.parent; }
        return result;
    }

    private void Initialize()
    {
        initialized = true;
        seatedPosition = transform.position;
        seatedRotation = transform.rotation;
        WomanApproachIntro womanSequence = FindAnyObjectByType<WomanApproachIntro>();
        if (womanSequence != null) woman = womanSequence.transform;
        animator = GetComponent<Animator>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        foreach (Transform bone in GetComponentsInChildren<Transform>(true))
        {
            string name = bone.name.Substring(bone.name.LastIndexOf(':') + 1);
            Transform existing;
            if (!bones.TryGetValue(name, out existing) || Depth(bone) < Depth(existing)) bones[name] = bone;
        }
        string[] names = { "Head", "Hips", "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm", "RightHand" };
        HumanBodyBones[] ids = { HumanBodyBones.Head, HumanBodyBones.Hips, HumanBodyBones.LeftUpperArm,
            HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, HumanBodyBones.RightUpperArm,
            HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand };
        for (int i = 0; i < names.Length; i++)
        {
            if (animator != null && animator.isHuman)
            {
                Transform mapped = animator.GetBoneTransform(ids[i]);
                if (mapped != null) bones[names[i]] = mapped;
            }
            if (!bones.ContainsKey(names[i])) { Debug.LogWarning("Man reaction: missing " + names[i], this); return; }
        }
        foreach (Transform bone in bones.Values) rest[bone] = bone.localRotation;
        // The scene starts seated, so those cached rotations are not a neutral
        // standing pose. Recover the model's actual bind rotations for the torso.
        standingTorso.Clear();
        foreach (SkinnedMeshRenderer skin in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (skin.sharedMesh == null) continue;
            Matrix4x4[] bind = skin.sharedMesh.bindposes;
            Transform[] rig = skin.bones;
            if (bind.Length != rig.Length) continue;
            var indices = new Dictionary<Transform, int>();
            for (int i = 0; i < rig.Length; i++) if (rig[i] != null) indices[rig[i]] = i;
            foreach (string name in new[] { "Hips", "Spine", "Spine1", "Spine2", "Neck", "Head" })
            {
                Transform bone;
                int childIndex, parentIndex;
                if (!bones.TryGetValue(name, out bone) || standingTorso.ContainsKey(bone)
                    || bone.parent == null || !indices.TryGetValue(bone, out childIndex)
                    || !indices.TryGetValue(bone.parent, out parentIndex)) continue;
                standingTorso[bone] = (bind[parentIndex] * bind[childIndex].inverse).rotation;
            }
        }
        if (animator != null) { animatorEnabled = animator.enabled; animator.enabled = false; }
        bodyRight = (bones["RightArm"].position - bones["LeftArm"].position).normalized;
        bodyForward = Vector3.Cross(bodyRight, Vector3.up).normalized;
        size = Vector3.Distance(bones["LeftArm"].position, bones["LeftForeArm"].position);
        povHair = System.Array.FindAll(GetComponentsInChildren<Renderer>(true),
            renderer => renderer.name.StartsWith("npc_haircut_", System.StringComparison.Ordinal));
        float nearestHandle = float.PositiveInfinity;
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        foreach (Renderer candidate in root.GetComponentsInChildren<Renderer>())
        {
            string label = candidate.name.ToLowerInvariant();
            if (!label.Contains("knob") && !label.Contains("handle") && !label.Contains("gagang")) continue;
            // This scene's exit is the white wood door, not other furniture handles.
            Transform ancestor = candidate.transform;
            bool exitDoor = false;
            while (ancestor != null)
            {
                if (ancestor.name.Contains("Door_1_White")) exitDoor = true;
                ancestor = ancestor.parent;
            }
            if (!exitDoor) continue;
            float distance = Vector3.Distance(candidate.bounds.center, bones["Hips"].position);
            if (distance < nearestHandle)
            {
                nearestHandle = distance;
                doorHandle = candidate;
                this.exitDoor = candidate.GetComponentInParent<DoorScript.Door>();
            }
        }
        if (exitDoor != null && exitDoor.TryGetComponent(out Renderer leaf))
        {
            Bounds closedDoor = leaf.bounds;
            Vector3 grip = doorHandle.transform.TransformPoint(DoorGripLocal);
            Vector3 roomSide = Vector3.ProjectOnPlane(leaf.transform.forward, Vector3.up).normalized;
            if (Vector3.Dot(bones["Hips"].position - closedDoor.center, roomSide) < 0f)
                roomSide = -roomSide;
            Vector3 latchSide = Vector3.ProjectOnPlane(grip - closedDoor.center, Vector3.up);
            latchSide = Vector3.ProjectOnPlane(latchSide, roomSide).normalized;
            doorShotFocus = Vector3.Lerp(closedDoor.center, grip, 0.55f) + roomSide * size * 0.8f;
            doorShotPosition = doorShotFocus + roomSide * (closedDoor.size.y * 0.72f)
                + latchSide * (closedDoor.size.y * 0.32f) + Vector3.up * size * 0.55f;
        }
        shotFocus = bones["Head"].position - Vector3.up * size * 0.85f;
        // View from the man's right: show the sofa extending toward the side table.
        // A stronger lateral offset creates the reference's three-quarter angle.
        shotPosition = shotFocus + bodyForward * size * 3.8f + bodyRight * size * 2.4f
            + Vector3.up * size * 0.95f;
        valid = true;
    }

    public void Sample(Camera camera, float time, float moveDuration = 0.45f)
    {
        if (!initialized) Initialize();
        if (!valid || camera == null) return;
        transform.position = seatedPosition;
        transform.rotation = seatedRotation;
        if (!transitionCaptured)
        {
            transitionCaptured = true;
            transitionPosition = camera.transform.position;
            transitionRotation = camera.transform.rotation;
            transitionFov = camera.fieldOfView;
        }
        float transition = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / Mathf.Max(0.1f, moveDuration)));
        time -= Mathf.Max(0.1f, moveDuration);
        ShowCaption(time >= 0f && time < sceneDuration);
        float pickupTime = time - sceneDuration;
        time = Mathf.Clamp(time, 0f, sceneDuration);
        foreach (var entry in rest) entry.Key.localRotation = entry.Value;
        // Follow a raised curved path while rotating toward the seated man.
        Vector3 position = Vector3.Lerp(transitionPosition, shotPosition, transition)
            + Vector3.up * (Mathf.Sin(transition * Mathf.PI) * size * 0.35f);
        camera.transform.SetPositionAndRotation(position, Quaternion.Slerp(transitionRotation,
            Quaternion.LookRotation(shotFocus - shotPosition, Vector3.up), transition));
        camera.fieldOfView = Mathf.Lerp(transitionFov, 48f, transition);
        Transform head = bones["Head"];
        float turn = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / 0.65f));
        Vector3 look = (shotPosition - head.position).normalized;
        Quaternion delta = Quaternion.FromToRotation(bodyForward, look);
        head.rotation = Quaternion.Slerp(Quaternion.identity, delta, turn) * head.rotation;
        float lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 0.35f) / 1f));
        Vector3 right = delta * bodyRight;
        Vector3 forward = delta * bodyForward;
        HoldHead("Left", -1f, lift, head.position, right, forward);
        HoldHead("Right", 1f, lift, head.position, right, forward);
        if (pickupTime >= 0f)
        {
            if (pickup == null) pickup = gameObject.AddComponent<SeatedPhonePickup>();
            pickup.Sample(camera, pickupTime, bones, bodyRight, bodyForward, size);
            if (pickupTime >= 5.1f)
            {
                // Return to the exact reverse shot after the two-second ASTAGA beat.
                float returnMove = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((pickupTime - 5.1f) / Mathf.Max(0.1f, moveDuration)));
                Vector3 returnStart = camera.transform.position;
                Quaternion returnRotation = camera.transform.rotation;
                camera.transform.SetPositionAndRotation(Vector3.Lerp(returnStart, shotPosition, returnMove)
                    + Vector3.up * Mathf.Sin(returnMove * Mathf.PI) * size * 0.35f,
                    Quaternion.Slerp(returnRotation, Quaternion.LookRotation(shotFocus - shotPosition, Vector3.up), returnMove));
                camera.fieldOfView = Mathf.Lerp(camera.fieldOfView, 48f, returnMove);
                HoldHead("Right", 1f, 1f, head.position, right, forward);
                float returnTime = pickupTime - 5.1f - Mathf.Max(0.1f, moveDuration);
                ShowCaption(returnTime >= 0f && returnTime < 2f + ReturnShakeDelay);
                if (returnTime < 2f + ReturnShakeDelay)
                {
                    if (returnTime >= 0f) caption.GetComponentInChildren<Text>().text = "TERUS ANAK KITA GIMANA?!?!?!";

                }
                else
                {
                    // transitionPosition/Rotation captured the woman's close-up.
                    float replyMoveTime = returnTime - (2f + ReturnShakeDelay);
                    float replyMove = Mathf.SmoothStep(0f, 1f,
                        Mathf.Clamp01(replyMoveTime / Mathf.Max(0.1f, moveDuration)));
                    Quaternion manRotation = Quaternion.LookRotation(shotFocus - shotPosition, Vector3.up);
                    camera.transform.SetPositionAndRotation(Vector3.Lerp(shotPosition, transitionPosition, replyMove)
                        + Vector3.up * Mathf.Sin(replyMove * Mathf.PI) * size * 0.35f,
                        Quaternion.Slerp(manRotation, transitionRotation, replyMove));
                    camera.fieldOfView = Mathf.Lerp(48f, transitionFov, replyMove);
                    float replyTime = replyMoveTime - Mathf.Max(0.1f, moveDuration);
                    ShowCaption(replyTime >= 0f && replyTime < 2f);
                    if (replyTime >= 0f && replyTime < 2f)
                    {
                        caption.GetComponentInChildren<Text>().text = "YA JEMPUT LAH!!!!";

                    }
                    // Shoe release is at replyTime 4.35; flight lasts 0.65 seconds.
                    // Show the man before impact, then dodge the fixed original target.
                    if (replyTime >= 4.5f)
                    {
                        float dodgeTime = replyTime - 4.5f;
                        camera.transform.SetPositionAndRotation(shotPosition,
                            Quaternion.LookRotation(shotFocus - shotPosition, Vector3.up));
                        camera.fieldOfView = 48f;
                        float dodge = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(dodgeTime / 0.28f));
                        Transform phoneHand = bones["LeftHand"];
                        Vector3 previousHandPosition = phoneHand.position;
                        Quaternion previousHandRotation = phoneHand.rotation;
                        // A small seated shift avoids the fixed shoe target without
                        // leaning the torso or holding the exaggerated dodge pose.
                        transform.position = seatedPosition + bodyRight * size * 1.8f * dodge;
                        // Follow the larger sidestep so he remains in frame.
                        Vector3 dodgeFocus = shotFocus + bodyRight * size * 1.8f * dodge;
                        camera.transform.rotation = Quaternion.LookRotation(dodgeFocus - shotPosition, Vector3.up);
                        pickup.FollowHandMotion(phoneHand, previousHandPosition, previousHandRotation);
                        SettleAfterDodge(camera, dodgeTime);
                        ShowCaption(dodgeTime < 1.5f);
                        if (dodgeTime < 1.5f) caption.GetComponentInChildren<Text>().text = "SAYANG!!!";
                        if (dodgeTime >= 1.5f)
                        {
                            float pointTime = dodgeTime - 1.5f;
                            PointAtWoman(pointTime);
                            ShowCaption(pointTime < 2f);
                            if (pointTime < 2f)
                            {
                                caption.GetComponentInChildren<Text>().text = "KAMU BERANI LEMPA-";
                                float shake = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(pointTime / 0.1f))
                                    * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((2f - pointTime) / 0.2f));
                                float phase = pointTime * Mathf.PI * 2f;
                                camera.transform.position += camera.transform.right * Mathf.Sin(phase * 19f) * size * 0.009f * shake
                                    + camera.transform.up * Mathf.Sin(phase * 23f) * size * 0.009f * shake;
                                camera.transform.rotation *= Quaternion.Euler(Mathf.Sin(phase * 21f) * 0.4f * shake,
                                    Mathf.Sin(phase * 17f) * 0.3f * shake, Mathf.Sin(phase * 25f) * 0.2f * shake);
                            }
                            else
                            {
                                float reply = pointTime - 2f;
                                float pan = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(reply / Mathf.Max(0.1f, moveDuration)));
                                Vector3 start = camera.transform.position;
                                Quaternion rotation = camera.transform.rotation;
                                camera.transform.SetPositionAndRotation(Vector3.Lerp(start, transitionPosition, pan)
                                    + Vector3.up * Mathf.Sin(pan * Mathf.PI) * size * 0.35f,
                                    Quaternion.Slerp(rotation, transitionRotation, pan));
                                camera.fieldOfView = Mathf.Lerp(48f, transitionFov, pan);
                                ShowCaption(reply < 2.5f);
                                if (reply < 2.5f) caption.GetComponentInChildren<Text>().text = "CEPAT JEMPUT!!!!!";
                                if (reply >= 1.55f)
                                {
                                    ShowCaption(false);
                                    RunAway(camera, reply - 1.55f);
                                }
                            }
                        }
                    }
                }
            }
        }
    }

    private void RunAway(Camera camera, float time)
    {
        Vector3 focus = shotFocus + bodyRight * size * 1.8f + Vector3.up * size * 0.5f;
        camera.transform.SetPositionAndRotation(shotPosition, Quaternion.LookRotation(focus - shotPosition, Vector3.up));
        camera.fieldOfView = 58f;
        // Reverse the previous travel direction to match the requested exit.
        Vector3 runDirection = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
        float doorDistance = float.PositiveInfinity;
        if (doorHandle != null)
        {
            Vector3 toDoor = Vector3.ProjectOnPlane(doorHandle.transform.TransformPoint(DoorGripLocal) - bones["Hips"].position, Vector3.up);
            runDirection = toDoor.normalized;
            doorDistance = Mathf.Max(0f, toDoor.magnitude - size * 1.15f);
        }
        float stand = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / 0.4f));
        float runTime = Mathf.Max(0f, time - 0.4f);
        float travel = size * 5f * (runTime < 0.2f ? runTime * runTime / 0.4f : runTime - 0.1f);
        Vector3 pathOffset = runDirection * travel;
        if (doorHandle != null)
        {
            if (runPath.Count == 0) BuildRunPath(bones["Hips"].position,
                bones["Hips"].position + runDirection * doorDistance);
            doorDistance = runPathLength;
            Vector3 point = SampleRunPath(travel, out runDirection);
            pathOffset = point - runPath[0];
        }
        float moving = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(runTime / 0.2f));
        Transform hand = bones["LeftHand"];
        Vector3 handPosition = hand.position;
        Quaternion handRotation = hand.rotation;
        // Measure the seated leg height before extending the legs.
        Transform thigh, shin, foot;
        float rise = size;
        if (bones.TryGetValue("RightUpLeg", out thigh) && bones.TryGetValue("RightLeg", out shin)
            && bones.TryGetValue("RightFoot", out foot))
            rise = Mathf.Max(0f, Vector3.Distance(thigh.position, shin.position)
                + Vector3.Distance(shin.position, foot.position) - (thigh.position.y - foot.position.y));
        Quaternion turn = Quaternion.FromToRotation(bodyForward, runDirection);
        Vector3 hipsBeforeTurn = bones["Hips"].position;
        transform.rotation = Quaternion.Slerp(Quaternion.identity, turn, stand) * seatedRotation;
        // Imported characters can have an offset root. Rotate around the hips,
        // otherwise turning swings the entire body to the opposite screen edge.
        Vector3 pivotCorrection = hipsBeforeTurn - bones["Hips"].position;
        float arrivalTime = doorDistance / Mathf.Max(size * 5f, 0.001f) + 0.1f;
        float atDoor = runTime - arrivalTime;
        travel = Mathf.Min(travel, doorDistance);
        moving *= Mathf.Clamp01((doorDistance - travel) / Mathf.Max(size * 0.8f, 0.001f));
        // One complete stride per travelled stride length, rather than rapidly
        // cycling the legs independently of the character's speed.
        float phase = travel / Mathf.Max(size * 3f, 0.001f) * Mathf.PI * 2f;
        SequenceFoley.For(gameObject).Steps("run", phase, moving > 0.1f, 0.45f);
        SequenceFoley.For(gameObject).Cue("stand", time, 0f, "cloth");
        transform.position = seatedPosition + bodyRight * size * 1.8f + pivotCorrection + pathOffset
            + Vector3.up * (rise * stand + Mathf.Abs(Mathf.Sin(phase)) * size * 0.07f * moving);
        foreach (string name in new[] { "Spine", "Spine1", "Head", "RightArm", "RightForeArm", "RightHand", "LeftArm", "LeftForeArm", "LeftHand" })
        {
            Transform bone;
            if (bones.TryGetValue(name, out bone)) bone.localRotation = Quaternion.Slerp(bone.localRotation, rest[bone], stand);
        }
        // The cached rest pose is seated. Extending only the legs preserves its
        // pelvic tilt and lumbar arch, so straighten the torso before the leg solve.
        AlignStandingTorso(runDirection, stand, moving);
        foreach (string side in new[] { "Left", "Right" })
        {
            if (!bones.TryGetValue(side + "UpLeg", out thigh) || !bones.TryGetValue(side + "Leg", out shin)
                || !bones.TryGetValue(side + "Foot", out foot)) continue;
            float stride = Mathf.Sin(phase + (side == "Left" ? 0f : Mathf.PI)) * moving;
            Vector3 upperDirection = (Vector3.down + runDirection * stride * 0.85f).normalized;
            Quaternion upperTurn = Quaternion.FromToRotation(shin.position - thigh.position, upperDirection);
            thigh.rotation = Quaternion.Slerp(Quaternion.identity, upperTurn, stand) * thigh.rotation;
            Vector3 lowerDirection = (Vector3.down - runDirection * Mathf.Max(0f, -stride) * 1.2f).normalized;
            Quaternion lowerTurn = Quaternion.FromToRotation(foot.position - shin.position, lowerDirection);
            shin.rotation = Quaternion.Slerp(Quaternion.identity, lowerTurn, stand) * shin.rotation;
            Transform toe;
            if (bones.TryGetValue(side + "ToeBase", out toe))
                foot.rotation = Quaternion.Slerp(Quaternion.identity,
                    Quaternion.FromToRotation(toe.position - foot.position, runDirection), stand) * foot.rotation;
        }
        foreach (string side in new[] { "Left", "Right" })
        {
            Transform arm = bones[side + "Arm"], forearm = bones[side + "ForeArm"], wrist = bones[side + "Hand"];
            Vector3 swing = Vector3.down + runDirection * Mathf.Sin(phase + (side == "Right" ? Mathf.PI : 0f)) * 0.4f * moving;
            arm.rotation = Quaternion.Slerp(Quaternion.identity,
                Quaternion.FromToRotation(forearm.position - arm.position, swing), stand) * arm.rotation;
            forearm.rotation = Quaternion.Slerp(Quaternion.identity,
                Quaternion.FromToRotation(wrist.position - forearm.position, swing), stand) * forearm.rotation;
            wrist.localRotation = rest[wrist];
            foreach (var entry in bones)
                if (entry.Key.StartsWith(side + "Hand")) entry.Value.localRotation = rest[entry.Value];
        }
        pickup.ReleaseForRun();
        if (woman != null && runTime > 0f)
        {
            WomanApproachIntro sequence = woman.GetComponent<WomanApproachIntro>();
            if (sequence != null)
            {
                Vector3 followDirection;
                Vector3 follow = runPath.Count > 0 ? SampleRunPath(Mathf.Max(0f, travel - size * 5f), out followDirection)
                    : bones["Hips"].position - runDirection * size * 5f;
                float settle = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(atDoor / 0.45f));
                sequence.RequestChase(runTime, follow, runDirection, 1f - settle);
            }
        }
        Vector3 viewport = camera.WorldToViewportPoint(bones["Hips"].position);
        if (chasePovStart < 0f && runTime > 0.4f
            && (viewport.x < -0.2f || viewport.x > 1.2f || viewport.z < 0f || atDoor >= 0f)) chasePovStart = time;
        SetPovHairHidden(chasePovStart >= 0f && atDoor < 0f);
        if (chasePovStart >= 0f)
        {
            float povTime = time - chasePovStart;
            float glance = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((povTime - 0.35f) / 0.65f));
            // Hold the backward glance for one second, then face the run again.
            float faceForward = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((povTime - 2f) / 0.65f));
            glance *= 1f - faceForward;
            Vector3 lookDirection = Quaternion.AngleAxis(165f * glance, Vector3.up) * runDirection;
            Vector3 eye = bones["Head"].position + Vector3.up * size * 0.25f;
            camera.transform.SetPositionAndRotation(eye,
                Quaternion.LookRotation(lookDirection, Vector3.up));
            camera.fieldOfView = 72f;
        }
        if (doorHandle != null && atDoor >= 0f)
        {
            ReachDoorHandle(atDoor);
            if (exitDoor != null && doorShotPosition != doorShotFocus)
            {
                camera.transform.SetPositionAndRotation(doorShotPosition,
                    Quaternion.LookRotation(doorShotFocus - doorShotPosition, Vector3.up));
                camera.fieldOfView = 54f;
            }
        }
    }

    private void SetPovHairHidden(bool hidden)
    {
        if (povHair == null)
            return;
        foreach (Renderer hair in povHair)
            if (hair != null)
                hair.forceRenderingOff = hidden;
    }

    private void AlignStandingTorso(Vector3 forward, float blend, float moving)
    {
        var chain = new List<Transform>();
        foreach (string name in new[] { "Hips", "Spine", "Spine1", "Spine2", "Neck", "Head" })
        {
            Transform bone;
            if (bones.TryGetValue(name, out bone)) chain.Add(bone);
        }
        foreach (Transform bone in chain)
        {
            Quaternion neutral;
            if (standingTorso.TryGetValue(bone, out neutral))
                bone.localRotation = Quaternion.Slerp(bone.localRotation, neutral, blend);
        }
        // Align the complete neutral torso vertically. Rotating every vertebra
        // toward world-up independently can exaggerate the skin's lumbar curve.
        if (chain.Count < 2) return;
        Transform pelvis = chain[0];
        Transform top = chain[chain.Count - 1];
        Vector3 torsoAxis = top.position - pelvis.position;
        if (torsoAxis.sqrMagnitude > 0.000001f)
            pelvis.rotation = Quaternion.Slerp(Quaternion.identity,
                Quaternion.FromToRotation(torsoAxis, Vector3.up), blend) * pelvis.rotation;
    }

    private void BuildRunPath(Vector3 start, Vector3 finish)
    {
        start.y = finish.y = 0f;
        var tables = new Dictionary<Transform, Bounds>();
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
        {
            Transform table = renderer.transform;
            while (table != null)
            {
                string name = table.name.ToLowerInvariant();
                if (name.Contains("table") || name.Contains("meja")) break;
                table = table.parent;
            }
            if (table == null) continue;
            Bounds bounds;
            if (tables.TryGetValue(table, out bounds)) bounds.Encapsulate(renderer.bounds);
            else bounds = renderer.bounds;
            tables[table] = bounds;
        }
        var obstacles = new List<Bounds>();
        var nodes = new List<Vector3> { start, finish };
        foreach (Bounds original in tables.Values)
        {
            Bounds box = original;
            box.center = new Vector3(box.center.x, 0f, box.center.z);
            box.size = new Vector3(box.size.x + size * 1.4f, 10f, box.size.z + size * 1.4f);
            obstacles.Add(box);
            float margin = size * 0.15f;
            foreach (float x in new[] { box.min.x - margin, box.max.x + margin })
            foreach (float z in new[] { box.min.z - margin, box.max.z + margin }) nodes.Add(new Vector3(x, 0f, z));
        }
        int count = nodes.Count;
        float[] distances = new float[count];
        int[] previous = new int[count];
        bool[] visited = new bool[count];
        for (int i = 0; i < count; i++) { distances[i] = float.PositiveInfinity; previous[i] = -1; }
        distances[0] = 0f;
        for (int step = 0; step < count; step++)
        {
            int best = -1;
            for (int i = 0; i < count; i++)
                if (!visited[i] && (best < 0 || distances[i] < distances[best])) best = i;
            if (best < 0 || float.IsPositiveInfinity(distances[best])) break;
            if (best == 1) break;
            visited[best] = true;
            for (int next = 0; next < count; next++)
            {
                if (next == best || visited[next]) continue;
                Vector3 delta = nodes[next] - nodes[best];
                float length = delta.magnitude;
                bool blocked = false;
                foreach (Bounds box in obstacles)
                {
                    float hit;
                    if (box.IntersectRay(new Ray(nodes[best], delta.normalized), out hit) && hit < length)
                    { blocked = true; break; }
                }
                if (!blocked && distances[best] + length < distances[next])
                { distances[next] = distances[best] + length; previous[next] = best; }
            }
        }
        if (previous[1] < 0)
        {
            Debug.LogWarning("No clear route to door: holding position rather than crossing a table.", this);
            runPath.Add(start); runPath.Add(start);
        }
        else
        {
            for (int index = 1; index >= 0; index = previous[index]) runPath.Add(nodes[index]);
            runPath.Reverse();
        }
        runPathLength = 0f;
        for (int i = 1; i < runPath.Count; i++) runPathLength += Vector3.Distance(runPath[i - 1], runPath[i]);
    }

    private Vector3 SampleRunPath(float distance, out Vector3 direction)
    {
        direction = bodyForward;
        for (int i = 1; i < runPath.Count; i++)
        {
            Vector3 delta = runPath[i] - runPath[i - 1];
            float length = delta.magnitude;
            if (length > 0.001f) direction = delta / length;
            if (distance <= length) return runPath[i - 1] + direction * distance;
            distance -= length;
        }
        return runPath[runPath.Count - 1];
    }

    private void ReachDoorHandle(float time)
    {
        Vector3 handleCenter = doorHandle.transform.TransformPoint(DoorGripLocal);
        Vector3 target = handleCenter;
        Transform upper = bones["RightArm"], lower = bones["RightForeArm"], hand = bones["RightHand"];
        // Grip solving only rotates arm bones; it must not translate the body or POV.
        Vector3 gripDirection = (target - upper.position).normalized;
        // Place the palm over the handle, leaving the wrist outside the mesh.
        Transform palmBase;
        float palmLength = bones.TryGetValue("RightHandMiddle1", out palmBase)
            ? Vector3.Distance(hand.position, palmBase.position) * 0.75f : size * 0.22f;
        target -= gripDirection * palmLength;
        float release = doorOpened ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 1.85f) / 0.45f)) : 0f;
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 0.35f) / 0.85f)) * (1f - release);
        Quaternion q0 = upper.localRotation, q1 = lower.localRotation, q2 = hand.localRotation;
        Vector3 origin = upper.position, direction = (target - origin).normalized;
        float a = Vector3.Distance(origin, lower.position), b = Vector3.Distance(lower.position, hand.position);
        float d = Mathf.Clamp(Vector3.Distance(origin, target), Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
        float along = (a * a - b * b + d * d) / (2f * d);
        Vector3 bend = Vector3.ProjectOnPlane(Vector3.down + transform.right * 0.5f, direction).normalized;
        Vector3 elbow = origin + direction * along + bend * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
        upper.rotation = Quaternion.FromToRotation(lower.position - origin, elbow - origin) * upper.rotation;
        lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, origin + direction * d - lower.position) * lower.rotation;
        Transform middle;
        if (bones.TryGetValue("RightHandMiddle1", out middle))
            hand.rotation = Quaternion.FromToRotation(middle.position - hand.position, direction) * hand.rotation;
        // Recompute the wrist target from the palm's actual rotated offset.
        // Keep the elbow low and solve again without moving the camera or body.
        if (palmBase != null)
        {
            Quaternion wrist = hand.rotation;
            Vector3 palmOffset = (palmBase.position - hand.position) * 0.75f;
            Vector3 preciseWrist = handleCenter - palmOffset;
            direction = (preciseWrist - upper.position).normalized;
            d = Mathf.Clamp(Vector3.Distance(upper.position, preciseWrist), Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
            along = (a * a - b * b + d * d) / (2f * d);
            bend = Vector3.ProjectOnPlane(Vector3.down + transform.right * 0.25f, direction).normalized;
            elbow = upper.position + direction * along + bend * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, elbow - upper.position) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position,
                upper.position + direction * d - lower.position) * lower.rotation;
            hand.rotation = wrist;
        }
        Quaternion p0 = upper.localRotation, p1 = lower.localRotation, p2 = hand.localRotation;
        upper.localRotation = Quaternion.Slerp(q0, p0, blend);
        lower.localRotation = Quaternion.Slerp(q1, p1, blend);
        hand.localRotation = Quaternion.Slerp(q2, p2, blend);
        float grip = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 1.05f) / 0.3f)) * (1f - release);
        foreach (string finger in new[] { "Index", "Middle", "Ring", "Pinky", "Thumb" })
        for (int j = 1; j <= 3; j++)
        {
            Transform digit;
            if (bones.TryGetValue("RightHand" + finger + j, out digit))
                digit.localRotation = rest[digit] * Quaternion.AngleAxis((finger == "Thumb" ? 20f : 45f) * grip, Vector3.forward);
        }
        Vector3 palmLocal = palmBase != null
            ? hand.InverseTransformPoint(Vector3.Lerp(hand.position, palmBase.position, 0.75f)) : Vector3.zero;
        float gap = Vector3.Distance(hand.TransformPoint(palmLocal), handleCenter);
        bool touching = gap < size * 0.08f;
        if (touching && !doorOpened)
        {
            SequenceFoley.For(gameObject).Cue("handle", time, 1.3f, "click", 0.4f);
            if (time >= 1.65f)
            {
                doorOpened = true;
                if (exitDoor != null)
                    exitDoor.OpenDoor();
                else
                    SequenceFoley.For(gameObject).Cue("door", time, 1.65f, "door", 0.55f);
            }
        }

        if (endingFade == null)
        {
            GameObject overlay = new GameObject("Door Ending Fade", typeof(RectTransform), typeof(Canvas));
            Canvas canvas = overlay.GetComponent<Canvas>();
            RadiatorFadeIn.BindCanvas(canvas, Camera.main);
            canvas.sortingOrder = 1000;
            GameObject panel = new GameObject("Black", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(overlay.transform, false);
            endingFade = panel.GetComponent<Image>();
            endingFade.raycastTarget = false;
            RectTransform rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        endingFade.color = new Color(0f, 0f, 0f, doorOpened
            ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 2.35f) / 0.8f)) : 0f);
        bool doorAudioPlaying = exitDoor != null && exitDoor.asource != null && exitDoor.asource.isPlaying;
        if (endingFade.color.a >= 1f && !doorAudioPlaying && !SequenceFoley.For(gameObject).IsPlaying)
            RadiatorModuleFlow.FinishIntro();
    }

    private void PointAtWoman(float time)
    {
        float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / 0.4f));
        Transform upper = bones["RightArm"], lower = bones["RightForeArm"], hand = bones["RightHand"];
        Quaternion q0 = upper.localRotation, q1 = lower.localRotation, q2 = hand.localRotation;
        Vector3 aimTarget = woman != null
            ? woman.position + Vector3.up * (bones["Head"].position.y - transform.position.y)
            : transitionPosition;
        Vector3 origin = upper.position, direction = (aimTarget - origin).normalized;
        float a = Vector3.Distance(origin, lower.position), b = Vector3.Distance(lower.position, hand.position);
        float jab = time < 2f ? Mathf.Sin(time * Mathf.PI * 6f) : 0f;
        float distance = (a + b) * (0.76f + jab * 0.06f);
        distance = Mathf.Clamp(distance, Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
        float along = (a * a - b * b + distance * distance) / (2f * distance);
        Vector3 outward = (upper.position - bones["LeftArm"].position).normalized;
        Vector3 bend = Vector3.ProjectOnPlane(outward - Vector3.up, direction).normalized;
        Vector3 elbow = origin + direction * along + bend * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
        upper.rotation = Quaternion.FromToRotation(lower.position - origin, elbow - origin) * upper.rotation;
        lower.rotation = Quaternion.FromToRotation(hand.position - lower.position,
            origin + direction * distance - lower.position) * lower.rotation;
        Transform index, pinky, indexNext;
        if (bones.TryGetValue("RightHandIndex1", out index) && bones.TryGetValue("RightHandPinky1", out pinky)
            && bones.TryGetValue("RightHandIndex2", out indexNext))
        {
            Vector3 fingerDirection = indexNext.position - index.position;
            Vector3 palm = -Vector3.Cross(index.position - hand.position, pinky.position - hand.position).normalized;
            Vector3 aim = (aimTarget - hand.position).normalized;
            hand.rotation = Quaternion.LookRotation(aim, Vector3.ProjectOnPlane(Vector3.down, aim).normalized)
                * Quaternion.Inverse(Quaternion.LookRotation(fingerDirection, palm)) * hand.rotation;
        }
        Quaternion p0 = upper.localRotation, p1 = lower.localRotation, p2 = hand.localRotation;
        upper.localRotation = Quaternion.Slerp(q0, p0, blend);
        lower.localRotation = Quaternion.Slerp(q1, p1, blend);
        hand.localRotation = Quaternion.Slerp(q2, p2, blend);
        Vector3 pointDirection = (aimTarget - hand.position).normalized;
        Vector3 palmDown = Vector3.ProjectOnPlane(Vector3.down, pointDirection).normalized;
        foreach (string finger in new[] { "Index", "Middle", "Ring", "Pinky", "Thumb" })
        {
            Transform first, second, third;
            string prefix = "RightHand" + finger;
            if (!bones.TryGetValue(prefix + "1", out first) || !bones.TryGetValue(prefix + "2", out second)
                || !bones.TryGetValue(prefix + "3", out third)) continue;
            Transform[] joints = { first, second, third };
            // Capture the distal direction before rotating any parent joint.
            Vector3 tipDirection = third.InverseTransformDirection(third.position - second.position);
            if (finger == "Thumb")
            {
                Transform middleKnuckle;
                if (!bones.TryGetValue("RightHandMiddle2", out middleKnuckle)) continue;
                // Tuck the thumb across the curled fingers, instead of using
                // the downward finger-curl direction that left it hanging.
                Vector3 target = middleKnuckle.position + palmDown * size * 0.045f;
                Vector3 tipLocal = third.InverseTransformVector((third.position - second.position) * 0.7f);
                Quaternion[] original = { first.localRotation, second.localRotation, third.localRotation };
                for (int iteration = 0; iteration < 5; iteration++)
                for (int j = 2; j >= 0; j--)
                {
                    Transform digit = joints[j];
                    Quaternion correction = Quaternion.FromToRotation(third.TransformPoint(tipLocal) - digit.position,
                        target - digit.position);
                    digit.rotation = Quaternion.RotateTowards(Quaternion.identity, correction, 20f) * digit.rotation;
                    digit.localRotation = Quaternion.RotateTowards(original[j], digit.localRotation, j == 0 ? 65f : 55f);
                }
                for (int j = 0; j < joints.Length; j++)
                    joints[j].localRotation = Quaternion.Slerp(original[j], joints[j].localRotation, blend);
                continue;
            }
            Vector3 curlAxis = Vector3.Cross(pointDirection, palmDown).normalized;
            for (int j = 0; j < joints.Length; j++)
            {
                Transform digit = joints[j];
                Vector3 current = j < 2 ? joints[j + 1].position - digit.position : digit.TransformDirection(tipDirection);
                // Solve in world space; the right-hand bone axes are not a
                // mirrored copy of the woman's left-hand local Z axes.
                float angle = finger == "Index" ? 0f : 55f + j * 65f;
                Vector3 desired = Quaternion.AngleAxis(angle, curlAxis) * pointDirection;
                digit.rotation = Quaternion.Slerp(Quaternion.identity,
                    Quaternion.FromToRotation(current, desired), blend) * digit.rotation;
            }
        }
    }

    private void SettleAfterDodge(Camera camera, float time)
    {
        Transform chestHand = bones["LeftHand"];
        Vector3 beforeTurnPosition = chestHand.position;
        Quaternion beforeTurnRotation = chestHand.rotation;
        float faceBlend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / 0.6f));
        Vector3 facingCamera = Vector3.ProjectOnPlane(camera.transform.position - bones["Hips"].position, Vector3.up).normalized;
        float yaw = Vector3.SignedAngle(bodyForward, facingCamera, Vector3.up);
        Transform torso;
        if (bones.TryGetValue("Spine", out torso))
            torso.rotation = Quaternion.AngleAxis(yaw * faceBlend, Vector3.up) * torso.rotation;
        pickup.FollowHandMotion(chestHand, beforeTurnPosition, beforeTurnRotation);
        float lower = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / 0.6f));
        foreach (var entry in bones)
            if (entry.Key == "RightArm" || entry.Key == "RightForeArm" || entry.Key.StartsWith("RightHand"))
                entry.Value.localRotation = Quaternion.Slerp(entry.Value.localRotation, rest[entry.Value], lower);

        Transform head = bones["Head"];
        float look = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 0.3f) / 0.55f));
        Vector3 currentForward = Quaternion.AngleAxis(yaw * faceBlend, Vector3.up)
            * (shotPosition - (shotFocus + Vector3.up * size * 0.85f)).normalized;
        Quaternion faceCamera = Quaternion.FromToRotation(currentForward, camera.transform.position - head.position) * head.rotation;
        head.rotation = Quaternion.Slerp(head.rotation, faceCamera, look);

        Transform upper = bones["LeftArm"], forearm = bones["LeftForeArm"], hand = bones["LeftHand"];
        Vector3 oldPosition = hand.position;
        Quaternion oldRotation = hand.rotation;
        Quaternion upperRest = upper.localRotation, lowerRest = forearm.localRotation, wristRest = hand.localRotation;
        float lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 0.65f) / 0.75f));
        Vector3 chest = (bones["LeftArm"].position + bones["RightArm"].position) * 0.5f - Vector3.up * size * 0.35f;
        Vector3 front = Vector3.ProjectOnPlane(camera.transform.position - chest, Vector3.up).normalized;
        Vector3 target = chest + front * size * 0.95f - bodyRight * size * 0.25f - Vector3.up * size * 0.2f;
        Vector3 origin = upper.position, direction = (target - origin).normalized;
        float a = Vector3.Distance(origin, forearm.position), b = Vector3.Distance(forearm.position, hand.position);
        float distance = Mathf.Clamp(Vector3.Distance(origin, target), Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
        float along = (a * a - b * b + distance * distance) / (2f * distance);
        Vector3 pole = origin - bodyRight * size - Vector3.up * size;
        Vector3 elbow = origin + direction * along + Vector3.ProjectOnPlane(pole - origin, direction).normalized
            * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
        upper.rotation = Quaternion.FromToRotation(forearm.position - origin, elbow - origin) * upper.rotation;
        forearm.rotation = Quaternion.FromToRotation(hand.position - forearm.position, origin + direction * distance - forearm.position) * forearm.rotation;
        Transform middle;
        if (bones.TryGetValue("LeftHandMiddle1", out middle))
        {
            // Continue the forearm direction through the palm instead of bending
            // the wrist upright. In this shot this tilts the grip to viewer-left.
            Vector3 palmDirection = (hand.position - forearm.position).normalized;
            hand.rotation = Quaternion.FromToRotation(middle.position - hand.position, palmDirection) * hand.rotation;
        }
        Quaternion upperPose = upper.localRotation, lowerPose = forearm.localRotation, wristPose = hand.localRotation;
        upper.localRotation = Quaternion.Slerp(upperRest, upperPose, lift);
        forearm.localRotation = Quaternion.Slerp(lowerRest, lowerPose, lift);
        hand.localRotation = Quaternion.Slerp(wristRest, wristPose, lift);
        pickup.FollowHandMotion(hand, oldPosition, oldRotation);
    }

    private void HoldHead(string side, float sign, float blend, Vector3 head, Vector3 right, Vector3 forward)
    {
        Transform upper = bones[side + "Arm"], lower = bones[side + "ForeArm"], hand = bones[side + "Hand"];
        Quaternion a0 = upper.localRotation, b0 = lower.localRotation, h0 = hand.localRotation;
        Vector3 target = head + right * sign * size * 0.32f + Vector3.up * size * 0.22f + forward * size * 0.12f;
        Vector3 pole = upper.position + right * sign * size * 1.4f + forward * size * 0.55f;
        Vector3 origin = upper.position, direction = (target - origin).normalized;
        float a = Vector3.Distance(origin, lower.position), b = Vector3.Distance(lower.position, hand.position);
        if (a < 0.001f || b < 0.001f) return;
        float distance = Mathf.Clamp(Vector3.Distance(origin, target), Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
        float along = (a * a - b * b + distance * distance) / (2f * distance);
        Vector3 elbow = origin + direction * along + Vector3.ProjectOnPlane(pole - origin, direction).normalized
            * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
        upper.rotation = Quaternion.FromToRotation(lower.position - origin, elbow - origin) * upper.rotation;
        lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, origin + direction * distance - lower.position) * lower.rotation;
        Transform middle, index, pinky;
        if (bones.TryGetValue(side + "HandMiddle1", out middle) && bones.TryGetValue(side + "HandIndex1", out index)
            && bones.TryGetValue(side + "HandPinky1", out pinky))
        {
            Vector3 palm = Vector3.Cross(index.position - hand.position, pinky.position - hand.position).normalized * -sign;
            Vector3 fingers = (Vector3.up - right * sign * 0.35f).normalized;
            hand.rotation = Quaternion.LookRotation(fingers, -right * sign)
                * Quaternion.Inverse(Quaternion.LookRotation(middle.position - hand.position, palm)) * hand.rotation;
        }
        Quaternion a1 = upper.localRotation, b1 = lower.localRotation, h1 = hand.localRotation;
        upper.localRotation = Quaternion.Slerp(a0, a1, blend);
        lower.localRotation = Quaternion.Slerp(b0, b1, blend);
        hand.localRotation = Quaternion.Slerp(h0, h1, blend);
        foreach (string finger in new[] { "Index", "Middle", "Ring", "Pinky" })
        for (int joint = 1; joint <= 3; joint++)
        {
            Transform bone;
            if (bones.TryGetValue(side + "Hand" + finger + joint, out bone))
                bone.localRotation = rest[bone] * Quaternion.AngleAxis((joint == 1 ? 12f : 20f) * blend, Vector3.forward);
        }
    }

    private void ShowCaption(bool visible)
    {
        if (visible && caption == null)
        {
            caption = new GameObject("Man Reaction Caption", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            SceneManager.MoveGameObjectToScene(caption, gameObject.scene);
            Canvas canvas = caption.GetComponent<Canvas>();
            RadiatorFadeIn.BindCanvas(canvas, Camera.main);
            canvas.sortingOrder = 100;
            CanvasScaler scaler = caption.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            GameObject panel = new GameObject("Background", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(caption.transform, false);
            RectTransform rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.06f, 0.04f);
            rect.anchorMax = new Vector2(0.94f, 0.18f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            Image background = panel.GetComponent<Image>();
            background.color = new Color(0f, 0f, 0f, 0.72f);
            background.raycastTarget = false;
            GameObject label = new GameObject("Text", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(panel.transform, false);
            RectTransform textRect = label.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(24f, 12f);
            textRect.offsetMax = new Vector2(-24f, -12f);
            Text text = label.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = "HAH? ini emang udah jam 14.00?!?!";
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 18;
            text.resizeTextMaxSize = 42;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.raycastTarget = false;
        }
        if (caption != null) caption.SetActive(visible);
    }

    private void OnDisable()
    {
        SetPovHairHidden(false);
        if (endingFade != null) Destroy(endingFade.transform.parent.gameObject);
        if (caption != null) Destroy(caption);
        if (!valid) return;
        transform.position = seatedPosition;
        transform.rotation = seatedRotation;
        foreach (var entry in rest) if (entry.Key != null) entry.Key.localRotation = entry.Value;
        if (animator != null) animator.enabled = animatorEnabled;
        initialized = valid = false;
        transitionCaptured = false;
        chasePovStart = -1f;
        runPath.Clear();
    }
}
