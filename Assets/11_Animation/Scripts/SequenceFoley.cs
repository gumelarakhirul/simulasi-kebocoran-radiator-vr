using System.Collections.Generic;
using UnityEngine;

/// <summary>Movement-synchronised foley. No dialogue or music.</summary>
public sealed class SequenceFoley : MonoBehaviour
{
    private readonly HashSet<string> fired = new HashSet<string>();
    private readonly Dictionary<string, int> steps = new Dictionary<string, int>();
    private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    private AudioSource source;
    public bool IsPlaying => source != null && source.isPlaying;

    public static SequenceFoley For(GameObject owner)
    {
        SequenceFoley foley = owner.GetComponent<SequenceFoley>();
        return foley != null ? foley : owner.AddComponent<SequenceFoley>();
    }

    private void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.dopplerLevel = 0f;
    }

    public void Cue(string id, float time, float trigger, string sound, float volume = 0.5f)
    {
        if (time < trigger || !fired.Add(id)) return;
        Play(sound, volume);
    }

    public void Steps(string id, float phase, bool moving, float volume = 0.35f)
    {
        int beat = Mathf.FloorToInt(phase / Mathf.PI);
        int previous;
        if (!steps.TryGetValue(id, out previous)) previous = beat - 1;
        steps[id] = beat;
        if (moving && beat != previous) Play("step", volume);
    }

    private void Play(string sound, float volume)
    {
        AudioClip clip;
        if (!clips.TryGetValue(sound, out clip))
        {
            clip = sound == "door" ? Resources.Load<AudioClip>("SequenceAudio/Door_Open") : null;
            if (clip == null) clip = MakeClip(sound);
            clips[sound] = clip;
        }
        source.PlayOneShot(clip, volume);
    }

    private AudioClip MakeClip(string sound)
    {
        const int rate = 44100;
        float duration = sound == "cloth" ? 0.35f : sound == "whoosh" ? 0.32f : sound == "impact" ? 0.3f : 0.18f;
        float[] data = new float[Mathf.CeilToInt(rate * duration)];
        var random = new System.Random(1741);
        float filtered = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / rate, u = t / duration;
            float noise = (float)random.NextDouble() * 2f - 1f;
            filtered = Mathf.Lerp(filtered, noise, sound == "cloth" ? 0.12f : 0.28f);
            float envelope = Mathf.Min(1f, t / 0.004f) * Mathf.Exp(-u * 7f);
            float value;
            if (sound == "whoosh") value = filtered * Mathf.Pow(Mathf.Sin(u * Mathf.PI), 2f) * 0.8f;
            else if (sound == "cloth") value = filtered * Mathf.Sin(u * Mathf.PI) * 0.4f;
            else
            {
                float frequency = sound == "step" ? 95f : sound == "impact" ? 65f : 650f;
                value = (Mathf.Sin(2f * Mathf.PI * frequency * t) * 0.45f + filtered * 0.55f) * envelope;
            }
            data[i] = value * 0.7f;
        }
        AudioClip clip = AudioClip.Create("Generated " + sound, data.Length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private void OnDestroy()
    {
        foreach (AudioClip clip in clips.Values)
            if (clip != null && clip.name.StartsWith("Generated ")) Destroy(clip);
        if (source != null) Destroy(source);
    }
}
