using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// Headless gameplay check, enabled with the command-line flag <c>-smoketest</c>.
    /// A bot starts the game, aims at the nearest zombie's head, fires and switches weapons,
    /// logs a status line every 2 s, then quits after <c>-smoketime N</c> seconds (default 90).
    /// Add <c>-god</c> to stop the player from dying, so later waves get exercised, <c>-lowgfx</c> for software GL, and <c>-passive</c> to test zombie melee.
    /// (In-game ScreenCapture deadlocks under Xvfb/llvmpipe; grab screenshots from the X server instead.)
    ///   ./DeadZone.x86_64 -smoketest -god -smoketime 120 -logFile smoke.log
    /// </summary>
    public class SmokeTest : MonoBehaviour
    {
        public static bool Active { get; private set; }

        GameManager _gm;
        bool _passive;
        bool _showcase;
        bool _bestiary;  // -bestiary: open the bestiary lineup, no game  // -gunshowcase: hold each gun up for screenshots   // -passive: never fire, so zombies reach and attack the player
        float _t, _nextLog, _duration = 90f, _fpsAccum;
        int _frames;

        public static void AttachIfRequested(GameManager gm)
        {
            var args = System.Environment.GetCommandLineArgs();
            if (System.Array.IndexOf(args, "-smoketest") < 0) return;
            Active = true;
            // Xvfb has no window manager, so the window never gets focus; without this the player sleeps.
            Application.runInBackground = true;
            var s = gm.gameObject.AddComponent<SmokeTest>();
            s._gm = gm;
            int i = System.Array.IndexOf(args, "-smoketime");
            if (i >= 0 && i + 1 < args.Length && float.TryParse(args[i + 1], out var d)) s._duration = d;
            s._passive = System.Array.IndexOf(args, "-passive") >= 0;
            s._showcase = System.Array.IndexOf(args, "-gunshowcase") >= 0;
            s._bestiary = System.Array.IndexOf(args, "-bestiary") >= 0;
            gm.Player.God = System.Array.IndexOf(args, "-god") >= 0;
            if (System.Array.IndexOf(args, "-lowgfx") >= 0)
            {
                // Software GL (Xvfb/llvmpipe) is very slow with shadows and many per-pixel lights.
                QualitySettings.shadows = ShadowQuality.Disable;
                QualitySettings.pixelLightCount = 2;
                QualitySettings.antiAliasing = 0;
            }
            Debug.Log("[Smoke] started, duration " + s._duration + "s, god=" + gm.Player.God);
        }

        void Start()
        {
            if (_bestiary) _gm.EnterBestiary();
            else _gm.StartGame();
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _t += dt;
            _frames++;
            _fpsAccum += dt;
            if (!_bestiary) Bot();

            if (_t >= _nextLog)
            {
                _nextLog = _t + 2f;
                var w = _gm.Weapons.Current;
                Debug.Log($"[Smoke] t={_t:0} state={_gm.State} wave={_gm.Wave} alive={Zombie.Alive.Count} left={_gm.ZombiesRemaining} " +
                          $"kills={_gm.Kills} hs={_gm.Headshots} score={_gm.Score} hp={_gm.Player.Health:0} gun={w.Name} {w.Mag}/{w.Reserve} " +
                          $"fps={_frames / Mathf.Max(0.001f, _fpsAccum):0} nearest={NearestDistance():0.0}m");
                _frames = 0;
                _fpsAccum = 0f;
            }

            if (_t >= _duration || _gm.State == GameManager.GameState.GameOver && _t > 5f && !_gm.Player.God)
            {
                Debug.Log($"[Smoke] DONE wave={_gm.Wave} kills={_gm.Kills} headshots={_gm.Headshots} score={_gm.Score} state={_gm.State}");
                Application.Quit();
            }
        }

        float NearestDistance()
        {
            float best = float.PositiveInfinity;
            var pos = _gm.Player.transform.position;
            foreach (var z in Zombie.Alive)
            {
                var d = z.transform.position - pos;
                d.y = 0f;
                best = Mathf.Min(best, d.magnitude);
            }
            return float.IsInfinity(best) ? -1f : best;
        }

        /// <summary>Aim at the nearest risen zombie's head and shoot; prefer the best unlocked gun.</summary>
        void Bot()
        {
            var ws = _gm.Weapons;
            if (_showcase)
            {
                ws.UnlockForWave(99);
                ws.AutoTrigger = false;
                ws.Select((int)(_t / 8f) % ws.Weapons.Count);
                _gm.Player.AimAt(_gm.Player.transform.position + new Vector3(0, 1.2f, 10f));
                return;
            }
            for (int i = ws.Weapons.Count - 1; i >= 0; i--)
            {
                var w = ws.Weapons[i];
                if (w.Unlocked && (w.InfiniteReserve || w.Mag + w.Reserve > 0)) { ws.Select(i); break; }
            }

            Zombie target = null;
            float best = float.MaxValue;
            var pos = _gm.Player.transform.position;
            foreach (var z in Zombie.Alive)
            {
                float d = (z.transform.position - pos).sqrMagnitude;
                if (d < best) { best = d; target = z; }
            }
            if (target == null || _passive) { ws.AutoTrigger = false; if (target != null) _gm.Player.AimAt(target.transform.position + Vector3.up); return; }

            var head = Models.FindDeep(target.transform, "Head");
            _gm.Player.AimAt(head != null ? head.position : target.transform.position + Vector3.up);
            // Semi-auto guns need the trigger released between shots.
            ws.AutoTrigger = ws.Current.Auto || Time.frameCount % 2 == 0;
        }
    }
}
