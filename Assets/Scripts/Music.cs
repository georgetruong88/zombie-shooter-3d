using System.Collections.Generic;
using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// Adaptive background music (CC0 tracks in Resources/Music, see CREDITS.md). Two sources cross-fade
    /// between tracks chosen from the game state:
    ///   menu      title screen / bestiary
    ///   wave      during a wave, nothing close (sparse post-apocalyptic bed)
    ///   danger    a zombie within 10 m or 10+ alive (drops back only after 8 s of calm)
    ///   boss      while the Butcher is alive
    ///   break     between waves
    ///   gameover  played once on death
    /// M toggles music; pausing ducks it.
    /// </summary>
    public class Music : MonoBehaviour
    {
        const float BaseVolume = 0.42f, FadeTime = 2.5f;
        static float Volume => BaseVolume * Settings.MusicVolume;   // Settings > Music volume
        const string PrefKey = "ZombieShooter.Music";

        AudioSource _a, _b;       // _a = current, _b = fading out
        string _current;
        float _calmFor;
        bool _danger;
        readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();

        public bool Enabled { get; private set; } = true;

        void Awake()
        {
            _a = NewSource();
            _b = NewSource();
            Enabled = PlayerPrefs.GetInt(PrefKey, 1) == 1;
            foreach (var c in Resources.LoadAll<AudioClip>("Music")) _clips[c.name] = c;
        }

        AudioSource NewSource()
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.spatialBlend = 0f;
            s.bypassReverbZones = true;     // music isn't in the parking lot
            s.ignoreListenerPause = true;   // keep playing (ducked) while paused
            s.loop = true;
            s.volume = 0f;
            s.playOnAwake = false;
            return s;
        }

        public void Toggle()
        {
            Enabled = !Enabled;
            PlayerPrefs.SetInt(PrefKey, Enabled ? 1 : 0);
        }

        void Update()
        {
            var gm = GameManager.I;
            if (gm == null) return;
            if (Input.GetKeyDown(KeyCode.M)) Toggle();

            string want = Choose(gm, Time.unscaledDeltaTime);
            if (want != _current) Switch(want);

            // Cross-fade, ducking while paused and fading to silence when disabled.
            float target = !Enabled ? 0f : Volume * (gm.State == GameManager.GameState.Paused ? 0.35f : 1f);
            float step = Time.unscaledDeltaTime / FadeTime;
            // Fade rate uses the base level so a volume change in Settings glides instead of stalling at 0.
            _a.volume = Mathf.MoveTowards(_a.volume, target, step * BaseVolume * 1.5f);
            _b.volume = Mathf.MoveTowards(_b.volume, 0f, step * BaseVolume);
            if (_b.isPlaying && _b.volume <= 0.001f) _b.Stop();
        }

        string Choose(GameManager gm, float dt)
        {
            switch (gm.State)
            {
                case GameManager.GameState.Title:
                case GameManager.GameState.Bestiary: return "menu";
                case GameManager.GameState.GameOver: return "gameover";
                case GameManager.GameState.Victory: return "break";
                case GameManager.GameState.Intermission: _danger = false; return "break";
                case GameManager.GameState.Paused: return _current;   // keep whatever was playing (ducked)
            }
            if (gm.CurrentBoss != null && !gm.CurrentBoss.IsDead) return "boss";

            // Danger with hysteresis: enter fast, leave only after a few calm seconds.
            float nearest = float.MaxValue;
            var p = gm.Player.transform.position;
            foreach (var z in Zombie.Alive) nearest = Mathf.Min(nearest, (z.transform.position - p).sqrMagnitude);
            nearest = Mathf.Sqrt(nearest);
            bool hot = nearest < 10f || Zombie.Alive.Count >= 10;
            if (hot) { _danger = true; _calmFor = 0f; }
            else if (_danger && (_calmFor += dt) > 8f) _danger = false;   // 8 s of calm before easing off (no flip-flopping)
            return _danger ? "danger" : "wave";
        }

        void Switch(string track)
        {
            _current = track;
            if (!_clips.TryGetValue(track, out var clip)) { Debug.LogWarning("[Music] missing track " + track); return; }
            Debug.Log($"[Music] -> {track} ({clip.name}, {clip.length:0}s)");
            // Swap roles: the old current fades out from where it is, the new one starts silent and fades in.
            (_a, _b) = (_b, _a);
            _a.clip = clip;
            _a.loop = track != "gameover";
            _a.volume = 0f;
            _a.Play();
        }
    }
}
