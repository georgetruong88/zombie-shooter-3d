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
        public enum GameState { Title, Bestiary, Playing, Intermission, Paused, GameOver, Victory }

        public static GameManager I { get; private set; }

        public GameState State { get; private set; } = GameState.Title;
        /// <summary>Effective difficulty wave (level * 2 + wave on this map): drives zombie stats and gun unlocks.</summary>
        public int Wave { get; private set; }
        /// <summary>Wave number on the current map, 1..Levels.WavesPerLevel (the Butcher comes on the last).</summary>
        public int LocalWave { get; private set; }
        public int LevelIndex { get; private set; }
        public LevelDef Level => Levels.All[LevelIndex];
        /// <summary>Highest map index unlocked (saved).</summary>
        public int Unlocked { get; private set; }
        const string UnlockKey = "ZombieShooter.Unlocked", LevelKey = "ZombieShooter.Level";
        bool _advanceLevel;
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
        int _menuFrame = -1;   // frame the menu changed state: the key that did it (ESC, B) must not also act here

        void Awake()
        {
            if (I != null && I != this) { Destroy(gameObject); return; }
            I = this;
            Settings.Load();
            Settings.ApplyLive();   // volume, vsync / frame cap (camera options apply once the player exists)
            HighScore = PlayerPrefs.GetInt(HighScoreKey, 0);

            Sfx.Init();
            Hud = gameObject.AddComponent<Hud>();
            gameObject.AddComponent<Music>();   // adaptive CC0 soundtrack (M toggles)
            gameObject.AddComponent<Menu>();    // main / pause / settings / controls screens
            _lowGfxFlag = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-lowgfx") >= 0;
            LowGraphics = _lowGfxFlag || Settings.LowGraphics;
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
            Unlocked = Mathf.Clamp(PlayerPrefs.GetInt(UnlockKey, 0), 0, Levels.All.Length - 1);
            LevelIndex = Mathf.Clamp(PlayerPrefs.GetInt(LevelKey, 0), 0, Unlocked);
            var cli = System.Environment.GetCommandLineArgs();
            int li = System.Array.IndexOf(cli, "-level");
            if (li >= 0 && li + 1 < cli.Length && int.TryParse(cli[li + 1], out var lv))
                LevelIndex = Mathf.Clamp(lv, 0, Levels.All.Length - 1);   // testing: any map
            BuildWorld();
            SmokeTest.AttachIfRequested(this);
            Settings.ApplyLive();
        }

        /// <summary>True when started with -lowgfx (software GL / weak GPUs): no shadows, AO or heavy post effects.</summary>
        public static bool LowGraphics { get; private set; }
        static bool _lowGfxFlag;

        /// <summary>
        /// Settings > Graphics. Shadows/light count switch immediately; the render path and post effects are part
        /// of the world, so on the title screen the scene is rebuilt now, mid-run it takes effect on the next map load.
        /// </summary>
        public void SetLowGraphics(bool low)
        {
            Settings.LowGraphics = low;
            bool now = _lowGfxFlag || low;
            if (now == LowGraphics) return;
            LowGraphics = now;
            ConfigureQuality();
            if (State == GameState.Title) RebuildWorld();
            else if (Player != null) Player.Cam.renderingPath = LowGraphics ? RenderingPath.Forward : RenderingPath.DeferredShading;
        }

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
            var built = Arena.Build(_world, Level);
            _spawns = built.Spawns;
            Physics.SyncTransforms();
            Arena.BakeNavMesh();

            var p = new GameObject("Player");
            p.transform.SetParent(_world);
            p.transform.position = built.PlayerStart + Vector3.up;
            p.AddComponent<CharacterController>();
            Player = p.AddComponent<PlayerController>();
            Weapons = p.AddComponent<WeaponSystem>();
            PostFX.Setup(Player.Cam, _world, LowGraphics, Level.Temperature);
        }

        // ------------------------------------------------------------------ state changes

        /// <summary>The Butcher while he's alive (drives the HUD boss bar).</summary>
        public Zombie CurrentBoss { get; private set; }
        /// <summary>Display zombies standing in the bestiary lineup (title screen, press B).</summary>
        public readonly List<Zombie> Showcase = new List<Zombie>();

        public void StartGame()
        {
            Wave = 0; LocalWave = 0; Score = 0; Kills = 0; Headshots = 0;
            _advanceLevel = false;
            LockCursor();
            // -startwave N (testing / jumping straight to the boss at 5).
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-startwave");
            int start = i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out var n) ? Mathf.Clamp(n, 1, Levels.WavesPerLevel) : 1;
            BeginWave(start);
        }

        /// <summary>
        /// Title-screen bestiary: every zombie type lined up in front of the camera, animating in place,
        /// with names and descriptions drawn by the HUD. The Butcher stands at the back, centre.
        /// </summary>
        public void EnterBestiary()
        {
            State = GameState.Bestiary;
            _menuFrame = Time.frameCount;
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
            LocalWave = n;
            Wave = LevelIndex * 2 + n;   // toughness/unlocks climb gently across maps (max 15 on the rooftop)
            State = GameState.Playing;
            _toSpawn = 6 + n * 3 + LevelIndex * 2;   // horde size: mostly this map's wave, a little per map
            _bossPending = n == Levels.WavesPerLevel;
            _spawnT = 1.5f;
            // Distant horde roar (recorded) under the synthesized horn.
            var horde = Sfx.Pick("wave_horde");
            if (horde != null) _sting.PlayOneShot(horde, 0.55f);
            _sting.PlayOneShot(Sfx.WaveStart, horde != null ? 0.5f : 0.9f);

            var unlocked = Weapons.UnlockForWave(Wave);
            if (unlocked != null)
            {
                Hud.Banner(WaveTitle(n), unlocked.Name + " UNLOCKED  —  press " + (Weapons.Weapons.IndexOf(unlocked) + 1));
                _sting.PlayOneShot(Sfx.Unlock, 0.8f);
            }
            else Hud.Banner(WaveTitle(n), _bossPending ? "THE BUTCHER IS COMING..." : n == 1 ? Level.Tagline : ZombiesRemaining + " ZOMBIES");
        }

        string WaveTitle(int n) => n == 1 ? Level.Name : "WAVE " + n + " / " + Levels.WavesPerLevel;

        /// <summary>Map cleared: unlock the next one (saved) and move there after the break, or win.</summary>
        void LevelComplete()
        {
            int bonus = 2000 * (LevelIndex + 1);
            Score += bonus;
            int next = LevelIndex + 1;
            if (next >= Levels.All.Length)
            {
                State = GameState.Victory;
                _gameOverAt = Time.unscaledTime;
                SaveHighScore();
                UnlockCursor();
                return;
            }
            if (next > Unlocked)
            {
                Unlocked = next;
                if (!SmokeTest.Active) { PlayerPrefs.SetInt(UnlockKey, Unlocked); PlayerPrefs.Save(); }   // bots don't earn your progress
            }
            State = GameState.Intermission;
            IntermissionLeft = 10f;
            _advanceLevel = true;
            Hud.Banner(Level.Name + " CLEARED", "+" + bonus + "   NEXT: " + Levels.All[next].Name, 6f);
        }

        /// <summary>Travel to the next map, keeping score and kills.</summary>
        void AdvanceLevel()
        {
            _advanceLevel = false;
            LevelIndex++;
            if (!SmokeTest.Active) PlayerPrefs.SetInt(LevelKey, LevelIndex);
            RebuildWorld();
            LockCursor();
            BeginWave(1);
        }

        /// <summary>Tear down and rebuild the world for the current map.</summary>
        void RebuildWorld()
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
        }

        /// <summary>Title screen: step through unlocked maps (the scenery behind the title changes with it).</summary>
        public void SelectLevel(int delta)
        {
            int n = Mathf.Clamp(LevelIndex + delta, 0, Unlocked);
            if (n == LevelIndex) return;
            LevelIndex = n;
            PlayerPrefs.SetInt(LevelKey, LevelIndex);
            RebuildWorld();
        }

        void SaveHighScore()
        {
            if (Score <= HighScore || SmokeTest.Active) return;   // bot runs never touch your best score
            HighScore = Score;
            PlayerPrefs.SetInt(HighScoreKey, HighScore);
            PlayerPrefs.Save();
        }

        void WaveCleared()
        {
            if (LocalWave >= Levels.WavesPerLevel) { LevelComplete(); return; }
            int bonus = 250 * Wave;
            Score += bonus;
            State = GameState.Intermission;
            IntermissionLeft = IntermissionTime;
            Weapons.AddAmmo(0.25f);
            Player.Heal(15f);
            Hud.Banner("WAVE " + LocalWave + " CLEARED", "+" + bonus + " BONUS   +AMMO   +15 HP");
        }

        public void GameOver()
        {
            if (State == GameState.GameOver) return;
            State = GameState.GameOver;
            _gameOverAt = Time.unscaledTime;
            SaveHighScore();
            var jingle = Sfx.Pick("game_over");
            if (jingle != null) _sting.PlayOneShot(jingle, 0.7f);
            UnlockCursor();
        }

        /// <summary>After death: replay the current map from wave 1 (score resets).</summary>
        void Restart()
        {
            RebuildWorld();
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

        /// <summary>Pause menu > Restart map: replay the current map from wave 1.</summary>
        public void RestartFromPause()
        {
            SaveHighScore();
            AudioListener.pause = false;
            Restart();
        }

        /// <summary>Pause menu > Main menu: abandon the run (best score still counts) and go back to the title.</summary>
        public void QuitToTitle()
        {
            SaveHighScore();
            AudioListener.pause = false;
            RebuildWorld();   // also resets time scale
            State = GameState.Title;
            UnlockCursor();
        }

        public void Resume()
        {
            _menuFrame = Time.frameCount;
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
                case GameState.Paused:
                    break;   // the Menu component owns input on the main and pause menus

                case GameState.Bestiary:
                    Player.AimAt(_bestiaryLook);
                    if (Time.frameCount != _menuFrame && (Input.GetKeyDown(KeyCode.B) || Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(0))) ExitBestiary();
                    break;

                case GameState.Playing:
                case GameState.Intermission:
                    if (Time.frameCount != _menuFrame && (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.P))) { Pause(); break; }
                    // Re-capture the mouse if the editor/OS released it.
                    if (Cursor.lockState != CursorLockMode.Locked && Input.GetMouseButtonDown(0)) LockCursor();
                    UpdateWaves(Time.deltaTime);
                    break;

                case GameState.Victory:
                    if (Time.unscaledTime - _gameOverAt > 2f && (Input.GetKeyDown(KeyCode.R) || Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Return)))
                    {
                        RebuildWorld();
                        State = GameState.Title;
                    }
                    break;

                case GameState.GameOver:
                    if (Time.unscaledTime - _gameOverAt > 1.5f && Input.GetKeyDown(KeyCode.Escape)) QuitToTitle();   // main menu
                    else if (Time.unscaledTime - _gameOverAt > 1.5f && (Input.GetKeyDown(KeyCode.R) || Input.GetMouseButtonDown(0) || Input.GetKeyDown(KeyCode.Return)))
                        Restart();
                    break;
            }
        }

        void UpdateWaves(float dt)
        {
            if (State == GameState.Intermission)
            {
                IntermissionLeft -= dt;
                if (IntermissionLeft <= 0f)
                {
                    if (_advanceLevel) AdvanceLevel();
                    else BeginWave(LocalWave + 1);
                }
                return;
            }

            int maxAlive = Mathf.Min(8 + Wave * 2, Level.HalfX < 20f ? 18 : 28);   // small rooftop: fewer at once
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
                var lv = Level;
                float runner = Wave >= 2 ? Mathf.Min(0.35f, 0.08f * Wave) * lv.RunnerWeight : 0f;
                float crawler = Wave >= 3 ? Mathf.Min(0.2f, 0.05f * Wave) * lv.CrawlerWeight : 0f;
                float brute = Wave >= 4 ? Mathf.Min(0.15f, 0.03f * Wave) * lv.BruteWeight : 0f;
                float sum = runner + crawler + brute;
                if (sum > 0.85f) { runner *= 0.85f / sum; crawler *= 0.85f / sum; brute *= 0.85f / sum; }   // keep some walkers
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
                CurrentBoss.ScaleHealth(Level.BossHealthMultiplier * (SmokeTest.WeakZombies ? 0.1f : 1f));
                Hud.Banner("THE BUTCHER", "HAS RISEN", 4f);
                Arena.FlickerLamps(3f);
                Player.Shake(0.2f);
                return;
            }
            var jitter = Random.insideUnitCircle * 1.5f;
            // Map flavour: favour certain Asset Store bodies (doctors at the hospital, workers on site).
            int stock = -2;
            var roster = ZombieRoster.Instance;
            if (kind == ZombieKind.Walker && roster != null && Level.PreferredBodies != null && Random.value < Level.PreferredChance)
            {
                string want = Level.PreferredBodies[Random.Range(0, Level.PreferredBodies.Length)];
                int idx = System.Array.FindIndex(roster.Bodies, b => b.Name == want);
                if (idx >= 0) stock = idx;
            }
            var spawned = Zombie.Spawn(kind, pos + new Vector3(jitter.x, 0, jitter.y), Wave, _world, stock: stock);
            if (SmokeTest.WeakZombies) spawned.ScaleHealth(0.1f);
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
            float chance = (z.Kind == ZombieKind.Walker ? 0.14f : z.Kind == ZombieKind.Runner || z.Kind == ZombieKind.Crawler ? 0.18f : 0f) * Level.PickupMultiplier;   // big ones: see below
            if (Random.value < chance)
            {
                var w = Weapons.Current;
                bool lowAmmo = !w.InfiniteReserve && w.Reserve < w.MagSize;
                bool hurt = Player.Health < 60f;
                var kind = hurt && !lowAmmo ? PickupKind.Health : lowAmmo && !hurt ? PickupKind.Ammo
                         : Random.value < 0.5f ? PickupKind.Health : PickupKind.Ammo;
                Pickup.Drop(kind, z.transform.position, _world);
            }
            // Big kills pay for themselves: brutes and the Butcher leave both health and ammo.
            if (z.Kind == ZombieKind.Brute || z.Kind == ZombieKind.Boss)
            {
                var side = Vector3.Cross(Vector3.up, (z.transform.position - Player.transform.position).normalized) * 1.2f;
                Pickup.Drop(PickupKind.Health, z.transform.position + side, _world);
                Pickup.Drop(PickupKind.Ammo, z.transform.position - side, _world);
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
