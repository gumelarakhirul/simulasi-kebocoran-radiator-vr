using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>Short procedural walk followed by a held crossed-arm pose.</summary>
[DisallowMultipleComponent]
public sealed class WomanApproachIntro : MonoBehaviour
{
    public Transform man;
    [Min(0f)] public float startDelay = 8f;
    [Min(0.1f)] public float walkDuration = 1.5f;
    [Range(0f, 1f)] public float approachInBodyHeights = 0.9f;
    [Min(0.1f)] public float crossArmsDuration = 0.8f;
    [Min(0.1f)] public float pointingDuration = 3f;
    [Min(0.1f)] public float cameraMoveDuration = 0.45f;

    private readonly Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
    private readonly Dictionary<Transform, Quaternion> rest = new Dictionary<Transform, Quaternion>();
    private Animator animator;
    private bool animatorWasEnabled;
    private Vector3 initialPosition, destination;
    private Quaternion initialRotation, facing;
    private float elapsed, height;
    private bool ready;
    private Camera shotCamera;
    private Vector3 cameraStartPosition, closePosition;
    private Quaternion cameraStartRotation, closeRotation;
    private float cameraStartFov;
    private bool shotStarted;
    private ManHeadReaction reaction;
    private GameObject captionCanvas;
    private const string Caption = "JAM BERAPA INI?!?!?!? KAMU LUPA ANAK KITA PULANG JAM SEGINI ATAU LUPA PUNYA ANAK?!?!?!?";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= Loaded;
        SceneManager.sceneLoaded += Loaded;
    }

    private static void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single)
            Attach(scene);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AttachOnPlay() { Attach(SceneManager.GetActiveScene()); }

    public static void Attach(Scene scene)
    {
        if (scene.name != RadiatorModuleFlow.IntroScene) return;
        Transform woman = null, male = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        foreach (Transform item in root.GetComponentsInChildren<Transform>(true))
        {
            if (item.name == "npc_csl_00_character_01f_02") woman = item;
            if (item.name == "npc_csl_00_character_01m_01") male = item;
        }
        if (woman == null || male == null) return;
        WomanApproachIntro intro = woman.GetComponent<WomanApproachIntro>();
        if (intro == null) intro = woman.gameObject.AddComponent<WomanApproachIntro>();
        intro.man = male;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            WakeUpCameraIntro cameraIntro = root.GetComponentInChildren<WakeUpCameraIntro>();
            if (cameraIntro != null) intro.startDelay = cameraIntro.duration;
        }
    }

    private void Start()
    {
        animator = GetComponentInChildren<Animator>();
        foreach (Transform bone in GetComponentsInChildren<Transform>(true))
        {
            string name = bone.name;
            int colon = name.LastIndexOf(':');
            if (colon >= 0) name = name.Substring(colon + 1);
            // The hair asset contains another complete skeleton under Head.
            // Prefer the body's shallower bones, regardless of traversal order.
            Transform existing;
            if (!bones.TryGetValue(name, out existing) || Depth(bone) < Depth(existing))
                bones[name] = bone;
        }
        // Use the body's humanoid avatar as the authoritative mapping when available.
        if (animator != null && animator.isHuman)
        {
            Bind("Hips", HumanBodyBones.Hips);
            Bind("Head", HumanBodyBones.Head);
            Bind("LeftArm", HumanBodyBones.LeftUpperArm);
            Bind("LeftForeArm", HumanBodyBones.LeftLowerArm);
            Bind("LeftHand", HumanBodyBones.LeftHand);
            Bind("RightArm", HumanBodyBones.RightUpperArm);
            Bind("RightForeArm", HumanBodyBones.RightLowerArm);
            Bind("RightHand", HumanBodyBones.RightHand);
            Bind("LeftUpLeg", HumanBodyBones.LeftUpperLeg);
            Bind("LeftLeg", HumanBodyBones.LeftLowerLeg);
            Bind("LeftFoot", HumanBodyBones.LeftFoot);
            Bind("RightUpLeg", HumanBodyBones.RightUpperLeg);
            Bind("RightLeg", HumanBodyBones.RightLowerLeg);
            Bind("RightFoot", HumanBodyBones.RightFoot);
            Bind("LeftHandMiddle1", HumanBodyBones.LeftMiddleProximal);
            Bind("RightHandMiddle1", HumanBodyBones.RightMiddleProximal);
        }
        string[] required = { "Hips", "Head", "LeftArm", "LeftForeArm", "LeftHand",
            "RightArm", "RightForeArm", "RightHand", "LeftUpLeg", "LeftLeg", "LeftFoot",
            "RightUpLeg", "RightLeg", "RightFoot" };
        foreach (string name in required)
        {
            if (!bones.ContainsKey(name))
            {
                Debug.LogWarning("Woman intro: missing bone " + name, this);
                enabled = false;
                return;
            }
        }
        if (man == null) { enabled = false; return; }
        foreach (Transform bone in bones.Values) rest[bone] = bone.localRotation;
        initialPosition = transform.position;
        initialRotation = transform.rotation;
        height = Mathf.Max(0.1f, Vector3.Distance(bones["Head"].position, bones["LeftFoot"].position) * 1.1f);
        Vector3 direction = Vector3.ProjectOnPlane(man.position - initialPosition, Vector3.up);
        float distance = Mathf.Min(height * approachInBodyHeights, Mathf.Max(0f, direction.magnitude - height * 0.25f));
        destination = initialPosition + direction.normalized * distance;
        facing = direction.sqrMagnitude > 0.001f ? Quaternion.LookRotation(direction) : initialRotation;
        if (animator != null) { animatorWasEnabled = animator.enabled; animator.enabled = false; }
        ready = true;
    }

    private int Depth(Transform bone)
    {
        int depth = 0;
        while (bone != null && bone != transform) { depth++; bone = bone.parent; }
        return depth;
    }

    private void Bind(string name, HumanBodyBones bone)
    {
        Transform mapped = animator.GetBoneTransform(bone);
        if (mapped != null) bones[name] = mapped;
    }

    private void LateUpdate()
    {
        if (!ready) return;
        chaseRequested = false;
        elapsed += Time.deltaTime;
        float time = elapsed - startDelay;
        if (time < 0f) return;
        foreach (var entry in rest) entry.Key.localRotation = entry.Value;
        float progress = Mathf.Clamp01(time / Mathf.Max(0.1f, walkDuration));
        float smooth = Mathf.SmoothStep(0f, 1f, progress);
        transform.position = Vector3.Lerp(initialPosition, destination, smooth);
        transform.rotation = Quaternion.Slerp(initialRotation, facing, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress * 4f)));

        SequenceFoley.For(gameObject).Steps("approach", progress * Mathf.PI * 4f, progress > 0f && progress < 1f);
        float amplitude = Mathf.Sin(progress * Mathf.PI);
        float stride = Mathf.Sin(progress * Mathf.PI * 4f) * amplitude;
        if (Vector3.Distance(initialPosition, destination) < 0.001f) stride = amplitude = 0f;
        Swing("LeftUpLeg", stride * 19f);
        Swing("RightUpLeg", -stride * 19f);
        Swing("LeftLeg", -Mathf.Max(0f, -stride) * 24f);
        Swing("RightLeg", -Mathf.Max(0f, stride) * 24f);
        Swing("LeftArm", -stride * 12f);
        Swing("RightArm", stride * 12f);
        transform.position += Vector3.up * (Mathf.Abs(Mathf.Sin(progress * Mathf.PI * 4f)) * amplitude * height * 0.008f);

        if (time >= walkDuration)
        {
            float blend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - walkDuration) / Mathf.Max(0.1f, crossArmsDuration)));
            // Derive the pose from the actual shoulders, not the imported root axes.
            Vector3 leftShoulder = bones["LeftArm"].position;
            Vector3 rightShoulder = bones["RightArm"].position;
            Vector3 across = (rightShoulder - leftShoulder).normalized;
            Vector3 up = Vector3.ProjectOnPlane(bones["Head"].position - bones["Hips"].position, across).normalized;
            Vector3 forward = Vector3.Cross(across, up).normalized;
            if (Vector3.Dot(forward, transform.forward) < 0f) forward = -forward;
            CrossArm(true, blend, leftShoulder, rightShoulder, across, up, forward);
            CrossArm(false, blend, rightShoulder, leftShoulder, across, up, forward);
            RelaxFingers("Left", blend, forward);
            RelaxFingers("Right", blend, forward);
            PlayPointingShot(time - walkDuration - crossArmsDuration - 0.5f, up, forward);
        }

        KeepCameraClearOfHair();
    }

    private void KeepCameraClearOfHair()
    {
        Camera camera = shotCamera != null ? shotCamera : Camera.main;
        if (camera == null)
            return;

        Transform head = bones["Head"];
        Vector3 center = head.position - Vector3.up * (height * 0.035f);
        Vector3 offset = camera.transform.position - center;
        float radius = height * 0.23f + camera.nearClipPlane;
        if (offset.sqrMagnitude >= radius * radius)
            return;

        // Keep the take on its original side of the actor while protecting the near plane.
        Vector3 direction = offset.sqrMagnitude > 0.0001f ? offset.normalized : -camera.transform.forward;
        camera.transform.position = center + direction * radius;
    }

    private void PlayPointingShot(float time, Vector3 up, Vector3 forward)
    {
        if (time < 0f) return;
        if (!shotStarted)
        {
            shotCamera = Camera.main;
            if (shotCamera == null) return;
            shotStarted = true;
            cameraStartPosition = shotCamera.transform.position;
            cameraStartRotation = shotCamera.transform.rotation;
            cameraStartFov = shotCamera.fieldOfView;
            // Upper-body close-up, slightly below the eyes, like the reference.
            Vector3 focus = bones["Head"].position - up * height * 0.13f;
            closePosition = focus + forward * height * 0.7f + up * height * 0.025f;
            closeRotation = Quaternion.LookRotation(focus - closePosition, up);
        }
        if (shotCamera == null) return;
        float move = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / Mathf.Max(0.1f, cameraMoveDuration)));
        shotCamera.transform.SetPositionAndRotation(Vector3.Lerp(cameraStartPosition, closePosition, move),
            Quaternion.Slerp(cameraStartRotation, closeRotation, move));
        shotCamera.fieldOfView = Mathf.Lerp(cameraStartFov, 48f, move);

        float gestureTime = time - cameraMoveDuration;
        float duration = Mathf.Max(0.1f, pointingDuration);
        SetCaptionVisible(gestureTime >= 0f && gestureTime < duration);
        if (gestureTime >= duration)
        {
            if (reaction == null && man != null)
            {
                reaction = man.GetComponent<ManHeadReaction>();
                if (reaction == null) reaction = man.gameObject.AddComponent<ManHeadReaction>();
            }
            if (reaction != null)
            {
                reaction.Sample(shotCamera, gestureTime - duration, cameraMoveDuration);
                float replyTime = gestureTime - duration - Mathf.Max(0.1f, cameraMoveDuration)
                    - reaction.sceneDuration - 5.1f - 2f * Mathf.Max(0.1f, cameraMoveDuration) - 2.2f;
                if (chaseRequested) ApplyChase();
                else if (replyTime >= 8f) ThrowLeftShoe(replyTime - 8f);
                else if (replyTime >= 0f) ReachOwnShoe(replyTime);
            }
            return;
        }
        if (gestureTime < 0f || gestureTime >= duration) return;
        float weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(gestureTime / 0.2f))
            * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((duration - gestureTime) / 0.25f));
        PointLeftAtCamera(gestureTime, weight, up, forward);

        // Absolute offsets prevent camera drift. The shake ends exactly with the gesture.
        float phase = gestureTime * Mathf.PI * 2f;
        Vector3 offset = new Vector3(Mathf.Sin(phase * 19f), Mathf.Sin(phase * 23f + 0.7f), 0f)
            * (height * 0.0015f * weight);
        shotCamera.transform.position = closePosition + closeRotation * offset;
        shotCamera.transform.rotation = closeRotation * Quaternion.Euler(
            Mathf.Sin(phase * 21f) * 0.35f * weight,
            Mathf.Sin(phase * 17f) * 0.25f * weight,
            Mathf.Sin(phase * 25f) * 0.2f * weight);
    }

    private RemovedRightShoe secondShoe;
    private bool chaseRequested;
    private float chaseTime, chaseStrideWeight;
    private Vector3 chaseTarget, chaseDirection;

    public void RequestChase(float time, Vector3 position, Vector3 direction, float strideWeight)
    {
        chaseRequested = true;
        chaseTime = time;
        chaseDirection = direction;
        chaseTarget = position;
        chaseStrideWeight = strideWeight;
    }

    private void ApplyChase()
    {
        foreach (var entry in rest) entry.Key.localRotation = entry.Value;
        Vector3 originalHips = bones["Hips"].position;
        Vector3 goal = chaseTarget;
        goal.y = originalHips.y;
        float enter = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(chaseTime / 1.2f));
        Vector3 hips = Vector3.Lerp(originalHips, goal, enter);
        transform.rotation = Quaternion.LookRotation(chaseDirection, Vector3.up);
        transform.position += hips - bones["Hips"].position;
        float distance = Vector3.Distance(originalHips, hips);
        float phase = distance / Mathf.Max(height * 0.55f, 0.001f) * Mathf.PI * 2f;
        float moving = enter * chaseStrideWeight;
        SequenceFoley.For(gameObject).Steps("chase", phase, moving > 0.1f, 0.25f);
        float stride = Mathf.Sin(phase) * moving;
        Swing("LeftUpLeg", stride * 30f);
        Swing("RightUpLeg", -stride * 30f);
        Swing("LeftLeg", -Mathf.Max(0f, -stride) * 50f);
        Swing("RightLeg", -Mathf.Max(0f, stride) * 50f);
        Swing("LeftArm", -stride * 30f);
        Swing("RightArm", stride * 30f);
        Swing("LeftForeArm", -35f * moving);
        Swing("RightForeArm", -35f * moving);
        transform.position += Vector3.up * Mathf.Abs(Mathf.Sin(phase)) * height * 0.012f * moving;
    }

    private void ThrowLeftShoe(float time)
    {
        SequenceFoley.For(gameObject).Cue("left-windup", time, 0.65f, "cloth");
        // The second shoe is already in her left hand when the camera returns.
        foreach (var entry in bones)
            if (entry.Key == "RightArm" || entry.Key == "RightForeArm" || entry.Key.StartsWith("RightHand")
                || entry.Key == "LeftArm" || entry.Key == "LeftForeArm" || entry.Key.StartsWith("LeftHand"))
                entry.Value.localRotation = rest[entry.Value];
        Transform upper = bones["LeftArm"], lower = bones["LeftForeArm"], hand = bones["LeftHand"];
        Vector3 outward = (upper.position - bones["RightArm"].position).normalized;
        Vector3 direction = Vector3.ProjectOnPlane(man.position - transform.position, Vector3.up).normalized;
        Vector3 raised = upper.position + outward * height * 0.10f
            + transform.forward * height * 0.20f + Vector3.up * height * 0.07f;
        Vector3 windup = upper.position + outward * height * 0.18f
            - transform.forward * height * 0.045f + Vector3.up * height * 0.16f;
        Vector3 extension = upper.position + direction * height * 0.30f;
        float pull = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 0.65f) / 0.6f));
        float swing = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 1.25f) / 0.3f));
        Vector3 target = Vector3.Lerp(Vector3.Lerp(raised, windup, pull), extension, swing);
        SolveArm(upper, lower, hand, target, upper.position + outward * height * 0.35f - Vector3.up * height * 0.06f);
        hand.localRotation = rest[hand];
        float grip = 1f - Mathf.Clamp01((time - 1.4f) / 0.15f);
        foreach (string finger in new[] { "Index", "Middle", "Ring", "Pinky", "Thumb" })
        for (int joint = 1; joint <= 3; joint++)
        {
            Transform digit;
            if (bones.TryGetValue("LeftHand" + finger + joint, out digit))
                digit.localRotation = rest[digit] * Quaternion.AngleAxis((finger == "Thumb" ? 15f : 30f) * grip, Vector3.forward);
        }
        if (secondShoe == null)
        {
            secondShoe = gameObject.AddComponent<RemovedRightShoe>();
            secondShoe.Take(bones["LeftFoot"], bones["RightFoot"], hand, true);
        }
        if (time >= 1.5f) secondShoe.ThrowAt(man);
    }

    private void ReachOwnShoe(float time)
    {
        SequenceFoley.For(gameObject).Cue("bend", time, 0.5f, "cloth");
        SequenceFoley.For(gameObject).Cue("shoe-off", time, 2f, "cloth");
        SequenceFoley.For(gameObject).Cue("windup", time, 3.5f, "cloth");
        // First release the crossed arms into the original relaxed standing pose.
        float release = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / 0.4f));
        foreach (string side in new[] { "Left", "Right" })
        foreach (var entry in bones)
        {
            if (entry.Key == side + "Arm" || entry.Key == side + "ForeArm" || entry.Key.StartsWith(side + "Hand"))
                entry.Value.localRotation = Quaternion.Slerp(entry.Value.localRotation, rest[entry.Value], release);
        }
        float stand = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 2.1f) / 1f));
        float bend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 0.5f) / 0.9f)) * (1f - stand);
        Transform hips = bones["Hips"];
        hips.rotation = Quaternion.AngleAxis(35f * bend, transform.right) * hips.rotation;
        Transform spine;
        if (bones.TryGetValue("Spine", out spine))
            spine.rotation = Quaternion.AngleAxis(10f * bend, transform.right) * spine.rotation;
        // Keep the feet planted while the pelvis folds forward.
        foreach (string side in new[] { "Left", "Right" })
        {
            Transform thigh = bones[side + "UpLeg"];
            thigh.rotation = Quaternion.AngleAxis(-35f * bend, transform.right) * thigh.rotation;
        }
        float reach = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 0.85f) / 1f));
        foreach (string side in new[] { "Left", "Right" })
        {
            Transform upper = bones[side + "Arm"], lower = bones[side + "ForeArm"], hand = bones[side + "Hand"];
            Quaternion a = upper.localRotation, b = lower.localRotation, h = hand.localRotation;
            float sign = side == "Right" ? 1f : -1f;
            Vector3 target = bones[side + "Foot"].position + transform.forward * height * 0.045f
                + Vector3.up * height * (side == "Right" ? 0.025f : 0.08f);
            Vector3 raised = upper.position + transform.right * sign * height * 0.10f
                + transform.forward * height * 0.24f + Vector3.up * height * 0.025f;
            target = Vector3.Lerp(target, raised, stand);
            if (side == "Right" && time >= 3.5f)
            {
                float pull = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 3.5f) / 0.6f));
                float swing = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 4.1f) / 0.3f));
                Vector3 windup = upper.position - transform.forward * height * 0.045f
                    + Vector3.up * height * 0.16f + transform.right * height * 0.18f;
                Vector3 throwDirection = Vector3.ProjectOnPlane(man.position - transform.position, Vector3.up).normalized;
                Vector3 extension = upper.position + throwDirection * height * 0.30f;
                target = Vector3.Lerp(Vector3.Lerp(raised, windup, pull), extension, swing);
            }
            float armBlend = side == "Left" ? reach * (1f - stand) : reach;
            float throwBlend = side == "Right"
                ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 3.5f) / 0.35f)) : 0f;
            Vector3 normalPole = upper.position + transform.right * sign * height * 0.25f + transform.forward * height * 0.2f;
            Vector3 throwPole = upper.position + transform.right * height * 0.35f
                - Vector3.up * height * 0.06f;
            SolveArm(upper, lower, hand, target,
                Vector3.Lerp(normalPole, throwPole, throwBlend));
            // Restore the wrist's neutral relation to the forearm for the throw.
            // A fixed world-up wrist target folded the hand backward during wind-up.
            Quaternion neutralWrist = lower.rotation * rest[hand];
            Transform middle;
            if (bones.TryGetValue(side + "HandMiddle1", out middle))
                hand.rotation = Quaternion.FromToRotation(middle.position - hand.position,
                    Vector3.Lerp(transform.forward + Vector3.down * 0.3f,
                        transform.forward * 0.35f + Vector3.up, stand)) * hand.rotation;
            Quaternion a1 = upper.localRotation, b1 = lower.localRotation, h1 = hand.localRotation;
            upper.localRotation = Quaternion.Slerp(a, a1, armBlend);
            lower.localRotation = Quaternion.Slerp(b, b1, armBlend);
            hand.localRotation = Quaternion.Slerp(h, h1, armBlend);
            if (side == "Right")
            {
                // The shoe is parented to the hand: tilt the whole grip together.
                // From the woman's front, the shoe's toe rises diagonally to screen-right.
                hand.rotation = Quaternion.AngleAxis(45f * stand, -transform.forward) * hand.rotation;
                hand.rotation = Quaternion.Slerp(hand.rotation, neutralWrist, throwBlend);
            }
            foreach (string finger in new[] { "Index", "Middle", "Ring", "Pinky", "Thumb" })
            for (int joint = 1; joint <= 3; joint++)
            {
                Transform digit;
                if (bones.TryGetValue(side + "Hand" + finger + joint, out digit))
                    digit.localRotation = rest[digit] * Quaternion.AngleAxis((finger == "Thumb" ? 15f : 30f) * armBlend
                        * (side == "Right" ? 1f - Mathf.Clamp01((time - 4.25f) / 0.15f) : 1f), Vector3.forward);
            }
        }
        if (time >= 2f && GetComponent<RemovedRightShoe>() == null)
            gameObject.AddComponent<RemovedRightShoe>().Take(bones["RightFoot"], bones["LeftFoot"], bones["RightHand"]);
        if (time >= 4.35f)
        {
            RemovedRightShoe shoe = GetComponent<RemovedRightShoe>();
            if (shoe != null) shoe.ThrowAt(man);
        }
    }

    private void PointLeftAtCamera(float time, float weight, Vector3 up, Vector3 forward)
    {
        Transform upper = bones["LeftArm"], lower = bones["LeftForeArm"], hand = bones["LeftHand"];
        Quaternion foldedUpper = upper.localRotation, foldedLower = lower.localRotation, foldedHand = hand.localRotation;
        Vector3 direction = (closePosition - upper.position).normalized;
        float reach = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position);
        float jab = 0.5f + 0.5f * Mathf.Sin(time * Mathf.PI * 2f * 3f);
        Vector3 outward = (bones["LeftArm"].position - bones["RightArm"].position).normalized;
        Vector3 target = upper.position + direction * reach * Mathf.Lerp(0.65f, 0.85f, jab)
            + outward * reach * 0.16f;
        SolveArm(upper, lower, hand, target, upper.position - up * reach * 0.55f
            + outward * reach * 0.65f + forward * reach * 0.35f);

        // Finger-base positions define the palm plane independently of finger curl.
        Transform index, pinky;
        if (bones.TryGetValue("LeftHandIndex1", out index) &&
            bones.TryGetValue("LeftHandPinky1", out pinky))
        {
            Vector3 fingerDirection = index.position - hand.position;
            Vector3 palmNormal = Vector3.Cross(fingerDirection, pinky.position - hand.position).normalized;
            Vector3 aim = (closePosition - hand.position).normalized;
            // Resolve wrist roll as well as aim, keeping the palm facing down.
            Vector3 palmDown = Vector3.ProjectOnPlane(-up, aim).normalized;
            hand.rotation = Quaternion.LookRotation(aim, palmDown)
                * Quaternion.Inverse(Quaternion.LookRotation(fingerDirection, palmNormal)) * hand.rotation;
        }
        Quaternion pointUpper = upper.localRotation, pointLower = lower.localRotation, pointHand = hand.localRotation;
        upper.localRotation = Quaternion.Slerp(foldedUpper, pointUpper, weight);
        lower.localRotation = Quaternion.Slerp(foldedLower, pointLower, weight);
        hand.localRotation = Quaternion.Slerp(foldedHand, pointHand, weight);

        foreach (string finger in new[] { "Index", "Middle", "Ring", "Pinky", "Thumb" })
        for (int joint = 1; joint <= 3; joint++)
        {
            Transform bone;
            if (!bones.TryGetValue("LeftHand" + finger + joint, out bone)) continue;
            Quaternion folded = bone.localRotation;
            bone.localRotation = rest[bone];
            // This rig's left finger bones extend along -X; +Z bends them into the palm.
            float curl = finger == "Index" ? 0f : finger == "Thumb" ? 32f : (joint == 1 ? 65f : 80f);
            Quaternion pointed = bone.localRotation * Quaternion.AngleAxis(curl, Vector3.forward);
            bone.localRotation = Quaternion.Slerp(folded, pointed, weight);
        }
    }

    private void Swing(string name, float angle)
    {
        Transform bone = bones[name];
        bone.rotation = Quaternion.AngleAxis(angle, transform.right) * bone.rotation;
    }

    private void CrossArm(bool left, float blend, Vector3 shoulder, Vector3 oppositeShoulder,
        Vector3 across, Vector3 up, Vector3 forward)
    {
        string side = left ? "Left" : "Right";
        Transform upper = bones[side + "Arm"], lower = bones[side + "ForeArm"], hand = bones[side + "Hand"];
        Quaternion upperRest = upper.localRotation, lowerRest = lower.localRotation, handRest = hand.localRotation;
        float sign = left ? 1f : -1f;
        float armLength = Vector3.Distance(upper.position, lower.position);
        // Both elbows point down beside the ribs. Each wrist reaches the opposite
        // upper arm, with one forearm above the other, like folded arms.
        Vector3 target = oppositeShoulder - across * sign * armLength * 0.38f
            - up * armLength * (left ? 0.62f : 0.88f)
            + forward * armLength * (left ? 1.02f : 0.83f);
        Vector3 pole = shoulder - up * armLength
            - across * sign * armLength * (left ? 0.6f : 0.22f) + forward * armLength * 0.85f;
        SolveArm(upper, lower, hand, target, pole);
        // Align the fingers along the opposite arm instead of leaving the wrist
        // in its original hanging-hand orientation.
        Transform middle;
        if (bones.TryGetValue(side + "HandMiddle1", out middle))
        {
            Vector3 fingers = middle.position - hand.position;
            Vector3 desired = (across * sign + up * 0.12f - forward * 0.22f).normalized;
            Transform index, pinky;
            if (bones.TryGetValue(side + "HandIndex1", out index) &&
                bones.TryGetValue(side + "HandPinky1", out pinky))
            {
                // Rotate the whole palm toward the opposite arm, not toward the viewer.
                Vector3 palm = Vector3.Cross(index.position - hand.position,
                    pinky.position - hand.position).normalized * (left ? 1f : -1f);
                hand.rotation = Quaternion.LookRotation(desired, -forward)
                    * Quaternion.Inverse(Quaternion.LookRotation(fingers, palm)) * hand.rotation;
            }
            else hand.rotation = Quaternion.FromToRotation(fingers, desired) * hand.rotation;
        }
        Quaternion upperPose = upper.localRotation, lowerPose = lower.localRotation;
        Quaternion handPose = hand.localRotation;
        upper.localRotation = Quaternion.Slerp(upperRest, upperPose, blend);
        lower.localRotation = Quaternion.Slerp(lowerRest, lowerPose, blend);
        hand.localRotation = Quaternion.Slerp(handRest, handPose, blend);
    }

    private void RelaxFingers(string side, float blend, Vector3 forward)
    {
        // A loose wrap around the other upper arm, rather than straight, spread fingers.
        string[] fingers = { "Index", "Middle", "Ring", "Pinky", "Thumb" };
        foreach (string finger in fingers)
        {
            for (int joint = 1; joint <= 3; joint++)
            {
                Transform bone;
                if (!bones.TryGetValue(side + "Hand" + finger + joint, out bone)) continue;
                Transform child;
                Vector3 direction;
                if (joint < 3 && bones.TryGetValue(side + "Hand" + finger + (joint + 1), out child))
                    direction = (child.position - bone.position).normalized;
                else direction = (bone.position - bone.parent.position).normalized;
                Vector3 curlAxis = Vector3.Cross(direction, -forward).normalized;
                float angle = finger == "Thumb" ? 10f : (joint == 1 ? 12f : joint == 2 ? 23f : 16f);
                bone.rotation = Quaternion.AngleAxis(angle * blend, curlAxis) * bone.rotation;
            }
        }
    }

    private static void SolveArm(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 pole)
    {
        Vector3 origin = upper.position;
        float a = Vector3.Distance(origin, lower.position), b = Vector3.Distance(lower.position, hand.position);
        if (a < 0.0001f || b < 0.0001f) return;
        Vector3 direction = (target - origin).normalized;
        float distance = Mathf.Clamp(Vector3.Distance(origin, target), Mathf.Abs(a - b) + 0.0001f, a + b - 0.0001f);
        float along = (a * a - b * b + distance * distance) / (2f * distance);
        Vector3 bend = Vector3.ProjectOnPlane(pole - origin, direction).normalized;
        Vector3 elbow = origin + direction * along + bend * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
        upper.rotation = Quaternion.FromToRotation(lower.position - origin, elbow - origin) * upper.rotation;
        lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, origin + direction * distance - lower.position) * lower.rotation;
    }

    private void SetCaptionVisible(bool visible)
    {
        if (visible && captionCanvas == null)
        {
            captionCanvas = new GameObject("Pointing Caption", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            SceneManager.MoveGameObjectToScene(captionCanvas, gameObject.scene);
            Canvas canvas = captionCanvas.GetComponent<Canvas>();
            RadiatorFadeIn.BindCanvas(canvas, Camera.main);
            canvas.sortingOrder = 100;
            CanvasScaler scaler = captionCanvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject panel = new GameObject("Caption Background", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(captionCanvas.transform, false);
            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.06f, 0.04f);
            panelRect.anchorMax = new Vector2(0.94f, 0.24f);
            panelRect.offsetMin = panelRect.offsetMax = Vector2.zero;
            Image background = panel.GetComponent<Image>();
            background.color = new Color(0f, 0f, 0f, 0.72f);
            background.raycastTarget = false;

            GameObject label = new GameObject("Caption Text", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(panel.transform, false);
            RectTransform labelRect = label.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(24f, 12f);
            labelRect.offsetMax = new Vector2(-24f, -12f);
            Text text = label.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = Caption;
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 18;
            text.resizeTextMaxSize = 42;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.raycastTarget = false;
        }
        if (captionCanvas != null) captionCanvas.SetActive(visible);
    }

    private void OnDisable()
    {
        if (captionCanvas != null) Destroy(captionCanvas);
        if (shotStarted && shotCamera != null)
        {
            shotCamera.transform.SetPositionAndRotation(cameraStartPosition, cameraStartRotation);
            shotCamera.fieldOfView = cameraStartFov;
        }
        shotStarted = false;
        if (!ready) return;
        foreach (var entry in rest) if (entry.Key != null) entry.Key.localRotation = entry.Value;
        transform.SetPositionAndRotation(initialPosition, initialRotation);
        if (animator != null) animator.enabled = animatorWasEnabled;
        ready = false;
    }
}
