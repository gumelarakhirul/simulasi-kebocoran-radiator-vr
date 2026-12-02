using System.Collections.Generic;
using UnityEngine;

public sealed class RemovedRightShoe : MonoBehaviour
{
    private readonly Dictionary<SkinnedMeshRenderer, Mesh> originals = new Dictionary<SkinnedMeshRenderer, Mesh>();
    private readonly List<Mesh> generated = new List<Mesh>();
    private GameObject held;
    private bool thrown;
    private Vector3 flightStart, flightTarget;
    private Quaternion flightRotation;
    private float flightTime, arcHeight;
    private float flightDuration = 0.65f;

    public void ThrowAt(Transform man)
    {
        if (thrown || held == null || man == null) return;
        thrown = true;
        SequenceFoley.For(gameObject).Cue("throw-" + GetEntityId(), 0f, 0f, "whoosh", 0.7f);
        flightStart = held.GetComponent<Renderer>().bounds.center;
        flightRotation = held.transform.rotation;
        Transform hips = null;
        foreach (Transform bone in man.GetComponentsInChildren<Transform>())
            if (bone.name == "Hips") { hips = bone; break; }
        float distance = Vector3.Distance(transform.position, man.position);
        // Aim at the seated man's lap, then leave the shoe resting there.
        flightTarget = hips != null ? hips.position + man.forward * 0.2f : man.position + Vector3.up;
        arcHeight = Mathf.Max(0.25f, distance * 0.15f);
        held.transform.SetParent(null, true);
        flightTime = 0f;
    }

    private void LateUpdate()
    {
        if (!thrown || held == null) return;
        flightTime += Time.deltaTime;
        SequenceFoley.For(gameObject).Cue("impact-" + GetEntityId(), flightTime, flightDuration, "impact", 0.55f);
        float t = Mathf.Clamp01(flightTime / flightDuration);
        Vector3 center = Vector3.Lerp(flightStart, flightTarget, t)
            + Vector3.up * (4f * arcHeight * t * (1f - t));
        float settle = Mathf.Clamp01((flightTime - flightDuration) / 0.32f);
        Vector3 travel = Vector3.ProjectOnPlane(flightTarget - flightStart, Vector3.up).normalized;
        center += travel * (arcHeight * 0.17f * Mathf.SmoothStep(0f, 1f, settle));
        center += Vector3.up * (Mathf.Sin(Mathf.PI * settle) * arcHeight * 0.12f);
        Quaternion airborne = flightRotation * Quaternion.Euler(330f * t, 28f * t, 76f * t);
        held.transform.rotation = Quaternion.Slerp(airborne, flightRotation * Quaternion.Euler(350f, 32f, 90f), settle);
        // Mesh vertices were baked relative to the hand. Animate the visible
        // shoe center rather than the offset hand pivot while it spins.
        held.transform.position += center - held.GetComponent<Renderer>().bounds.center;
    }

    public void Take(Transform rightFoot, Transform leftFoot, Transform hand, bool leftGrip = false)
    {
        flightDuration = leftGrip ? 1.1f : 0.65f;
        // Split only shoe-material triangles on the right foot, preserving body and left shoe.
        foreach (SkinnedMeshRenderer renderer in GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            Mesh source = renderer.sharedMesh;
            if (source == null || !source.isReadable) continue;
            Material[] materials = renderer.sharedMaterials;
            bool hasShoe = false;
            foreach (Material material in materials)
                if (material != null && material.name.ToLowerInvariant().Contains("shoe")) hasShoe = true;
            if (!hasShoe) continue;
            Mesh baked = new Mesh();
            renderer.BakeMesh(baked);
            Vector3[] vertices = baked.vertices;
            Mesh remaining = Instantiate(source);
            Mesh removed = Instantiate(baked);
            bool any = false;
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                bool shoe = sub < materials.Length && materials[sub] != null && materials[sub].name.ToLowerInvariant().Contains("shoe");
                int[] indices = source.GetTriangles(sub);
                var keep = new List<int>();
                var take = new List<int>();
                for (int i = 0; i < indices.Length; i += 3)
                {
                    Vector3 center = renderer.transform.TransformPoint((vertices[indices[i]] + vertices[indices[i + 1]] + vertices[indices[i + 2]]) / 3f);
                    bool selected = shoe && (center - rightFoot.position).sqrMagnitude < (center - leftFoot.position).sqrMagnitude;
                    var output = selected ? take : keep;
                    output.Add(indices[i]); output.Add(indices[i + 1]); output.Add(indices[i + 2]);
                }
                remaining.SetTriangles(keep, sub);
                removed.SetTriangles(take, sub);
                any |= take.Count > 0;
            }
            Destroy(baked);
            if (!any) { Destroy(remaining); Destroy(removed); continue; }
            originals[renderer] = source;
            renderer.sharedMesh = remaining;
            generated.Add(remaining);
            if (held == null)
            {
                // Measure only referenced shoe vertices, not the unused body vertices.
                // Normalize baked scale before attaching: imported rig scale must not
                // multiply the detached shoe a second time.
                int[] shoeIndices = removed.triangles;
                Bounds shoeBounds = new Bounds(renderer.transform.TransformPoint(vertices[shoeIndices[0]]), Vector3.zero);
                foreach (int index in shoeIndices) shoeBounds.Encapsulate(renderer.transform.TransformPoint(vertices[index]));
                float longest = Mathf.Max(shoeBounds.size.x, Mathf.Max(shoeBounds.size.y, shoeBounds.size.z));
                Transform toe = null;
                foreach (Transform child in rightFoot.GetComponentsInChildren<Transform>())
                    if (child.name.Contains("Toe")) { toe = child; break; }
                float shoeLength = toe != null ? Vector3.Distance(rightFoot.position, toe.position) * 1.5f
                    : Vector3.Distance(rightFoot.position, leftFoot.position) * 0.9f;
                Vector3 palm = hand.position;
                foreach (Transform child in hand.GetComponentsInChildren<Transform>())
                    if (child.name.Contains("Middle1")) { palm = Vector3.Lerp(hand.position, child.position, 0.7f); break; }
                Quaternion upright = Quaternion.FromToRotation(transform.forward, Vector3.up);
                // Grip the middle from outside the upper, with clearance for the palm.
                Vector3 shoeCenter = palm + Vector3.up * shoeLength * 0.05f;
                Transform indexBase = null, pinkyBase = null;
                foreach (Transform child in hand.GetComponentsInChildren<Transform>())
                {
                    if (child.name.Contains("Index1")) indexBase = child;
                    if (child.name.Contains("Pinky1")) pinkyBase = child;
                }
                if (indexBase != null && pinkyBase != null)
                {
                    Vector3 palmOut = -Vector3.Cross(indexBase.position - hand.position,
                        pinkyBase.position - hand.position).normalized;
                    if (leftGrip) palmOut = -palmOut;
                    shoeCenter += palmOut * shoeLength * 0.18f;
                }
                for (int i = 0; i < vertices.Length; i++)
                {
                    Vector3 offset = (renderer.transform.TransformPoint(vertices[i]) - shoeBounds.center)
                        * (shoeLength / Mathf.Max(longest, 0.001f));
                    vertices[i] = hand.InverseTransformPoint(shoeCenter + upright * offset);
                }
                removed.vertices = vertices;
                removed.RecalculateNormals();
                removed.RecalculateBounds();
                held = new GameObject("Removed Right Shoe", typeof(MeshFilter), typeof(MeshRenderer));
                held.transform.SetParent(hand, false);
                // Preserve the hand-relative placement adjusted in the user's reference.
                held.transform.localPosition = new Vector3(-0.012f, -0.019f, -0.044f);
                held.transform.localRotation = Quaternion.Euler(0.951f, -26.212f, 11.7f);
                if (leftGrip)
                {
                    held.name = "Removed Left Shoe";
                    held.transform.localPosition = Vector3.zero;
                    held.transform.localRotation = Quaternion.identity;
                }
                held.GetComponent<MeshFilter>().sharedMesh = removed;
                held.GetComponent<MeshRenderer>().sharedMaterials = materials;
                generated.Add(removed);
            }
            else Destroy(removed);
        }
        if (held == null) Debug.LogWarning("No readable shoe mesh found for the woman's right shoe.", this);
    }

    private void OnDestroy()
    {
        foreach (var entry in originals) if (entry.Key != null) entry.Key.sharedMesh = entry.Value;
        if (held != null) Destroy(held);
        foreach (Mesh mesh in generated) if (mesh != null) Destroy(mesh);
    }
}
