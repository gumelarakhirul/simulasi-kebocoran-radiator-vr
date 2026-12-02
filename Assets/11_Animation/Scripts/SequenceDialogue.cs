using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Play dialogue when its matching caption first becomes visible.</summary>
[DefaultExecutionOrder(1000)]
public sealed class SequenceDialogue : MonoBehaviour
{
    private AudioSource voice;
    private string active;
    private readonly HashSet<string> spoken = new HashSet<string>();
    private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    private readonly List<MouthControl> mouthControls = new List<MouthControl>();
    private readonly float[] voiceSamples = new float[256];
    private float speechAmount;

    private struct MouthControl
    {
        public SkinnedMeshRenderer Renderer;
        public int Index;
        public float Rest;
        public float Range;
        public bool Woman;
    }

    private void Awake()
    {
        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 0f;
        voice.volume = 0.9f;
        foreach (string id in new[] { "woman_angry", "man_time", "man_shock", "man_child",
            "woman_pickup", "man_dear", "man_throw", "woman_hurry" })
            clips[id] = Resources.Load<AudioClip>("SequenceAudio/Dialogue/" + id);

        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            bool woman = root.name == "npc_csl_00_character_01f_02";
            if (!woman && root.name != "npc_csl_00_character_01m_01")
                continue;
            foreach (SkinnedMeshRenderer renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                AddMouthControl(renderer, "mouth_height", 20f, woman);
                AddMouthControl(renderer, "lips_size", 26f, woman);
                AddMouthControl(renderer, "jaw_height", 17f, woman);
            }
        }
    }

    private void LateUpdate()
    {
        UpdateDialogue();
        UpdateMouths();
    }

    private void AddMouthControl(SkinnedMeshRenderer renderer, string shape, float range, bool woman)
    {
        int index = renderer.sharedMesh != null ? renderer.sharedMesh.GetBlendShapeIndex(shape) : -1;
        if (index >= 0)
            mouthControls.Add(new MouthControl
            {
                Renderer = renderer,
                Index = index,
                Rest = renderer.GetBlendShapeWeight(index),
                Range = range,
                Woman = woman
            });
    }

    private void UpdateMouths()
    {
        float target = 0f;
        if (voice.isPlaying)
        {
            voice.GetOutputData(voiceSamples, 0);
            float energy = 0f;
            foreach (float sample in voiceSamples)
                energy += sample * sample;
            target = Mathf.Clamp01(Mathf.Sqrt(energy / voiceSamples.Length) * 11f);
        }

        speechAmount = Mathf.Lerp(speechAmount, target, 1f - Mathf.Exp(-Time.deltaTime * 22f));
        bool womanSpeaking = active != null && active.StartsWith("woman_", System.StringComparison.Ordinal);
        foreach (MouthControl mouth in mouthControls)
            mouth.Renderer.SetBlendShapeWeight(mouth.Index, mouth.Rest + (mouth.Woman == womanSpeaking ? speechAmount * mouth.Range : 0f));
    }

    private void UpdateDialogue()
    {
        string next = null;
        float duration = 2f;
        foreach (Text text in FindObjectsByType<Text>(FindObjectsSortMode.None))
        {
            if (!text.isActiveAndEnabled) continue;
            string value = text.text.ToUpperInvariant();
            if (value.StartsWith("JAM BERAPA")) { next = "woman_angry"; duration = 3f; }
            else if (value.StartsWith("HAH?")) { next = "man_time"; duration = 2.5f; }
            else if (value.StartsWith("ASTAGA")) next = "man_shock";
            else if (value.StartsWith("TERUS ANAK")) { next = "man_child"; duration = 2.2f; }
            else if (value.StartsWith("YA JEMPUT")) next = "woman_pickup";
            else if (value.StartsWith("SAYANG")) { next = "man_dear"; duration = 1.5f; }
            else if (value.StartsWith("KAMU BERANI")) next = "man_throw";
            else if (value.StartsWith("CEPAT JEMPUT")) { next = "woman_hurry"; duration = 1.55f; }
            if (next != null) break;
        }
        if (next == active) return;
        active = next;
        voice.Stop();
        if (next == null || !spoken.Add(next)) return;
        AudioClip clip = clips[next];
        if (clip == null) { Debug.LogWarning("Missing dialogue: " + next, this); return; }
        voice.clip = clip;
        voice.pitch = Mathf.Clamp(clip.length / Mathf.Max(0.1f, duration - 0.08f), 1f, 2.5f);
        voice.Play();
    }

    private void OnDisable()
    {
        if (voice != null) voice.Stop();
        foreach (MouthControl mouth in mouthControls)
            if (mouth.Renderer != null)
                mouth.Renderer.SetBlendShapeWeight(mouth.Index, mouth.Rest);
        speechAmount = 0f;
    }
    private void OnDestroy() { if (voice != null) Destroy(voice); }
}
