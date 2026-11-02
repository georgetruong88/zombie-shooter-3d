using System.Collections.Generic;
using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// Owns the game loop: title screen, wave spawning, scoring, pause, game over and restart.
    /// Builds the whole world from code, so any scene with a GameManager (or none — see Bootstrap) works.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public enum GameState { Title, Bestiary, Playing, Intermission, Paused, GameOver }

        public static GameManager I { get; private set; }

        public GameState State { get; private set; } = GameState.Title;
        public int Wave { get; private set; }
        public int Score { get; private set; }
        public int Kills { get; private set; }
        public int Headshots { get; private set; }
        public int HighScore { get; private set; }
        public float IntermissionLeft { get; private set; }
        public int ZombiesRemaining => _toSpawn + Zombie.Alive.Count;

        public PlayerController Player { get; private set; }
        public WeaponSystem Weapons { get; private set; }
        public Hud Hud { get; private set; }

        /// <summary>True when gameplay input should be read (playing, cursor captured, not the click that captured it).</summary>
        public bool InputActive =>
            (State == GameState.Playing || State == GameState.Intermission)
            && (SmokeTest.Active || (Cursor.lockState == CursorLockMode.Locked && Time.unscaledTime > _lockedAt + 0.15f));

        const string HighScoreKey = "ZombieShooter.HighScore";
        const float IntermissionTime = 8f;

        Transform _world;
        List<Vector3> _spawns;
        GameState _stateBeforePause;
        AudioSource _ambience, _sting;
        int _toSpawn;
        bool _bossPending;
        float _spawnT, _lockedAt, _gameOverAt;

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
            Application.targetFrameRate = 120;
            HighScore = PlayerPrefs.GetInt(HighScoreKey, 0);

            Sfx.Init();
            Hud = gameObject.AddComponent<Hud>();
            gameObject.AddComponent<Music>();   // adaptive CC0 soundtrack (M toggles)
            LowGraphics = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-lowgfx") >= 0;
            ConfigureQuality();

            // Night ambience: recorded crickets + crows bed, with the synthesized wind layered quietly under it.
            _ambience = gameObject.AddComponent<AudioSource>();
            _ambience.clip = Sfx.Pick("amb_night") ?? Sfx.Wind;
            _ambience.loop = true;
            _ambience.volume = Sfx.Has("amb_night") ? 0.55f : 0.35f;
            _ambience.Play();
            var wind = gameObject.AddComponent<AudioSource>();
            wind.clip = Sfx.Wind;
            wind.loop = true;
            wind.volume = 0.12f;
            wind.Play();
            _sting = gameObject.AddComponent<AudioSource>();

            // Outdoor reverb: parking lot between concrete walls. Affects every sound (zombies, impacts, casings).
            var reverb = gameObject.AddComponent<AudioReverbZone>();
            reverb.reverbPreset = AudioReverbPreset.City;
            reverb.minDistance = 200f;
            reverb.maxDistance = 400f;

            DisableSceneCameras();
            BuildWorld();
            SmokeTest.AttachIfRequested(this);
        }

        /// <summary>True when started with -lowgfx (software GL / weak GPUs): no shadows, AO or heavy post effects.</summary>
        public static bool LowGraphics { get; private set; }

        /// <summary>The root that holds everything rebuilt on restart (decals and casings parent here too).</summary>
        public Transform WorldRoot => _world;

        static void ConfigureQuality()
        {
            if (LowGraphics)
            {
                QualitySettings.shadows = ShadowQuality.Disable;
                QualitySettings.pixelLightCount = 2;
                QualitySettings.antiAliasing = 0;
                return;
            }
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.High;
            QualitySettings.shadowDistance = 45f;
            QualitySettings.shadowCascades = 2;
            QualitySettings.pixelLightCount = 8;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.antiAliasing = 0;   // FXAA in post instead (deferred rendering has no MSAA)
        }

        /// <summary>A default Unity scene ships with a camera and light; ours replace them.</summary>
        void DisableSceneCameras()
        {
            foreach (var cam in FindObjectsByType<Camera>(FindObjectsSortMode.None)) cam.enabled = false;
            foreach (var al in FindObjectsByType<AudioListener>(FindObjectsSortMode.None)) al.enabled = false;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None)) if (l.type == LightType.Directional) l.enabled = false;
        }

        void BuildWorld()
        {
            _world = new GameObject("World").transform;
            _spawns = Arena.Build(_world);
            Physics.SyncTransforms();
            Arena.BakeNavMesh();

            var p = new GameObject("Player");
            p.transform.SetParent(_world);
            p.transform.position = new Vector3(0, 1.0f, 0);
            p.AddComponent<CharacterController>();
            Player = p.AddComponent<PlayerController>();
            Weapons = p.AddComponent<WeaponSystem>();
            PostFX.Setup(Player.Cam, _world, LowGraphics);
        }

        // ------------------------------------------------------------------ state changes

        /// <summary>The Butcher while he's alive (drives the HUD boss bar).</summary>
        public Zombie CurrentBoss { get; private set; }
        /// <summary>Display zombies standing in the bestiary lineup (title screen, press B).</summary>
        public readonly List<Zombie> Showcase = new List<Zombie>();

        public void StartGame()
        {
            Wave = 0; Score = 0; Kills = 0; Headshots = 0;
            LockCursor();
            // -startwave N (testing / jumping straight to the boss at 5).
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-startwave");
            int start = i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out var n) ? Mathf.Max(1, n) : 1;
            BeginWave(start);
        }

        /// <summary>
        /// Title-screen bestiary: every zombie type lined up in front of the camera, animating in place,
        /// with names and descriptions drawn by the HUD. The Butcher stands at the back, centre.
        /// </summary>
        public void EnterBestiary()
        {
            State = GameState.Bestiary;
            var p = Player.transform;
            var fwd = Vector3.ProjectOnPlane(p.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            var right = Vector3.Cross(Vector3.up, fwd);
            var front = new Vector3(p.position.x, 0f, p.position.z) + fwd * 9.5f;
            var lineup = new[] { ZombieKind.Walker, ZombieKind.Runner, ZombieKind.Crawler, ZombieKind.Brute };
            for (int k = 0; k < lineup.Length; k++)
            {
                int stockIdx = lineup[k] == ZombieKind.Walker ? 0 : lineup[k] == ZombieKind.Brute ? 1 : lineup[k] == ZombieKind.Runner ? 6 : -1;   // rotting man, shirtless, corpse
                var z = Zombie.Spawn(lineup[k], front + right * (k - 1.5f) * 3.4f + fwd * (k % 2) * 1.0f, 1, _world, display: true, civilian: -1, age: ZombieAge.Adult,
                                     stock: ZombieRoster.Instance != null ? stockIdx : -1);
                z.transform.rotation = Quaternion.LookRotation(-fwd);
                z.PlayShowcase();
                Showcase.Add(z);
            }
            // Front row: turned civilians across genders and ages.
            var civ = new (int body, ZombieAge age)[]
            {
                (4, ZombieAge.Adult),   // woman in dress
                (0, ZombieAge.Old),     // elderly man (businessman)
                (3, ZombieAge.Young),   // teen boy (hoodie)
                (8, ZombieAge.Old),     // elderly woman (red dress)
                (5, ZombieAge.Young),   // teen girl
                (2, ZombieAge.Adult),   // construction worker
            };
            var row = front - fwd * 2.2f;
            var roster = ZombieRoster.Instance;
            if (roster != null)
            {
                // Asset Store bodies: woman, elderly woman, boy, girl, policewoman, shirtless man.
                string[] show = { "WOMAN", "ELDERLY WOMAN", "CHILD (BOY)", "CHILD (GIRL)", "POLICEWOMAN", "SHIRTLESS MAN" };
                for (int k = 0; k < show.Length; k++)
                {
                    int idx = System.Array.FindIndex(roster.Bodies, b => b.Name == show[k]);
                    if (idx < 0) continue;
                    var z = Zombie.Spawn(ZombieKind.Walker, row + right * (k - 2.5f) * 2.0f + fwd * (k % 2) * 0.9f, 1, _world, display: true, stock: idx);
                    z.transform.rotation = Quaternion.LookRotation(-fwd);
                    z.PlayShowcase();
                    Showcase.Add(z);
                }
                civ = new (int, ZombieAge)[0];
            }
            for (int k = 0; k < civ.Length; k++)
            {
                var z = Zombie.Spawn(ZombieKind.Walker, row + right * (k - 2.5f) * 1.35f + fwd * (k % 2) * 0.5f, 1, _world, display: true, civilian: civ[k].body, age: civ[k].age);
                z.transform.rotation = Quaternion.LookRotation(-fwd);
                z.PlayShowcase();
                Showcase.Add(z);
            }
            var boss = Zombie.Spawn(ZombieKind.Boss, front + fwd * 5f, 1, _world, display: true);
            boss.transform.rotation = Quaternion.LookRotation(-fwd);
            boss.PlayShowcase();
            Showcase.Add(boss);
            _bestiaryLook = front + fwd * 1f + Vector3.up * 1.4f;
        }

        void ExitBestiary()
        {
            foreach (var z in Showcase) if (z != null) Destroy(z.gameObject);
            Showcase.Clear();
            State = GameState.Title;
        }

        Vector3 _bestiaryLook;

        void BeginWave(int n)
        {
            Wave = n;
            State = GameState.Playing;
            _toSpawn = 5 + n * 3;
            _bossPending = n % 5 == 0;
            _spawnT = 1.5f;
            // Distant horde roar (recorded) under the synthesized horn.
            var horde = Sfx.Pick("wave_horde");
            if (horde != null) _sting.PlayOneShot(horde, 0.55f);
            _sting.PlayOneShot(Sfx.WaveStart, horde != null ? 0.5f : 0.9f);

            var unlocked = Weapons.UnlockForWave(n);
            if (unlocked != null)
            {
                Hud.Banner("WAVE " + n, unlocked.Name + " UNLOCKED  —  press " + (Weapons.Weapons.IndexOf(unlocked) + 1));
                _sting.PlayOneShot(Sfx.Unlock, 0.8f);
            }
            else Hud.Banner("WAVE " + n, _bossPending ? "THE BUTCHER IS COMING..." : ZombiesRemaining + " ZOMBIES");
        }

        void WaveCleared()
        {
            int bonus = 250 * Wave;
            Score += bonus;
            State = GameState.Intermission;
            IntermissionLeft = IntermissionTime;
            Weapons.AddAmmo(0.25f);
            Player.Heal(15f);
            Hud.Banner("WAVE " + Wave + " CLEARED", "+" + bonus + " BONUS   +AMMO   +15 HP");
        }

        public void GameOver()
        {
            if (State == GameState.GameOver) return;
            State = GameState.GameOver;
            _gameOverAt = Time.unscaledTime;
            if (Score > HighScore)
            {
                HighScore = Score;
                PlayerPrefs.SetInt(HighScoreKey, HighScore);
                PlayerPrefs.Save();
            }
            var jingle = Sfx.Pick("game_over");
            if (jingle != null) _sting.PlayOneShot(jingle, 0.7f);
            UnlockCursor();
        }

        void Restart()
        {
            Time.timeScale = 1f;
            // Deactivate first so nothing in the old world updates during this frame, then destroy it.
            _world.gameObject.SetActive(false);
            Destroy(_world.gameObject);
            Zombie.Alive.Clear();
            Showcase.Clear();
            CurrentBoss = null;
            Decals.Clear();
            BuildWorld();
            StartGame();
        }

        void Pause()
        {
            _stateBeforePause = State;
            State = GameState.Paused;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            UnlockCursor();
        }

        void Resume()
        {
            State = _stateBeforePause;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            LockCursor();
        }

        void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _lockedAt = Time.unscaledTime;
        }

        static void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void OnApplicationFocus(bool focus)
        {
            if (!focus && !SmokeTest.Active && (State == GameState.Playing || State == GameState.Intermission)) Pause();
        }

        // ------------------------------------------------------------------ loop

        void Update()
        {
            switch (State)
            {
                case GameState.Title:
                    if (Input.GetKeyDown(KeyCode.B)) EnterBestiary();
                    else if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space)) StartGame();
                    break;

                case GameState.Bestiary:
                    Player.AimAt(_bestiaryLook);
                    if (Input.GetKeyDown(KeyCode.B) || Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(0)) ExitBestiary();
                    break;

                case GameState.Playing:
                case GameState.Intermission:
                    if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P)) { Pause(); break; }
                    // Re-capture the mouse if the editor/OS released it.
                    if (Cursor.lockState != CursorLockMode.Locked && Input.GetMouseButtonDown(0)) LockCursor();
                    UpdateWaves(Time.deltaTime);
                    break;

                case GameState.Paused:
                    if (Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P)) Resume();
                    if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) PlayerController.Sensitivity = Mathf.Min(10f, PlayerController.Sensitivity + 0.25f);
                    if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) PlayerController.Sensitivity = Mathf.Max(0.25f, PlayerController.Sensitivity - 0.25f);
                    if (Input.GetKeyDown(KeyCode.Q)) Application.Quit();
                    break;

                case GameState.GameOver:
                    if (Time.unscaledTime - _gameOverAt > 1.5f && (Input.GetKeyDown(KeyCode.R) || Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Return)))
                        Restart();
                    break;
            }
        }

        void UpdateWaves(float dt)
        {
            if (State == GameState.Intermission)
            {
                IntermissionLeft -= dt;
                if (IntermissionLeft <= 0f) BeginWave(Wave + 1);
                return;
            }

            int maxAlive = Mathf.Min(8 + Wave * 2, 28);
            if (_toSpawn > 0)
            {
                _spawnT -= dt;
                if (_spawnT <= 0f && Zombie.Alive.Count < maxAlive)
                {
                    SpawnOne();
                    _toSpawn--;
                    _spawnT = Mathf.Max(0.3f, 1.6f - Wave * 0.1f) * Random.Range(0.6f, 1.3f);
                }
            }
            else if (Zombie.Alive.Count == 0) WaveCleared();
        }

        void SpawnOne()
        {
            ZombieKind kind;
            if (_bossPending) { kind = ZombieKind.Boss; _bossPending = false; }
            else
            {
                float runner = Wave >= 2 ? Mathf.Min(0.35f, 0.08f * Wave) : 0f;
                float crawler = Wave >= 3 ? Mathf.Min(0.2f, 0.05f * Wave) : 0f;
                float brute = Wave >= 4 ? Mathf.Min(0.15f, 0.03f * Wave) : 0f;
                float r = Random.value;
                kind = r < brute ? ZombieKind.Brute
                     : r < brute + runner ? ZombieKind.Runner
                     : r < brute + runner + crawler ? ZombieKind.Crawler
                     : ZombieKind.Walker;
            }

            // Pick a spawn point that isn't right next to the player.
            var playerPos = Player.transform.position;
            Vector3 pos = _spawns[Random.Range(0, _spawns.Count)];
            for (int i = 0; i < 10; i++)
            {
                var c = _spawns[Random.Range(0, _spawns.Count)];
                if ((c - playerPos).sqrMagnitude > 15f * 15f) { pos = c; break; }
            }
            if (kind == ZombieKind.Boss)
            {
                // Reveal: the Butcher rises at the spawn point most in front of the player, the lamps stutter.
                var fwd = Player.transform.forward;
                float best = -2f;
                foreach (var c in _spawns)
                {
                    var d = c - playerPos; d.y = 0f;
                    if (d.sqrMagnitude < 15f * 15f) continue;
                    float dot = Vector3.Dot(d.normalized, fwd);
                    if (dot > best) { best = dot; pos = c; }
                }
                CurrentBoss = Zombie.Spawn(kind, pos, Wave, _world);
                Hud.Banner("THE BUTCHER", "HAS RISEN", 4f);
                Arena.FlickerLamps(3f);
                Player.Shake(0.2f);
                return;
            }
            var jitter = Random.insideUnitCircle * 1.5f;
            Zombie.Spawn(kind, pos + new Vector3(jitter.x, 0, jitter.y), Wave, _world);
        }

        /// <summary>Scoring + drops when any zombie dies.</summary>
        public void OnZombieKilled(Zombie z, bool headshot)
        {
            Kills++;
            int pts = z.Kind == ZombieKind.Boss ? 1000 : z.Kind == ZombieKind.Brute ? 300 : z.Kind == ZombieKind.Runner || z.Kind == ZombieKind.Crawler ? 150 : 100;
            if (z == CurrentBoss)
            {
                CurrentBoss = null;
                Hud.Banner("THE BUTCHER IS DEAD", "+1000", 3.5f);
            }
            if (headshot) { pts += pts / 2; Headshots++; }
            Score += pts;
            Hud.Popup((headshot ? "HEADSHOT  +" : "+") + pts, headshot ? new Color(1f, 0.35f, 0.25f) : Color.white);

            // Big zombies always drop something; regular ones sometimes. Favour ammo when the current gun is low.
            float chance = z.Kind == ZombieKind.Walker ? 0.14f : z.Kind == ZombieKind.Runner || z.Kind == ZombieKind.Crawler ? 0.18f : 1f;
            if (Random.value < chance)
            {
                var w = Weapons.Current;
                bool lowAmmo = !w.InfiniteReserve && w.Reserve < w.MagSize;
                bool hurt = Player.Health < 60f;
                var kind = hurt && !lowAmmo ? PickupKind.Health : lowAmmo && !hurt ? PickupKind.Ammo
                         : Random.value < 0.5f ? PickupKind.Health : PickupKind.Ammo;
                Pickup.Drop(kind, z.transform.position, _world);
            }
        }
    }

    /// <summary>
    /// Makes the game run from ANY scene (even Unity's empty default one): if no GameManager exists
    /// after the first scene loads, create one.
    /// </summary>
    static class Bootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (Object.FindAnyObjectByType<GameManager>() == null)
                new GameObject("GameManager").AddComponent<GameManager>();
        }
    }
}
