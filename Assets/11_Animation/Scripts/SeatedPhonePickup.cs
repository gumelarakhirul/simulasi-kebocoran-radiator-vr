using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

/// <summary>First-person reach, pickup and presentation of the phone.</summary>
public sealed class SeatedPhonePickup : MonoBehaviour
{
    private Transform phone;
    private Vector3 phoneStart, phoneCenterOffset, cameraPosition;
    private Quaternion phoneRotation, cameraRotation;
    private bool initialized, created;
    private Rigidbody body;
    private bool wasKinematic;
    private GameObject clockLabel;
    private GameObject surpriseCaption;

    public void Sample(Camera camera, float time, Dictionary<string, Transform> bones,
        Vector3 right, Vector3 forward, float size)
    {
        if (!initialized)
        {
            initialized = true;
            float nearest = float.PositiveInfinity;
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            foreach (Transform candidate in root.GetComponentsInChildren<Transform>(false))
            {
                if (!candidate.name.ToLowerInvariant().Contains("phone") || candidate.GetComponent<Renderer>() == null) continue;
                float distance = Vector3.Distance(candidate.position, bones["Hips"].position);
                if (distance < nearest) { phone = candidate; nearest = distance; }
            }
            if (phone == null)
            {
                GameObject prefab = Resources.Load<GameObject>("SequencePhone");
                if (prefab != null)
                {
                    phone = Instantiate(prefab).transform;
                    created = true;
                    Renderer renderer = phone.GetComponent<Renderer>();
                    float longest = Mathf.Max(renderer.bounds.size.x, renderer.bounds.size.y, renderer.bounds.size.z);
                    phone.localScale *= size * 0.6f / Mathf.Max(longest, 0.001f);
                    phone.position = bones["Hips"].position - right * size * 0.85f + Vector3.up * size * 0.05f;
                }
            }
            if (phone == null) { Debug.LogWarning("Phone pickup: no phone found.", this); return; }
            phoneStart = phone.position;
            phoneRotation = phone.rotation;
            phoneCenterOffset = phone.InverseTransformPoint(phone.GetComponent<Renderer>().bounds.center);
            body = phone.GetComponent<Rigidbody>();
            if (body != null) { wasKinematic = body.isKinematic; body.isKinematic = true; }
            cameraPosition = bones["Head"].position + forward * size * 0.25f + Vector3.up * size * 0.08f;
            cameraRotation = Quaternion.LookRotation((forward * 0.48f - Vector3.up).normalized, forward);
        }
        if (phone == null) return;
        camera.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
        camera.fieldOfView = 65f;
        SequenceFoley.For(gameObject).Cue("phone-pickup", time, 1.3f, "click", 0.25f);
        SequenceFoley.For(gameObject).Cue("phone-lift", time, 3.1f, "cloth", 0.3f);
        float reach = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(time / 1.1f));
        float lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((time - 1.3f) / 1.2f));
        Vector3 originalCenter = phoneStart + phoneRotation * Vector3.Scale(phoneCenterOffset, phone.lossyScale);
        float surpriseTime = time - 3.1f;
        float bringCloser = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(surpriseTime / 0.45f));
        Vector3 finalCenter = cameraPosition + camera.transform.forward * size * Mathf.Lerp(1.35f, 0.85f, bringCloser);
        Vector3 center = Vector3.Lerp(originalCenter, finalCenter, lift);
        // The phone initially lies screen-up on the sofa; rotate that face toward the lens.
        Quaternion display = Quaternion.FromToRotation(Vector3.up, -camera.transform.forward) * phoneRotation;
        phone.rotation = Quaternion.Slerp(phoneRotation, display, lift);
        phone.position = center - phone.TransformVector(phoneCenterOffset);

        // Wrist below the left edge, palm behind the phone, with fingertips wrapping
        // across its back. Positive camera-forward is behind the visible screen.
        Quaternion gripFrame = phone.rotation * Quaternion.Inverse(display);
        Vector3 gripRight = gripFrame * camera.transform.right;
        Vector3 gripUp = gripFrame * camera.transform.up;
        Vector3 gripForward = gripFrame * camera.transform.forward;
        Vector3 grip = center - gripRight * size * 0.15f
            - gripUp * size * 0.20f + gripForward * size * 0.065f;
        PoseArm("Left", bones, grip, bones["LeftArm"].position - right * size - Vector3.up * size * 0.6f, reach,
            (gripUp * 0.92f + gripRight * 0.38f).normalized, -gripForward);
        // ManHeadReaction already poses the right hand on the head each frame.
        // Leave that arm untouched throughout the phone sequence.
        // Maintain a stable grip by placing the phone relative to the solved wrist.
        if (time >= 1.3f)
            phone.position += bones["LeftHand"].position - grip;
        // Place each finger on the BACK surface instead of curling blindly around
        // a local axis, which sent the fingertips across the screen on this rig.
        Vector3 phoneCenter = phone.GetComponent<Renderer>().bounds.center;
        string[] gripFingers = { "Index", "Middle", "Ring", "Pinky" };
        for (int i = 0; i < gripFingers.Length; i++)
        {
            Transform first, second, third;
            string prefix = "LeftHand" + gripFingers[i];
            if (!bones.TryGetValue(prefix + "1", out first) || !bones.TryGetValue(prefix + "2", out second)
                || !bones.TryGetValue(prefix + "3", out third)) continue;
            Transform[] joints = { first, second, third };
            Quaternion[] original = { first.localRotation, second.localRotation, third.localRotation };
            Vector3 target = phoneCenter + gripRight * size * 0.08f
                + gripUp * size * (0.12f - i * 0.075f)
                + gripForward * size * 0.09f;
            // The model has no fingertip transform: extend the distal phalanx.
            Vector3 tipLocal = third.InverseTransformVector((third.position - second.position) * 0.8f);
            for (int iteration = 0; iteration < 5; iteration++)
            for (int j = 2; j >= 0; j--)
            {
                Vector3 tip = third.TransformPoint(tipLocal);
                Quaternion correction = Quaternion.FromToRotation(tip - joints[j].position, target - joints[j].position);
                joints[j].rotation = Quaternion.RotateTowards(Quaternion.identity, correction, 35f) * joints[j].rotation;
            }
            // Blend into the solved grip during the reach.
            for (int j = 0; j < 3; j++) joints[j].localRotation = Quaternion.Slerp(original[j], joints[j].localRotation, reach);
        }
        // Bring the thumb around the near edge onto the visible face of the phone.
        Transform thumb, thumbTip;
        if (bones.TryGetValue("LeftHandThumb1", out thumb) && bones.TryGetValue("LeftHandThumb3", out thumbTip))
        {
            Quaternion before = thumb.rotation;
            Vector3 thumbTarget = phone.GetComponent<Renderer>().bounds.center
                - gripRight * size * 0.07f - gripForward * size * 0.10f;
            Quaternion aimed = Quaternion.FromToRotation(thumbTip.position - thumb.position,
                thumbTarget - thumb.position) * before;
            thumb.rotation = Quaternion.Slerp(before, aimed, reach);
            Transform thumbMiddle;
            if (bones.TryGetValue("LeftHandThumb2", out thumbMiddle))
            {
                // Bend the distal thumb toward a point in front of the glass,
                // instead of aiming only the base through the phone body.
                Quaternion bend = Quaternion.FromToRotation(thumbTip.position - thumbMiddle.position,
                    thumbTarget - thumbMiddle.position) * thumbMiddle.rotation;
                thumbMiddle.rotation = Quaternion.Slerp(thumbMiddle.rotation, bend, reach);
                Vector3 toTip = thumbTip.position - thumbMiddle.position;
                thumbTip.rotation = Quaternion.FromToRotation(toTip,
                    gripRight - gripForward * 0.35f) * thumbTip.rotation;
            }
        }
        UpdatePhoneClock(camera, size, lift);
        ShowSurprise(surpriseTime >= 0f && surpriseTime < 2f);
        if (surpriseTime >= 0f && surpriseTime < 2f)
        {
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(surpriseTime / 0.12f))
                * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((2f - surpriseTime) / 0.25f));
            float phase = surpriseTime * Mathf.PI * 2f;
            // Apply after solving the hand so the phone does not shake in lockstep with the lens.
            camera.transform.position = cameraPosition + cameraRotation * new Vector3(
                Mathf.Sin(phase * 19f), Mathf.Sin(phase * 23f), 0f) * size * 0.009f * weight;
            camera.transform.rotation = cameraRotation * Quaternion.Euler(
                Mathf.Sin(phase * 21f) * 0.4f * weight, Mathf.Sin(phase * 17f) * 0.3f * weight,
                Mathf.Sin(phase * 25f) * 0.2f * weight);
        }
    }

    public void FollowHandMotion(Transform hand, Vector3 previousPosition, Quaternion previousRotation)
    {
        if (phone == null) return;
        Quaternion change = hand.rotation * Quaternion.Inverse(previousRotation);
        phone.SetPositionAndRotation(hand.position + change * (phone.position - previousPosition),
            change * phone.rotation);
    }

    public void ReleaseForRun()
    {
        if (phone == null) return;
        // Leave the phone on the sofa instead of carrying it into the chase.
        phone.SetPositionAndRotation(phoneStart, phoneRotation);
        if (clockLabel != null) clockLabel.SetActive(false);
    }

    private void UpdateClockVisibility(ScriptableRenderContext context, Camera camera)
    {
        if (clockLabel == null) return;
        // Evaluate after the sequence has finished moving the camera and hand.
        // The clock belongs to the display and must never show on the phone back.
        Vector3 toCamera = camera.transform.position - clockLabel.transform.position;
        clockLabel.GetComponent<Renderer>().enabled =
            Vector3.Dot(-clockLabel.transform.forward, toCamera) > 0f;
    }

    private void ShowSurprise(bool visible)
    {
        if (visible && surpriseCaption == null)
        {
            surpriseCaption = new GameObject("ASTAGA Caption", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            SceneManager.MoveGameObjectToScene(surpriseCaption, gameObject.scene);
            Canvas canvas = surpriseCaption.GetComponent<Canvas>();
            RadiatorFadeIn.BindCanvas(canvas, Camera.main);
            canvas.sortingOrder = 100;
            CanvasScaler scaler = surpriseCaption.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            GameObject panel = new GameObject("Background", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(surpriseCaption.transform, false);
            RectTransform rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.25f, 0.04f);
            rect.anchorMax = new Vector2(0.75f, 0.17f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            Image background = panel.GetComponent<Image>();
            background.color = new Color(0f, 0f, 0f, 0.72f);
            background.raycastTarget = false;
            GameObject label = new GameObject("Text", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(panel.transform, false);
            RectTransform textRect = label.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(20f, 10f);
            textRect.offsetMax = new Vector2(-20f, -10f);
            Text text = label.GetComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = "ASTAGA!!!!!";
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            text.alignment = TextAnchor.MiddleCenter;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 18;
            text.resizeTextMaxSize = 52;
            text.raycastTarget = false;
        }
        if (surpriseCaption != null) surpriseCaption.SetActive(visible);
    }

    private void UpdatePhoneClock(Camera camera, float size, float lift)
    {
        if (clockLabel == null)
        {
            clockLabel = new GameObject("Phone Screen - 14:34", typeof(TextMesh));
            clockLabel.transform.SetParent(phone, false);
            TextMesh text = clockLabel.GetComponent<TextMesh>();
            text.text = "14:34";
            text.fontSize = 96;
            text.fontStyle = FontStyle.Bold;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = Color.white;
            RenderPipelineManager.beginCameraRendering += UpdateClockVisibility;
        }
        // Follow the phone's screen plane throughout the lift, not a screen overlay.
        Quaternion display = Quaternion.FromToRotation(Vector3.up, -camera.transform.forward) * phoneRotation;
        Quaternion screenRotation = phone.rotation * Quaternion.Inverse(display);
        Vector3 screenUp = screenRotation * camera.transform.up;
        Vector3 screenNormal = screenRotation * -camera.transform.forward;
        Renderer phoneRenderer = phone.GetComponent<Renderer>();
        clockLabel.transform.rotation = Quaternion.LookRotation(-screenNormal, screenUp);
        Vector3 parentScale = phone.lossyScale;
        clockLabel.transform.localScale = new Vector3(1f / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
            1f / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)), 1f / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z)));
        TextMesh label = clockLabel.GetComponent<TextMesh>();
        // Fit the actual generated text mesh to the phone's narrow dimension.
        // TextMesh fontSize also affects its geometry, so a fixed characterSize
        // alone does not produce a reliable world-space width.
        MeshFilter phoneMesh = phone.GetComponent<MeshFilter>();
        float phoneWidth = size * 0.25f;
        float phoneHeight = size * 0.6f;
        if (phoneMesh != null && phoneMesh.sharedMesh != null)
        {
            Vector3 dimensions = Vector3.Scale(phoneMesh.sharedMesh.bounds.size, phone.lossyScale);
            float x = Mathf.Abs(dimensions.x), y = Mathf.Abs(dimensions.y), z = Mathf.Abs(dimensions.z);
            phoneHeight = Mathf.Max(x, Mathf.Max(y, z));
            Vector3 longAxis = x >= y && x >= z ? Vector3.right : y >= z ? Vector3.up : Vector3.forward;
            Vector3 phoneUp = Vector3.ProjectOnPlane(phone.TransformVector(longAxis), screenNormal).normalized;
            if (Vector3.Dot(phoneUp, screenUp) < 0f) phoneUp = -phoneUp;
            if (phoneUp.sqrMagnitude > 0.5f) screenUp = phoneUp;
            phoneWidth = x + y + z - Mathf.Min(x, Mathf.Min(y, z)) - Mathf.Max(x, Mathf.Max(y, z));
        }
        label.characterSize = 1f;
        float textWidth = clockLabel.GetComponent<Renderer>().localBounds.size.x;
        if (textWidth > 0.0001f) label.characterSize = phoneWidth * 0.72f / textWidth;
        clockLabel.transform.rotation = Quaternion.LookRotation(-screenNormal, screenUp);
        clockLabel.transform.position = phoneRenderer.bounds.center + screenUp * phoneHeight * 0.18f + screenNormal * size * 0.027f;
    }

    private static void PoseArm(string side, Dictionary<string, Transform> bones, Vector3 target,
        Vector3 pole, float blend, Vector3 fingers, Vector3 palmDirection)
    {
        Transform upper = bones[side + "Arm"], lower = bones[side + "ForeArm"], hand = bones[side + "Hand"];
        Quaternion q0 = upper.localRotation, q1 = lower.localRotation, q2 = hand.localRotation;
        Vector3 origin = upper.position, direction = (target - origin).normalized;
        float a = Vector3.Distance(origin, lower.position), b = Vector3.Distance(lower.position, hand.position);
        if (a < 0.001f || b < 0.001f) return;
        float d = Mathf.Clamp(Vector3.Distance(origin, target), Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
        float along = (a * a - b * b + d * d) / (2f * d);
        Vector3 elbow = origin + direction * along + Vector3.ProjectOnPlane(pole - origin, direction).normalized * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
        upper.rotation = Quaternion.FromToRotation(lower.position - origin, elbow - origin) * upper.rotation;
        lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, origin + direction * d - lower.position) * lower.rotation;
        Transform index, pinky, middle;
        if (bones.TryGetValue(side + "HandIndex1", out index) && bones.TryGetValue(side + "HandPinky1", out pinky) && bones.TryGetValue(side + "HandMiddle1", out middle))
        {
            Vector3 palm = Vector3.Cross(index.position - hand.position, pinky.position - hand.position).normalized * (side == "Left" ? 1f : -1f);
            hand.rotation = Quaternion.LookRotation(fingers, palmDirection) * Quaternion.Inverse(Quaternion.LookRotation(middle.position - hand.position, palm)) * hand.rotation;
        }
        Quaternion a1 = upper.localRotation, b1 = lower.localRotation, h1 = hand.localRotation;
        upper.localRotation = Quaternion.Slerp(q0, a1, blend);
        lower.localRotation = Quaternion.Slerp(q1, b1, blend);
        hand.localRotation = Quaternion.Slerp(q2, h1, blend);
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= UpdateClockVisibility;
        if (surpriseCaption != null) Destroy(surpriseCaption);
        if (clockLabel != null) Destroy(clockLabel);
        if (phone != null)
        {
            if (created) Destroy(phone.gameObject);
            else phone.SetPositionAndRotation(phoneStart, phoneRotation);
        }
        if (body != null) body.isKinematic = wasKinematic;
        initialized = false;
    }
}
