using System.Collections.Generic;
using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// Procedurally synthesised sound effects (no audio files needed).
    /// Every clip is generated once at startup from noise, sines and simple one-pole filters.
    /// </summary>
    public static class Sfx
    {
        const int Rate = 44100;

        public static AudioClip Pistol, Shotgun, Rifle, Reload, Empty, Hurt, Hit, Pickup, Death, WaveStart, Wind, Swipe, Unlock;
        public static AudioClip[] Groans, Casings;

        // Recorded clips (Assets/Resources/Audio, built by tools/build_sfx.py), grouped by category:
        // "gun_pistol_0.ogg", "gun_pistol_1.ogg" -> category "gun_pistol".
        static readonly Dictionary<string, AudioClip[]> Library = new Dictionary<string, AudioClip[]>();
        static readonly Dictionary<string, int> LastPick = new Dictionary<string, int>();

        /// <summary>Random variation from a recorded category (never the same one twice in a row), or null if missing.</summary>
        public static AudioClip Pick(string category)
        {
            if (!Library.TryGetValue(category, out var clips) || clips.Length == 0) return null;
            int i = Random.Range(0, clips.Length);
            if (clips.Length > 1 && LastPick.TryGetValue(category, out int last) && i == last) i = (i + 1) % clips.Length;
            LastPick[category] = i;
            return clips[i];
        }

        public static bool Has(string category) => Library.ContainsKey(category);

        static void LoadLibrary()
        {
            var groups = new Dictionary<string, List<AudioClip>>();
            foreach (var clip in Resources.LoadAll<AudioClip>("Audio"))
            {
                int us = clip.name.LastIndexOf('_');
                string cat = us > 0 ? clip.name.Substring(0, us) : clip.name;
                if (!groups.TryGetValue(cat, out var list)) groups[cat] = list = new List<AudioClip>();
                list.Add(clip);
            }
            foreach (var kv in groups) Library[kv.Key] = kv.Value.ToArray();
        }

        static readonly System.Random Rng = new System.Random(7);
        static float Noise() => (float)(Rng.NextDouble() * 2.0 - 1.0);

        /// <summary>Generates all clips (safe to call more than once).</summary>
        public static void Init()
        {
            if (Pistol != null) return;
            Pistol = Shot("Pistol", 0.35f, 38f, 0.55f, 95f);
            Shotgun = Shot("Shotgun", 0.75f, 13f, 0.3f, 55f);
            Rifle = Shot("Rifle", 0.25f, 48f, 0.5f, 115f);
            Reload = Clicks("Reload", new[] { 0.02f, 0.32f, 0.55f });
            Empty = Clicks("Empty", new[] { 0.01f });
            Hurt = Thud("Hurt", 0.3f, 140f, 0.6f);
            Hit = Thud("Hit", 0.12f, 90f, 0.35f);
            Pickup = Sweep("Pickup", 0.25f, 600f, 1300f);
            Unlock = Sweep("Unlock", 0.6f, 300f, 900f);
            Death = Groan("Death", 70f, 1.1f, -0.5f);
            WaveStart = Horn("WaveStart", 2.8f);
            Wind = WindLoop("Wind", 6f);
            Swipe = Whoosh("Swipe", 0.25f);
            Groans = new[] { Groan("Groan1", 95f, 1.3f, -0.25f), Groan("Groan2", 120f, 0.9f, 0.1f), Groan("Groan3", 80f, 1.7f, -0.35f) };
            Casings = new[] { Casing("Casing1", 1f), Casing("Casing2", 1.13f), Casing("Casing3", 0.91f) };
            LoadLibrary();
        }

        /// <summary>
        /// Brass casing hitting concrete: a few inharmonic metal partials, bouncing three times with
        /// shrinking gaps and energy. (No CC0 recording was available, so this one stays synthesised.)
        /// </summary>
        static AudioClip Casing(string name, float pitch)
        {
            float[] partials = { 3150f, 4870f, 6920f, 8410f };
            float[] bounceAt = { 0f, 0.11f, 0.19f, 0.24f };
            float[] bounceAmp = { 1f, 0.55f, 0.3f, 0.15f };
            return Make(name, 0.45f, t =>
            {
                float s = 0f;
                for (int b = 0; b < bounceAt.Length; b++)
                {
                    float d = t - bounceAt[b];
                    if (d < 0f) continue;
                    float env = Mathf.Exp(-d * 38f) * bounceAmp[b];
                    for (int p = 0; p < partials.Length; p++)
                        s += Mathf.Sin(2f * Mathf.PI * partials[p] * pitch * (1f + b * 0.01f) * d) * env / (p + 1.5f);
                    s += Noise() * Mathf.Exp(-d * 400f) * bounceAmp[b] * 0.4f;   // contact click
                }
                return s * 0.5f;
            });
        }

        /// <summary>Renders a sample function f(t) into a mono AudioClip.</summary>
        static AudioClip Make(string name, float seconds, System.Func<float, float> f)
        {
            int n = Mathf.CeilToInt(seconds * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate), -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Gunshot: low-passed noise crack + decaying sub "thump" + short room tail.</summary>
        static AudioClip Shot(string name, float len, float decay, float brightness, float thumpHz)
        {
            float lp = 0f;
            return Make(name, len, t =>
            {
                lp += (Noise() - lp) * brightness;   // one-pole low-pass, brightness = cutoff coefficient
                float crack = lp * Mathf.Exp(-t * decay) * 1.3f;
                float thump = Mathf.Sin(2f * Mathf.PI * thumpHz * t * (1f - t)) * Mathf.Exp(-t * decay * 0.5f) * 0.8f;
                float tail = Noise() * 0.07f * Mathf.Exp(-t * 7f);
                return crack + thump + tail;
            });
        }

        /// <summary>Mechanical clicks at the given times (magazine out / in / slide).</summary>
        static AudioClip Clicks(string name, float[] times)
        {
            float len = times[times.Length - 1] + 0.08f;
            return Make(name, len, t =>
            {
                float s = 0f;
                foreach (float c in times)
                {
                    float d = t - c;
                    if (d >= 0f && d < 0.05f) s += Noise() * Mathf.Exp(-d * 120f) * 0.7f + Mathf.Sin(d * 2f * Mathf.PI * 2400f) * Mathf.Exp(-d * 90f) * 0.3f;
                }
                return s;
            });
        }

        /// <summary>Body impact: sine drop + noise.</summary>
        static AudioClip Thud(string name, float len, float hz, float noiseAmt)
        {
            float lp = 0f;
            return Make(name, len, t =>
            {
                lp += (Noise() - lp) * 0.2f;
                float env = Mathf.Exp(-t * 18f);
                return (Mathf.Sin(2f * Mathf.PI * hz * t * (1f - t * 1.5f)) * 0.8f + lp * noiseAmt * 2f) * env;
            });
        }

        /// <summary>Rising beep for pickups / weapon unlocks.</summary>
        static AudioClip Sweep(string name, float len, float from, float to)
        {
            float phase = 0f;
            return Make(name, len, t =>
            {
                float hz = Mathf.Lerp(from, to, t / len);
                phase += hz / Rate;
                float env = Mathf.Sin(Mathf.PI * t / len);
                return (Mathf.Sin(2f * Mathf.PI * phase) * 0.5f + Mathf.Sin(4f * Mathf.PI * phase) * 0.15f) * env;
            });
        }

        /// <summary>Zombie groan: wobbling sawtooth with breath noise, low-passed. bend &lt; 0 slides down in pitch.</summary>
        static AudioClip Groan(string name, float baseHz, float len, float bend)
        {
            float phase = 0f, lp = 0f;
            return Make(name, len, t =>
            {
                float u = t / len;
                float env = Mathf.Sin(Mathf.PI * u);
                env *= env;
                float hz = baseHz * (1f + 0.15f * Mathf.Sin(t * 5.3f) + 0.07f * Mathf.Sin(t * 13.7f)) * (1f + bend * u);
                phase += hz / Rate;
                phase -= Mathf.Floor(phase);
                float saw = phase * 2f - 1f;
                lp += (saw + Noise() * 0.4f - lp) * 0.1f;
                return lp * env * 1.4f;
            });
        }

        /// <summary>Ominous low horn played when a wave begins.</summary>
        static AudioClip Horn(string name, float len)
        {
            return Make(name, len, t =>
            {
                float u = t / len;
                float env = Mathf.Min(1f, t * 3f) * (1f - u) * (1f - u);
                float s = Mathf.Sin(2f * Mathf.PI * 55f * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * 82.5f * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * 110.3f * t);
                return s * env * 0.35f;
            });
        }

        /// <summary>Loopable night wind: band-limited noise with slow gusts (whole cycles so it loops cleanly).</summary>
        static AudioClip WindLoop(string name, float len)
        {
            float lp1 = 0f, lp2 = 0f;
            return Make(name, len, t =>
            {
                lp1 += (Noise() - lp1) * 0.05f;
                lp2 += (lp1 - lp2) * 0.05f;
                float gust = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * t / len) * Mathf.Sin(2f * Mathf.PI * 3f * t / len);
                float fade = Mathf.Min(1f, t * 4f, (len - t) * 4f);  // hide loop seam
                return lp2 * 6f * gust * fade;
            });
        }

        /// <summary>Claw swipe whoosh.</summary>
        static AudioClip Whoosh(string name, float len)
        {
            float lp = 0f;
            return Make(name, len, t =>
            {
                float u = t / len;
                lp += (Noise() - lp) * Mathf.Lerp(0.05f, 0.4f, Mathf.Sin(Mathf.PI * u));
                return lp * Mathf.Sin(Mathf.PI * u) * 1.2f;
            });
        }

        /// <summary>
        /// One-shot 3D sound at a world position with realistic falloff (log rolloff, slight pitch
        /// variation, full reverb-zone send). Uses a temporary AudioSource that cleans itself up.
        /// </summary>
        public static void At(AudioClip clip, Vector3 pos, float volume = 1f, float pitchJitter = 0.06f, float minDistance = 1.5f)
        {
            if (clip == null) return;
            var go = new GameObject("SFX " + clip.name);
            go.transform.position = pos;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = volume;
            src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = minDistance;
            src.maxDistance = 60f;
            src.dopplerLevel = 0f;
            src.reverbZoneMix = 1f;
            src.Play();
            Object.Destroy(go, clip.length / Mathf.Max(0.5f, src.pitch) + 0.1f);
        }

        /// <summary>Plays a random clip from a recorded category at a position (see <see cref="At"/>).</summary>
        public static void At(string category, Vector3 pos, float volume = 1f, float pitchJitter = 0.06f, float minDistance = 1.5f)
            => At(Pick(category), pos, volume, pitchJitter, minDistance);
    }
}
