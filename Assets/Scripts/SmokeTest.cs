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
        /// <summary>-weakzombies: 10% health, so a bot can play through to the victory screen quickly (tests only).</summary>
        public static bool WeakZombies { get; private set; }

        GameManager _gm;
        bool _passive;
        bool _god;
        bool _showcase;
        bool _bestiary;
        bool _animCheck;
        float _diedAt = -1f;   // smoke time of death (for -staydead)
        bool _titleOnly; // -title: stay on the title screen (screenshots) // -animcheck: measure walk-cycle float/hop/roll for every body type  // -bestiary: open the bestiary lineup, no game  // -gunshowcase: hold each gun up for screenshots   // -passive: never fire, so zombies reach and attack the player
        float _t, _nextLog, _duration = 90f, _fpsAccum;
        int _frames;

        public static void AttachIfRequested(GameManager gm)
        {
            var args = System.Environment.GetCommandLineArgs();
            if (System.Array.IndexOf(args, "-smoketest") < 0) return;
            Active = true;
            WeakZombies = System.Array.IndexOf(args, "-weakzombies") >= 0;
            // Xvfb has no window manager, so the window never gets focus; without this the player sleeps.
            Application.runInBackground = true;
            var s = gm.gameObject.AddComponent<SmokeTest>();
            s._gm = gm;
            int i = System.Array.IndexOf(args, "-smoketime");
            if (i >= 0 && i + 1 < args.Length && float.TryParse(args[i + 1], out var d)) s._duration = d;
            s._passive = System.Array.IndexOf(args, "-passive") >= 0;
            s._showcase = System.Array.IndexOf(args, "-gunshowcase") >= 0;
            s._bestiary = System.Array.IndexOf(args, "-bestiary") >= 0;
            s._animCheck = System.Array.IndexOf(args, "-animcheck") >= 0;
            s._titleOnly = System.Array.IndexOf(args, "-title") >= 0;
            s._god = System.Array.IndexOf(args, "-god") >= 0;
            gm.Player.God = s._god;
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
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-shottest") >= 0) { StartCoroutine(ShotTest()); return; }
            if (_titleOnly) return;
            if (_animCheck) StartCoroutine(AnimCheck());
            else if (_bestiary) _gm.EnterBestiary();
            else _gm.StartGame();
        }

        /// <summary>
        /// Spawns every body type walking in place far from the camera and samples bones after animation
        /// each frame for 4 s. Per zombie it logs (in metres / degrees, normalised by zombie scale):
        ///   feetMin  lowest foot height above the root (should hug ~0.05-0.12; higher = floating, &lt;0 = sinking)
        ///   hipsBob  vertical range of the hips (big = hopping)
        ///   hipsXZ   horizontal drift range of the hips (in-place clips &lt;0.2; large = slide-and-snap)
        ///   roll     side-to-side range of the hips->chest line (big = rolling upper body)
        /// </summary>
        /// <summary>
        /// -shottest: stand a Brute and the Butcher (wave-5 stats) at several ranges, aim at the chest and fire the
        /// shotgun (and rifle for comparison). Logs pellets that hit, damage per shot and shots-to-kill.
        /// </summary>
        System.Collections.IEnumerator ShotTest()
        {
            var p = _gm.Player;
            var fwd = Vector3.ProjectOnPlane(p.Cam.transform.forward, Vector3.up).normalized;
            if (fwd.sqrMagnitude < 0.1f) fwd = p.transform.forward;
            // Third-person view (shoulder camera) for this run; restored at the end so prefs are unchanged.
            bool flipped = !PlayerController.ThirdPerson;
            if (flipped) p.ToggleView();
            Debug.Log("[Shot] view=" + (PlayerController.ThirdPerson ? "third person" : "first person"));
            foreach (var kind in new ZombieKind[0])   // (range table done; see git history) 
                foreach (var dist in new[] { 2f, 4f, 8f, 14f })
                    foreach (int gun in new[] { 1, 2 })
                    {
                        var z = Zombie.Spawn(kind, p.transform.position - Vector3.up * 0.9f + fwd * dist, 5, _gm.WorldRoot);
                        yield return new WaitForSeconds(3.5f);   // let it rise out of the ground (body collider turns on)
                        float hp0 = z.Health;
                        int shots = 0, pellets = 0, maxPellets = _gm.Weapons.Weapons[gun].Pellets * 4;
                        for (; shots < 4 && !z.IsDead; shots++)
                        {
                            p.AimAt(z.transform.position + Vector3.up * 1.0f * z.transform.localScale.y);   // chest
                            yield return null;
                            _gm.Weapons.DebugFire(gun);
                            pellets += _gm.Weapons.DebugPelletsHit;
                            yield return new WaitForSeconds(0.1f);
                        }
                        float dealt = hp0 - Mathf.Max(0f, z.Health);
                        Debug.Log($"[Shot] {kind} hp={hp0:0} dist={dist}m gun={_gm.Weapons.Weapons[gun].Name} shots={shots} pelletsHit={pellets}/{maxPellets} " +
                                  $"dmg/shot={dealt / shots:0} => ~{Mathf.CeilToInt(hp0 / Mathf.Max(1f, dealt / shots))} shots to kill");
                        Destroy(z.gameObject);
                        Zombie.Alive.Remove(z);
                        yield return null;
                    }
            // Bald-man Brute (stock body 3): does the visible body stay on its hitbox while walking, and does
            // shooting what you SEE (renderer bounds centre) hit it?
            for (int run = 0; run < 2; run++)
            {
                var kind = run == 0 ? ZombieKind.Brute : ZombieKind.Walker;
                var z = Zombie.Spawn(kind, p.transform.position - Vector3.up * 0.9f + fwd * 12f, 5, _gm.WorldRoot, stock: 3);
                var rends = z.GetComponentsInChildren<Renderer>();
                yield return null;
                var anm = z.GetComponentInChildren<Animator>();
                if (anm != null && anm.isHuman)
                {
                    float Y(HumanBodyBones b) { var t = anm.GetBoneTransform(b); return t != null ? t.position.y - z.transform.position.y : -99f; }
                    Debug.Log($"[Shot] bald avatar={(anm.avatar != null ? anm.avatar.name : "null")} valid={(anm.avatar != null && anm.avatar.isValid)} human={anm.isHuman} animatorObj={anm.name} children={anm.transform.childCount} first={(anm.transform.childCount > 0 ? anm.transform.GetChild(0).name : "-")}");
                    Debug.Log($"[Shot] bald bones: head={Y(HumanBodyBones.Head):0.00} hips={Y(HumanBodyBones.Hips):0.00} footL={Y(HumanBodyBones.LeftFoot):0.00} rootScale={z.transform.localScale.x:0.00} modelScale={anm.transform.lossyScale.x:0.000}");
                }
                foreach (var r in rends) Debug.Log($"[Shot] bald renderer {r.name} ({r.GetType().Name}) size={r.bounds.size} centre-root={r.bounds.center - z.transform.position} enabled={r.enabled}");
                for (float t = 0; t < 7f; t += 0.5f)
                {
                    yield return new WaitForSeconds(0.5f);
                    var bnd = rends[0].bounds; foreach (var r in rends) bnd.Encapsulate(r.bounds);
                    var off = bnd.center - z.transform.position; off.y = 0;
                    Debug.Log($"[Shot] bald {kind} t={t:0.0} visual-offset={off.magnitude:0.00}m visualH={bnd.size.y:0.00} visualW={Mathf.Max(bnd.size.x, bnd.size.z):0.00} root={z.transform.position:F1} {z.DebugState}");
                }
                float hp0 = z.Health; int pellets = 0;
                for (int s = 0; s < 4 && !z.IsDead; s++)
                {
                    var bnd = rends[0].bounds; foreach (var r in rends) bnd.Encapsulate(r.bounds);
                    p.AimAt(bnd.center + Vector3.up * bnd.extents.y * 0.25f);   // where a player aims: the visible chest
                    yield return null;
                    _gm.Weapons.DebugFire(1);
                    pellets += _gm.Weapons.DebugPelletsHit;
                    yield return new WaitForSeconds(0.3f);
                }
                Debug.Log($"[Shot] bald {kind} hp={hp0:0} -> {z.Health:0} pelletsHit={pellets}/36 dead={z.IsDead}");
                if (!z.IsDead) { Destroy(z.gameObject); Zombie.Alive.Remove(z); }
                yield return new WaitForSeconds(1f);
            }
            if (flipped) p.ToggleView();
            Debug.Log("[Shot] done");
            Application.Quit();
        }

        System.Collections.IEnumerator AnimCheck()
        {
            var list = new System.Collections.Generic.List<Zombie>();
            var root = _gm.WorldRoot;
            var origin = new Vector3(-30f, 0f, 30f);
            int n = 0;
            void Add(Zombie z) { z.DebugPlayMove(); list.Add(z); n++; }
            var roster = ZombieRoster.Instance;
            if (roster != null)
                for (int i = 0; i < roster.Bodies.Length; i++)
                    foreach (var k in new[] { ZombieKind.Walker, ZombieKind.Walker, ZombieKind.Runner })
                        Add(Zombie.Spawn(k, origin + new Vector3((n % 10) * 3f, 0, (n / 10) * 3f), 1, root, true, civilian: -1, age: ZombieAge.Adult, stock: i));
            for (int c = 0; c < Zombie.Civilians.Length; c++)
                Add(Zombie.Spawn(ZombieKind.Walker, origin + new Vector3((n % 10) * 3f, 0, (n / 10) * 3f), 1, root, true, civilian: c, age: ZombieAge.Adult, stock: -1));
            foreach (var k in new[] { ZombieKind.Walker, ZombieKind.Walker, ZombieKind.Runner, ZombieKind.Crawler, ZombieKind.Brute, ZombieKind.Boss })
                Add(Zombie.Spawn(k, origin + new Vector3((n % 10) * 3f, 0, (n / 10) * 3f), 1, root, true, civilian: -1, age: ZombieAge.Adult, stock: -1));

            int count = list.Count;
            var feetMin = new float[count]; var feetMax = new float[count];
            var hipsMin = new float[count]; var hipsMax = new float[count];
            var xzMin = new Vector2[count]; var xzMax = new Vector2[count];
            var rollMin = new float[count]; var rollMax = new float[count];
            var prevFoot = new Vector3[count]; var prevWhich = new int[count];
            var stance = new System.Collections.Generic.List<float>[count];
            for (int i = 0; i < count; i++) stance[i] = new System.Collections.Generic.List<float>();
            for (int i = 0; i < count; i++)
            {
                feetMin[i] = hipsMin[i] = rollMin[i] = float.MaxValue; feetMax[i] = hipsMax[i] = rollMax[i] = float.MinValue;
                xzMin[i] = Vector2.one * float.MaxValue; xzMax[i] = Vector2.one * float.MinValue;
            }
            yield return new WaitForSeconds(0.5f);
            float t0 = Time.time;
            while (Time.time - t0 < 4f)
            {
                yield return new WaitForEndOfFrame();
                for (int i = 0; i < count; i++)
                {
                    var z = list[i];
                    var b = z.DebugBones();
                    if (b[0] == null) continue;
                    float s = z.transform.localScale.x;
                    var tr = z.transform;
                    var hips = tr.InverseTransformPoint(b[0].position);   // local space already divides by scale
                    float fl = b[1] != null ? tr.InverseTransformPoint(b[1].position).y : 0f;
                    float fr = b[2] != null ? tr.InverseTransformPoint(b[2].position).y : 0f;
                    float foot = Mathf.Min(fl, fr);
                    // Stance-foot ground speed: the planted (lowest) foot slides backward at the clip's walk speed.
                    var lowBone = fl <= fr ? b[1] : b[2];
                    int which = fl <= fr ? 1 : 2;
                    if (lowBone != null)
                    {
                        var lp = tr.InverseTransformPoint(lowBone.position);
                        if (which == prevWhich[i] && Time.deltaTime > 0f && foot < feetMin[i] + 0.04f)
                            stance[i].Add(-(lp.z - prevFoot[i].z) / Time.deltaTime);
                        prevFoot[i] = lp; prevWhich[i] = which;
                    }
                    feetMin[i] = Mathf.Min(feetMin[i], foot); feetMax[i] = Mathf.Max(feetMax[i], foot);
                    hipsMin[i] = Mathf.Min(hipsMin[i], hips.y); hipsMax[i] = Mathf.Max(hipsMax[i], hips.y);
                    xzMin[i] = Vector2.Min(xzMin[i], new Vector2(hips.x, hips.z)); xzMax[i] = Vector2.Max(xzMax[i], new Vector2(hips.x, hips.z));
                    if (b[3] != null)
                    {
                        var v = tr.InverseTransformDirection(b[3].position - b[0].position);
                        float roll = Mathf.Atan2(v.x, v.y) * Mathf.Rad2Deg;
                        rollMin[i] = Mathf.Min(rollMin[i], roll); rollMax[i] = Mathf.Max(rollMax[i], roll);
                    }
                }
            }
            for (int i = 0; i < count; i++)
            {
                var d = xzMax[i] - xzMin[i];
                stance[i].Sort();
                float strideSpeed = stance[i].Count > 4 ? stance[i][stance[i].Count / 2] : float.NaN;
                Debug.Log($"[Anim] {list[i].Kind,-7} {list[i].DebugName,-60} feetMin={feetMin[i]:0.00} hipsBob={hipsMax[i] - hipsMin[i]:0.00} hipsXZ={Mathf.Max(d.x, d.y):0.00} roll={rollMax[i] - rollMin[i]:0} clipSpeed={strideSpeed:0.00}");
            }
            Debug.Log("[Smoke] DONE animcheck");
            Application.Quit();
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _t += dt;
            _frames++;
            _fpsAccum += dt;
            if (_god) _gm.Player.God = true;   // the player is rebuilt on every map change
            if (!_bestiary && !_animCheck && !_titleOnly) Bot();

            if (_t >= _nextLog)
            {
                _nextLog = _t + 2f;
                var w = _gm.Weapons.Current;
                if (_gm.Player.Body != null) Debug.Log("[Smoke] ik: " + _gm.Player.Body.DebugIK);
                Debug.Log($"[Smoke] t={_t:0} state={_gm.State} wave={_gm.Wave} alive={Zombie.Alive.Count} left={_gm.ZombiesRemaining} " +
                          $"kills={_gm.Kills} hs={_gm.Headshots} score={_gm.Score} hp={_gm.Player.Health:0} gun={w.Name} {w.Mag}/{w.Reserve} " +
                          $"fps={_frames / Mathf.Max(0.001f, _fpsAccum):0} nearest={NearestDistance():0.0}m");
                _frames = 0;
                _fpsAccum = 0f;
            }

            // -staydead: linger 8 s on the death screen so it can be screenshot.
            if (_gm.State == GameManager.GameState.GameOver && _diedAt < 0f) _diedAt = _t;
            float linger = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-staydead") >= 0 ? 8f : 0f;
            if (_t >= _duration || _gm.State == GameManager.GameState.GameOver && _t > 5f && !_gm.Player.God && _t - _diedAt >= linger)
            {
                foreach (var zz in Zombie.Alive) Debug.Log("[Smoke] alive: " + zz.DebugState);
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
                // Exercise locomotion: idle, forward, strafe right, backward, strafe left (2 s each).
                var moves = new[] { Vector3.zero, Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
                _gm.Player.BotInput = moves[(int)(_t / 2f) % moves.Length] * 0.6f;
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
