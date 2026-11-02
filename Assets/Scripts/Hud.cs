using System.Collections.Generic;
using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// Immediate-mode (OnGUI) HUD: crosshair, hit markers, health/stamina, ammo, wave info, score,
    /// kill popups, damage vignette, and the title / pause / game-over screens.
    /// </summary>
    public class Hud : MonoBehaviour
    {
        class PopupItem { public string Text; public Color Color; public float Age; }

        readonly List<PopupItem> _popups = new List<PopupItem>();
        string _banner, _bannerSub;
        float _bannerT, _bannerDur = 1f, _damage, _hitT;
        bool _hitHead;
        Texture2D _vignette;
        GUIStyle _style;
        float _k;   // UI scale relative to 1080p

        public void Banner(string title, string sub, float duration = 3.5f)
        {
            _banner = title; _bannerSub = sub; _bannerT = _bannerDur = duration;
        }

        public void Popup(string text, Color color)
        {
            _popups.Add(new PopupItem { Text = text, Color = color });
            if (_popups.Count > 5) _popups.RemoveAt(0);
        }

        /// <summary>Current damage-flash level 0..1 (decays over ~0.7 s).</summary>
        public float DamageAmount => _damage;

        public void DamageFlash(float amount) => _damage = Mathf.Min(1f, _damage + Mathf.Max(0.25f, amount));
        public void HitMarker(bool head) { _hitT = 0.15f; _hitHead = head; }

        void Awake()
        {
            // Radial gradient: transparent centre, opaque edges. Tinted red at draw time.
            const int n = 256;
            var rng = new System.Random(5);
            _vignette = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 1.4f, Mathf.Sqrt(dx * dx + dy * dy)));
                    a = Mathf.Clamp01(a + ((float)rng.NextDouble() - 0.5f) / 128f);   // dither: hides 8-bit banding
                    _vignette.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            _vignette.Apply();
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _damage = Mathf.Max(0f, _damage - dt * 1.4f);
            _hitT -= dt;
            _bannerT -= dt;
            for (int i = _popups.Count - 1; i >= 0; i--)
            {
                _popups[i].Age += dt;
                if (_popups[i].Age > 1.6f) _popups.RemoveAt(i);
            }
        }

        // ------------------------------------------------------------------ drawing helpers

        int S(float px) => Mathf.Max(1, Mathf.RoundToInt(px * _k));

        static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        /// <summary>Text with a drop shadow for readability over the dark scene.</summary>
        void Text(Rect r, string s, float size, Color c, TextAnchor anchor = TextAnchor.MiddleCenter, bool bold = true)
        {
            _style.fontSize = S(size);
            _style.alignment = anchor;
            _style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            _style.normal.textColor = new Color(0, 0, 0, c.a * 0.8f);
            float o = Mathf.Max(1f, 2f * _k);
            GUI.Label(new Rect(r.x + o, r.y + o, r.width, r.height), s, _style);
            _style.normal.textColor = c;
            GUI.Label(r, s, _style);
        }

        void Bar(Rect r, float t, Color fill, Color back)
        {
            Fill(r, back);
            Fill(new Rect(r.x, r.y, r.width * Mathf.Clamp01(t), r.height), fill);
        }

        // ------------------------------------------------------------------ main

        void OnGUI()
        {
            if (_style == null) _style = new GUIStyle(GUI.skin.label) { wordWrap = false, clipping = TextClipping.Overflow };
            _k = Screen.height / 1080f;
            var gm = GameManager.I;
            if (gm == null) return;
            float W = Screen.width, H = Screen.height;
            var p = gm.Player;

            // Damage / low-health vignette.
            if (p != null)
            {
                float low = p.Health < 35f && !p.Dead ? (0.35f + 0.2f * Mathf.Sin(Time.unscaledTime * 6f)) * (1f - p.Health / 35f) : 0f;
                float a = Mathf.Min(0.62f, Mathf.Max(_damage * 0.7f, low * 0.8f, p.Dead ? 0.6f : 0f));
                if (a > 0.01f)
                {
                    GUI.color = new Color(0.65f, 0f, 0f, a);
                    GUI.DrawTexture(new Rect(0, 0, W, H), _vignette);
                    GUI.color = Color.white;
                }
            }

            switch (gm.State)
            {
                case GameManager.GameState.Title: DrawTitle(gm, W, H); return;
                case GameManager.GameState.Bestiary: DrawBestiary(gm, W, H); return;
                case GameManager.GameState.GameOver: DrawGameOver(gm, W, H); return;
                case GameManager.GameState.Victory: DrawVictory(gm, W, H); return;
            }

            DrawGameplay(gm, W, H);
            if (gm.State == GameManager.GameState.Paused) DrawPause(W, H);
            else if (Cursor.lockState != CursorLockMode.Locked)
                Text(new Rect(0, H * 0.62f, W, S(40)), "CLICK TO CAPTURE MOUSE", 26, new Color(1, 1, 1, 0.8f));
        }

        void DrawGameplay(GameManager gm, float W, float H)
        {
            var p = gm.Player;
            var ws = gm.Weapons;
            var w = ws.Current;
            float cx = W / 2f, cy = H / 2f;

            // --- Dynamic crosshair (gap grows with spread) ---
            float gap = S(6) + ws.CurrentSpread * S(5);
            float len = S(10), th = Mathf.Max(2f, S(2));
            var ch = new Color(1f, 1f, 1f, 0.85f);
            Fill(new Rect(cx - th / 2, cy - gap - len, th, len), ch);
            Fill(new Rect(cx - th / 2, cy + gap, th, len), ch);
            Fill(new Rect(cx - gap - len, cy - th / 2, len, th), ch);
            Fill(new Rect(cx + gap, cy - th / 2, len, th), ch);
            Fill(new Rect(cx - th / 2, cy - th / 2, th, th), ch);

            // --- Hit marker: an X, red for headshots ---
            if (_hitT > 0f)
            {
                var old = GUI.matrix;
                GUIUtility.RotateAroundPivot(45f, new Vector2(cx, cy));
                var hc = _hitHead ? new Color(1f, 0.25f, 0.2f) : Color.white;
                float hg = S(8), hl = S(12);
                Fill(new Rect(cx - th / 2, cy - hg - hl, th, hl), hc);
                Fill(new Rect(cx - th / 2, cy + hg, th, hl), hc);
                Fill(new Rect(cx - hg - hl, cy - th / 2, hl, th), hc);
                Fill(new Rect(cx + hg, cy - th / 2, hl, th), hc);
                GUI.matrix = old;
            }

            // --- Reload progress under the crosshair ---
            if (ws.Reloading)
            {
                Bar(new Rect(cx - S(60), cy + S(40), S(120), S(6)), ws.ReloadProgress, new Color(1f, 0.85f, 0.3f), new Color(0, 0, 0, 0.5f));
                Text(new Rect(cx - S(100), cy + S(48), S(200), S(30)), "RELOADING", 18, new Color(1f, 0.85f, 0.3f));
            }
            else if (w.Mag == 0 && !w.InfiniteReserve && w.Reserve == 0)
                Text(new Rect(cx - S(150), cy + S(40), S(300), S(30)), "NO AMMO — SWITCH WEAPON", 18, new Color(1f, 0.3f, 0.3f));

            // --- Kill / pickup popups floating up from below the crosshair ---
            for (int i = 0; i < _popups.Count; i++)
            {
                var pu = _popups[i];
                float a = 1f - Mathf.Clamp01((pu.Age - 1f) / 0.6f);
                var c = pu.Color; c.a = a;
                Text(new Rect(cx - S(200), cy + S(90) + (_popups.Count - 1 - i) * S(30) - pu.Age * S(20), S(400), S(30)), pu.Text, 22, c);
            }

            // --- Health & stamina (bottom left) ---
            float x = S(40), y = H - S(90);
            Text(new Rect(x, y - S(42), S(300), S(40)), Mathf.CeilToInt(p.Health).ToString(), 40, Color.white, TextAnchor.MiddleLeft);
            Text(new Rect(x + S(80), y - S(36), S(200), S(30)), "HEALTH", 18, new Color(1, 1, 1, 0.6f), TextAnchor.MiddleLeft);
            var hpCol = Color.Lerp(new Color(0.9f, 0.15f, 0.1f), new Color(0.3f, 0.9f, 0.35f), p.Health / PlayerController.MaxHealth);
            Bar(new Rect(x, y, S(320), S(16)), p.Health / PlayerController.MaxHealth, hpCol, new Color(0, 0, 0, 0.55f));
            Bar(new Rect(x, y + S(22), S(320), S(6)), p.Stamina, new Color(0.4f, 0.75f, 1f, 0.9f), new Color(0, 0, 0, 0.45f));

            // --- Ammo & weapon slots (bottom right) ---
            float rx = W - S(40);
            string reserve = w.InfiniteReserve ? "∞" : w.Reserve.ToString();
            var magCol = w.Mag <= w.MagSize / 4 ? new Color(1f, 0.35f, 0.3f) : Color.white;
            Text(new Rect(rx - S(400), H - S(140), S(290), S(70)), w.Mag.ToString(), 64, magCol, TextAnchor.MiddleRight);
            Text(new Rect(rx - S(105), H - S(125), S(105), S(50)), "/ " + reserve, 30, new Color(1, 1, 1, 0.7f), TextAnchor.MiddleLeft);
            Text(new Rect(rx - S(400), H - S(80), S(400), S(30)), w.Name, 22, new Color(1f, 0.85f, 0.4f), TextAnchor.MiddleRight);
            for (int i = 0; i < ws.Weapons.Count; i++)
            {
                var wi = ws.Weapons[i];
                var col = !wi.Unlocked ? new Color(1, 1, 1, 0.2f) : i == ws.CurrentIndex ? new Color(1f, 0.85f, 0.4f) : new Color(1, 1, 1, 0.55f);
                string label = (i + 1) + " " + (wi.Unlocked ? wi.Name : "LOCKED (WAVE " + wi.UnlockWave + ")");
                Text(new Rect(rx - S(400), H - S(250) + i * S(28), S(400), S(26)), label, 17, col, TextAnchor.MiddleRight, false);
            }

            // --- Wave info (top centre) ---
            Text(new Rect(0, S(20), W, S(44)), gm.Level.Name + "  ·  WAVE " + gm.LocalWave + "/" + Levels.WavesPerLevel, 32, new Color(1f, 0.3f, 0.25f));
            string sub = gm.State == GameManager.GameState.Intermission
                ? "NEXT WAVE IN " + Mathf.CeilToInt(gm.IntermissionLeft)
                : gm.ZombiesRemaining + " ZOMBIES LEFT";
            Text(new Rect(0, S(62), W, S(30)), sub, 20, new Color(1, 1, 1, 0.8f));

            // --- Score (top right) ---
            Text(new Rect(W - S(440), S(20), S(400), S(44)), gm.Score.ToString("N0"), 36, Color.white, TextAnchor.MiddleRight);
            Text(new Rect(W - S(440), S(62), S(400), S(30)), "KILLS " + gm.Kills + "   BEST " + gm.HighScore.ToString("N0"), 18, new Color(1, 1, 1, 0.6f), TextAnchor.MiddleRight);

            // --- Boss bar: name + health, top of screen ---
            var boss = gm.CurrentBoss;
            if (boss != null && !boss.IsDead)
            {
                float bw = Mathf.Min(W * 0.5f, S(760)), bx = (W - bw) / 2f, by = S(132);
                Text(new Rect(bx, by - S(28), bw, S(26)), boss.Enraged ? "THE BUTCHER  —  ENRAGED" : "THE BUTCHER", 24,
                     boss.Enraged ? new Color(1f, 0.25f, 0.15f) : new Color(1f, 0.85f, 0.8f));
                Bar(new Rect(bx, by, bw, S(14)), boss.Health / boss.MaxHealth, new Color(0.75f, 0.06f, 0.04f), new Color(0, 0, 0, 0.6f));
                // Off-screen pointer so you always know where he is.
                var sp = gm.Player.Cam.WorldToScreenPoint(boss.LabelPoint);
                bool onScreen = sp.z > 0 && sp.x > 0 && sp.x < W && sp.y > 0 && sp.y < H;
                if (!onScreen)
                {
                    var rel = gm.Player.transform.InverseTransformPoint(boss.transform.position);
                    float ang = Mathf.Atan2(rel.x, rel.z) * Mathf.Rad2Deg;
                    var old = GUI.matrix;
                    var c = new Vector2(W / 2f, H / 2f);
                    GUIUtility.RotateAroundPivot(ang, c);
                    Text(new Rect(c.x - S(20), c.y - S(170), S(40), S(40)), "▲", 34, new Color(1f, 0.2f, 0.1f, 0.8f));
                    GUI.matrix = old;
                }
            }

            // --- Centre banner (wave start / cleared) ---
            if (_bannerT > 0f && !string.IsNullOrEmpty(_banner))
            {
                float a = Mathf.Clamp01(_bannerT / 0.6f) * Mathf.Clamp01((_bannerDur - _bannerT) / 0.3f + 0.2f);
                Text(new Rect(0, H * 0.24f, W, S(90)), _banner, 72, new Color(1f, 0.25f, 0.2f, a));
                Text(new Rect(0, H * 0.24f + S(80), W, S(40)), _bannerSub, 26, new Color(1f, 1f, 1f, a * 0.9f));
            }
        }

        void DrawTitle(GameManager gm, float W, float H)
        {
            Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.45f));
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 3f);
            Text(new Rect(0, H * 0.2f, W, S(140)), "DEAD ZONE", 130, new Color(0.85f, 0.12f, 0.1f));
            Text(new Rect(0, H * 0.2f + S(130), W, S(40)), "SURVIVE THE NIGHT", 28, new Color(1, 1, 1, 0.75f));
            Text(new Rect(0, H * 0.2f + S(170), W, S(34)), "developed by Trương Nhật Trung", 22, new Color(1f, 0.82f, 0.55f, 0.9f), TextAnchor.MiddleCenter, false);

            string controls =
                "WASD  move        SHIFT  sprint        SPACE  jump\n" +
                "MOUSE  aim / shoot        R  reload        1 2 3 / WHEEL  switch weapon\n" +
                "F  flashlight        V  1st/3rd person        M  music        ESC  pause        Headshots deal double damage";
            Text(new Rect(0, H * 0.86f, W, S(100)), "◀ ▶  choose map\n" + controls, 16, new Color(1, 1, 1, 0.7f), TextAnchor.MiddleCenter, false);
            // Map picker: unlocked maps selectable with arrow keys; locked ones shown greyed.
            Text(new Rect(0, H * 0.43f, W, S(34)), "MAP " + (gm.LevelIndex + 1) + " / " + Levels.All.Length, 18, new Color(1, 1, 1, 0.6f));
            Text(new Rect(0, H * 0.43f + S(26), W, S(50)), (gm.LevelIndex > 0 ? "◀   " : "     ") + gm.Level.Name + (gm.LevelIndex < gm.Unlocked ? "   ▶" : "     "), 40, new Color(1f, 0.9f, 0.7f));
            Text(new Rect(0, H * 0.43f + S(72), W, S(28)), gm.Level.Tagline, 20, new Color(1, 1, 1, 0.75f), TextAnchor.MiddleCenter, false);
            if (gm.Unlocked < Levels.All.Length - 1)
                Text(new Rect(0, H * 0.43f + S(100), W, S(26)), "NEXT LOCKED: " + Levels.All[gm.Unlocked + 1].Name + "  —  clear " + Levels.All[gm.Unlocked].Name + " (5 waves + the Butcher)", 15, new Color(1, 1, 1, 0.45f), TextAnchor.MiddleCenter, false);
            Text(new Rect(0, H * 0.72f, W, S(50)), "CLICK TO START", 38, new Color(1f, 0.85f, 0.4f, pulse));
            Text(new Rect(0, H * 0.72f + S(46), W, S(30)), "B  —  BESTIARY (see every zombie, including the boss)", 20, new Color(1, 1, 1, 0.75f));
            if (gm.HighScore > 0)
                Text(new Rect(0, H * 0.72f + S(80), W, S(30)), "BEST SCORE  " + gm.HighScore.ToString("N0"), 20, new Color(1, 1, 1, 0.6f));
        }

        /// <summary>Names and descriptions floating over each zombie in the bestiary lineup.</summary>
        void DrawBestiary(GameManager gm, float W, float H)
        {
            Fill(new Rect(0, 0, W, S(90)), new Color(0, 0, 0, 0.55f));
            Text(new Rect(0, S(14), W, S(50)), "BESTIARY", 44, new Color(0.9f, 0.15f, 0.1f));
            Text(new Rect(0, S(58), W, S(26)), "B / ESC / CLICK  —  back", 18, new Color(1, 1, 1, 0.7f));
            var cam = gm.Player.Cam;
            foreach (var z in gm.Showcase)
            {
                if (z == null) continue;
                var sp = cam.WorldToScreenPoint(z.LabelPoint);
                if (sp.z <= 0) continue;
                float x = sp.x, y = H - sp.y;
                bool boss = z.Kind == ZombieKind.Boss;
                var col = boss ? new Color(1f, 0.25f, 0.15f) : Color.white;
                bool civilianRow = z.Kind == ZombieKind.Walker && z.Label.Contains("·") && !z.Label.Contains("OFFICE");
                string name = civilianRow ? z.Label.Substring(z.Label.IndexOf('·') + 1).Trim() : Zombie.NameOf(z.Kind);
                Text(new Rect(x - S(160), y - S(50), S(320), S(28)), name, boss ? 30 : civilianRow ? 16 : 22, col);
                Text(new Rect(x - S(180), y - S(26), S(360), S(24)), civilianRow ? z.Description : Zombie.DescriptionOf(z.Kind), civilianRow ? 12 : 15, new Color(1, 1, 1, 0.75f), TextAnchor.MiddleCenter, false);
            }
        }

        void DrawVictory(GameManager gm, float W, float H)
        {
            Fill(new Rect(0, 0, W, H), new Color(0f, 0f, 0f, 0.6f));
            Text(new Rect(0, H * 0.2f, W, S(110)), "YOU SURVIVED", 96, new Color(1f, 0.85f, 0.4f));
            Text(new Rect(0, H * 0.2f + S(100), W, S(40)), "All six maps cleared. Dawn finally comes.", 26, new Color(1, 1, 1, 0.85f), TextAnchor.MiddleCenter, false);
            string stats = "KILLS " + gm.Kills + "     HEADSHOTS " + gm.Headshots + "\n" +
                           "SCORE " + gm.Score.ToString("N0") + "   (BEST " + gm.HighScore.ToString("N0") + ")";
            Text(new Rect(0, H * 0.5f, W, S(100)), stats, 30, Color.white);
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 3f);
            Text(new Rect(0, H * 0.72f, W, S(50)), "CLICK FOR THE TITLE SCREEN", 30, new Color(1f, 0.85f, 0.4f, pulse));
        }

        void DrawPause(float W, float H)
        {
            Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.6f));
            Text(new Rect(0, H * 0.32f, W, S(90)), "PAUSED", 80, Color.white);
            Text(new Rect(0, H * 0.32f + S(100), W, S(40)), "MOUSE SENSITIVITY  " + PlayerController.Sensitivity.ToString("0.00") + "   ( - / + )", 24, new Color(1, 1, 1, 0.8f));
            Text(new Rect(0, H * 0.32f + S(150), W, S(40)), "CLICK OR ESC TO RESUME     M MUSIC ON/OFF     Q TO QUIT", 24, new Color(1f, 0.85f, 0.4f));
        }

        void DrawGameOver(GameManager gm, float W, float H)
        {
            Fill(new Rect(0, 0, W, H), new Color(0.1f, 0, 0, 0.55f));
            Text(new Rect(0, H * 0.22f, W, S(130)), "YOU DIED", 120, new Color(0.9f, 0.1f, 0.08f));
            bool best = gm.Score >= gm.HighScore && gm.Score > 0;
            string stats = "SURVIVED TO WAVE " + gm.Wave + "\n" +
                           "KILLS " + gm.Kills + "     HEADSHOTS " + gm.Headshots + "\n" +
                           "SCORE " + gm.Score.ToString("N0") + (best ? "   — NEW BEST!" : "   (BEST " + gm.HighScore.ToString("N0") + ")");
            Text(new Rect(0, H * 0.45f, W, S(130)), stats, 30, Color.white);
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 3f);
            Text(new Rect(0, H * 0.7f, W, S(50)), "PRESS R OR CLICK TO TRY AGAIN", 34, new Color(1f, 0.85f, 0.4f, pulse));
        }
    }
}
