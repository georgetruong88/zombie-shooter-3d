using System.Collections.Generic;
using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// Main menu, pause menu, Settings and Controls pages. Mouse (hover, click, drag sliders) and keyboard
    /// (↑↓ select, ←→ change, ENTER confirm, ESC back) both work. Drawn with the HUD's OnGUI helpers on top of
    /// the live scene, so the selected map shows behind the main menu.
    /// The menu owns input on the Title and Paused states; GameManager handles everything else.
    /// </summary>
    public class Menu : MonoBehaviour
    {
        enum Page { None, Main, Pause, Settings, Controls }

        /// <summary>
        /// One row. A row with <see cref="Adjust"/> shows "◀ value ▶" (←/→ or clicking either half changes it);
        /// a slider also has <see cref="Fill"/>/<see cref="Set"/> for its bar (click or drag to set).
        /// </summary>
        class Item
        {
            public string Label;
            public System.Func<string> Value;
            public System.Action Activate;
            public System.Action<int> Adjust;
            public System.Func<float> Fill;
            public System.Action<float> Set;
            public System.Func<string> Note;   // small grey hint under the row when selected
        }

        Page _page = Page.None, _back = Page.Main;
        int _sel, _openedFrame = -1;
        GameManager.GameState _lastState = (GameManager.GameState)(-1);
        readonly Dictionary<Page, List<Item>> _items = new Dictionary<Page, List<Item>>();
        readonly List<Rect> _rowRects = new List<Rect>();
        readonly List<Rect> _barRects = new List<Rect>();
        readonly List<Rect> _zoneRects = new List<Rect>();   // the "◀ value ▶" area of each row (zero for buttons)
        Vector2 _lastMouse;
        bool _dragging, _resetMouse = true;   // _resetMouse: re-baseline hover so a resting cursor doesn't steal the selection
        AudioSource _ui;
        AudioClip _tick, _confirm;

        GameManager Gm => GameManager.I;

        void Awake()
        {
            BuildItems();
            // Menu sounds: short synthesized ticks (no extra assets), audible while the game is paused.
            _ui = gameObject.AddComponent<AudioSource>();
            _ui.spatialBlend = 0f;
            _ui.bypassReverbZones = true;
            _ui.ignoreListenerPause = true;
            _tick = Blip("ui_tick", new[] { 2400f }, 0.03f);
            _confirm = Blip("ui_confirm", new[] { 880f, 1320f }, 0.09f);
        }

        void Start()
        {
            // Testing hook: open a page straight away for screenshots (-menupage settings|controls).
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-menupage");
            if (i >= 0 && i + 1 < args.Length)
            {
                Track();
                if (args[i + 1] == "settings") Open(Page.Settings);
                else if (args[i + 1] == "controls") Open(Page.Controls);
            }
        }

        /// <summary>Short sine blips (one per frequency, back to back) with a fast decay.</summary>
        static AudioClip Blip(string name, float[] freqs, float seconds)
        {
            const int rate = 44100;
            int per = Mathf.RoundToInt(seconds * rate / freqs.Length);
            var data = new float[per * freqs.Length];
            for (int f = 0; f < freqs.Length; f++)
                for (int n = 0; n < per; n++)
                {
                    float t = n / (float)rate;
                    data[f * per + n] = Mathf.Sin(2f * Mathf.PI * freqs[f] * t) * Mathf.Exp(-t * 4f * freqs.Length / seconds) * 0.35f;   // fast exponential decay
                }
            var clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        // ------------------------------------------------------------------ pages

        void BuildItems()
        {
            _items[Page.Main] = new List<Item>
            {
                new Item { Label = "PLAY", Activate = () => { Confirm(); Gm.StartGame(); } },
                new Item { Label = "MAP", Value = () => Gm.Level.Name, Adjust = d => Gm.SelectLevel(d),
                           Note = () => (Gm.LevelIndex + 1) + " / " + Levels.All.Length + "   ·   " + Gm.Level.Tagline },
                new Item { Label = "BESTIARY", Activate = () => { Confirm(); Gm.EnterBestiary(); },
                           Note = () => "see every zombie, including the boss" },
                new Item { Label = "SETTINGS", Activate = () => Open(Page.Settings) },
                new Item { Label = "CONTROLS", Activate = () => Open(Page.Controls) },
                new Item { Label = "QUIT", Activate = Application.Quit },
            };

            _items[Page.Pause] = new List<Item>
            {
                new Item { Label = "RESUME", Activate = () => Gm.Resume() },
                new Item { Label = "SETTINGS", Activate = () => Open(Page.Settings) },
                new Item { Label = "CONTROLS", Activate = () => Open(Page.Controls) },
                new Item { Label = "RESTART MAP", Activate = () => { Confirm(); Gm.RestartFromPause(); }, Note = () => "back to wave 1 of this map, score resets" },
                new Item { Label = "MAIN MENU", Activate = () => { Confirm(); Gm.QuitToTitle(); }, Note = () => "abandon this run (your best score is kept)" },
                new Item { Label = "QUIT GAME", Activate = Application.Quit },
            };

            _items[Page.Settings] = new List<Item>
            {
                Slider("MASTER VOLUME", () => Settings.MasterVolume, v => Settings.MasterVolume = v, 0f, 1f, 0.1f, v => Mathf.RoundToInt(v * 100) + "%"),
                Slider("MUSIC VOLUME", () => Settings.MusicVolume, v => Settings.MusicVolume = v, 0f, 1f, 0.1f, v => Mathf.RoundToInt(v * 100) + "%",
                       () => "M toggles music on/off at any time"),
                Slider("MOUSE SENSITIVITY", () => Settings.Sensitivity, v => Settings.Sensitivity = v, 0.25f, 10f, 0.25f, v => v.ToString("0.00")),
                Toggle("INVERT MOUSE Y", () => Settings.InvertY, v => Settings.InvertY = v),
                Slider("FIELD OF VIEW", () => Settings.Fov, v => Settings.Fov = Mathf.RoundToInt(v), 60f, 100f, 5f, v => Mathf.RoundToInt(v) + "°",
                       () => "first person; third person uses 5° less"),
                Choice("CAMERA", () => PlayerController.ThirdPerson ? "THIRD PERSON" : "FIRST PERSON", d => Gm.Player.ToggleView(), () => "V switches in game too"),
                Slider("BRIGHTNESS", () => Settings.Brightness, v => Settings.Brightness = v, -1f, 1f, 0.1f, v => (v >= 0 ? "+" : "") + v.ToString("0.0")),
                Choice("GRAPHICS", () => Settings.LowGraphics ? "LOW" : GameManager.LowGraphics ? "HIGH (-lowgfx: LOW)" : "HIGH", d => Gm.SetLowGraphics(!Settings.LowGraphics),
                       () => Gm.State == GameManager.GameState.Paused ? "post effects update on the next map load" : "LOW: no shadows / ambient occlusion, for weak GPUs"),
                Choice("DISPLAY", () => Screen.fullScreenMode == FullScreenMode.Windowed ? "WINDOWED" : "FULLSCREEN", d => Settings.ToggleFullscreen()),
                Choice("RESOLUTION", () => Screen.width + " × " + Screen.height, Settings.StepResolution),
                Toggle("VSYNC", () => Settings.VSync, v => Settings.VSync = v, () => "off = up to 120 FPS, may tear"),
                Toggle("SHOW FPS", () => Settings.ShowFps, v => Settings.ShowFps = v),
                new Item { Label = "RESET TO DEFAULTS", Activate = ResetDefaults },
                new Item { Label = "BACK", Activate = Close },
            };

            _items[Page.Controls] = new List<Item> { new Item { Label = "BACK", Activate = Close } };
        }

        /// <summary>A numeric option: ←/→ steps it, the bar can be clicked or dragged. Saved and applied on every change.</summary>
        Item Slider(string label, System.Func<float> get, System.Action<float> set, float min, float max, float step,
                    System.Func<float, string> fmt, System.Func<string> note = null)
        {
            void Put(float v)
            {
                v = Mathf.Clamp(Mathf.Round((v - min) / step) * step + min, min, max);   // snap to the step grid
                if (Mathf.Approximately(v, get())) return;
                set(v);
                Changed();
            }
            return new Item
            {
                Label = label, Note = note,
                Value = () => fmt(get()),
                Adjust = d => Put(get() + d * step),
                Fill = () => Mathf.InverseLerp(min, max, get()),
                Set = t => Put(Mathf.Lerp(min, max, t)),
            };
        }

        Item Toggle(string label, System.Func<bool> get, System.Action<bool> set, System.Func<string> note = null) => new Item
        {
            Label = label, Note = note,
            Value = () => get() ? "ON" : "OFF",
            Adjust = d => { set(!get()); Changed(); },
        };

        Item Choice(string label, System.Func<string> value, System.Action<int> step, System.Func<string> note = null) => new Item
        {
            Label = label, Note = note, Value = value,
            Adjust = d => { step(d); Changed(); },
        };

        void Changed()
        {
            Settings.ApplyLive();
            Settings.Save();
            Tick();
        }

        void ResetDefaults()
        {
            Settings.MasterVolume = 1f; Settings.MusicVolume = 1f; Settings.Sensitivity = 2f; Settings.InvertY = false;
            Settings.Fov = 75; Settings.Brightness = 0f; Settings.VSync = true; Settings.ShowFps = false;
            Gm.SetLowGraphics(false);
            Changed();
            Confirm();
        }

        void Open(Page p)
        {
            _back = _page;
            _page = p;
            _sel = 0;
            _resetMouse = true;
            _openedFrame = Time.frameCount;
            Confirm();
        }

        /// <summary>Settings / Controls: back to whichever menu opened them.</summary>
        void Close()
        {
            _page = _back;
            _sel = 0;
            _resetMouse = true;
            _openedFrame = Time.frameCount;
            Settings.Save();
            Tick();
        }

        void Tick() { if (_ui != null) _ui.PlayOneShot(_tick, 0.5f); }
        void Confirm() { if (_ui != null) _ui.PlayOneShot(_confirm, 0.45f); }

        /// <summary>
        /// Follow the game state: Title → main menu, Paused → pause menu, anything else → hidden.
        /// The frame a menu appears ignores input, so the ESC/click that opened it can't also act on it.
        /// </summary>
        void Track()
        {
            var gm = Gm;
            if (gm == null || gm.State == _lastState) return;
            _lastState = gm.State;
            _openedFrame = Time.frameCount;
            _page = gm.State == GameManager.GameState.Title ? Page.Main
                  : gm.State == GameManager.GameState.Paused ? Page.Pause : Page.None;
            _sel = 0;
            _dragging = false;
            _resetMouse = true;
        }

        List<Item> Items => _page == Page.None ? null : _items[_page];

        // ------------------------------------------------------------------ keyboard

        void Update()
        {
            Track();
            var items = Items;
            if (items == null || Time.frameCount == _openedFrame) return;
            var it = items[Mathf.Clamp(_sel, 0, items.Count - 1)];

            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) { _sel = (_sel + items.Count - 1) % items.Count; Tick(); }
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) { _sel = (_sel + 1) % items.Count; Tick(); }
            else if (it.Adjust != null && (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A))) it.Adjust(-1);
            else if (it.Adjust != null && (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))) it.Adjust(1);
            else if (_page == Page.Main && (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A))) Gm.SelectLevel(-1);   // map from any row
            else if (_page == Page.Main && (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D))) Gm.SelectLevel(1);
            else if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.Space))
            {
                if (it.Activate != null) it.Activate();
                else it.Adjust?.Invoke(1);
            }
            else if (Input.GetKeyDown(KeyCode.Escape) || (_page == Page.Pause && Input.GetKeyDown(KeyCode.P)))
            {
                if (_page == Page.Settings || _page == Page.Controls) Close();
                else if (_page == Page.Pause) Gm.Resume();
            }
            else if (_page == Page.Main && Input.GetKeyDown(KeyCode.B)) Gm.EnterBestiary();
        }

        // ------------------------------------------------------------------ drawing + mouse

        void OnGUI()
        {
            Track();
            var gm = Gm;
            var items = Items;
            if (gm == null || items == null || gm.Hud == null) return;
            GUI.depth = -10;   // above the HUD
            var hud = gm.Hud;
            hud.BeginGUI();
            float W = Screen.width, H = Screen.height;

            switch (_page)
            {
                case Page.Main: DrawMain(hud, gm, W, H); break;
                case Page.Pause: DrawPause(hud, W, H); break;
                case Page.Settings: DrawSettings(hud, W, H); break;
                case Page.Controls: DrawControls(hud, W, H); break;
            }
            HandleMouse(items);
        }

        void DrawMain(Hud h, GameManager gm, float W, float H)
        {
            Hud.Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.42f));
            // Blood spray behind the logo, then the dripping, clawed, grimy logo itself.
            Hud.Blood(new Rect(W / 2f - h.S(640), h.S(40), h.S(1280), h.S(300)), Gore.Splatter, 0.7f);
            h.GoreText(new Rect(0, h.S(90), W, h.S(140)), "DEAD ZONE", Gore.Kind.Logo, 180, 1f, true);
            h.Text(new Rect(0, h.S(250), W, h.S(40)), "S U R V I V E   T H E   N I G H T", 26, new Color(1, 1, 1, 0.8f), TextAnchor.MiddleCenter, true, Hud.UiFont.Menu);
            h.Text(new Rect(0, h.S(290), W, h.S(34)), "developed by Trương Nhật Trung", 22, new Color(1f, 0.82f, 0.55f, 0.9f), TextAnchor.MiddleCenter, false);

            float y = DrawRows(h, _items[Page.Main], W / 2f - h.S(270), h.S(372), h.S(540), h.S(58), h.S(8), 0f);

            if (gm.Unlocked < Levels.All.Length - 1)
                h.Text(new Rect(0, y + h.S(14), W, h.S(26)), "NEXT LOCKED: " + Levels.All[gm.Unlocked + 1].Name + "  —  clear " + Levels.All[gm.Unlocked].Name + " (5 waves + the Butcher)",
                       17, new Color(1, 1, 1, 0.5f), TextAnchor.MiddleCenter, false, Hud.UiFont.Note);
            if (gm.HighScore > 0)
                h.Text(new Rect(0, y + h.S(42), W, h.S(30)), "BEST SCORE  " + gm.HighScore.ToString("N0"), 22, new Color(1, 1, 1, 0.65f), TextAnchor.MiddleCenter, true, Hud.UiFont.Menu);
            Footer(h, W, H, "UP/DOWN  select      LEFT/RIGHT  change map      ENTER  confirm      B  bestiary      M  music");
        }

        void DrawPause(Hud h, float W, float H)
        {
            Hud.Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.6f));
            h.GoreText(new Rect(0, h.S(170), W, h.S(100)), "PAUSED", Gore.Kind.Heading, 84);
            DrawRows(h, _items[Page.Pause], W / 2f - h.S(240), h.S(320), h.S(480), h.S(56), h.S(8), 0f);
            Footer(h, W, H, "UP/DOWN  select      ENTER  confirm      ESC  resume");
        }

        void DrawSettings(Hud h, float W, float H)
        {
            Hud.Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.7f));
            h.GoreText(new Rect(0, h.S(36), W, h.S(80)), "SETTINGS", Gore.Kind.Heading, 70);
            float pw = h.S(820);
            DrawRows(h, _items[Page.Settings], (W - pw) / 2f, h.S(130), pw, h.S(52), h.S(5), h.S(340));
            Footer(h, W, H, "UP/DOWN  select      LEFT/RIGHT  change  (or click / drag)      ESC  back      saved automatically");
        }

        void DrawControls(Hud h, float W, float H)
        {
            Hud.Fill(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.7f));
            h.GoreText(new Rect(0, h.S(60), W, h.S(80)), "CONTROLS", Gore.Kind.Heading, 64);
            string[,] binds =
            {
                { "W A S D", "move" }, { "SHIFT", "sprint" }, { "SPACE", "jump" },
                { "MOUSE", "aim" }, { "LEFT CLICK", "shoot" }, { "R", "reload" },
                { "1  2  3  /  WHEEL", "switch weapon" }, { "F", "flashlight" }, { "V", "first / third person" },
                { "M", "music on / off" }, { "ESC  /  P", "pause menu" }, { "", "" },
                { "HEADSHOTS", "double damage" }, { "BRUTES & BOSS", "drop health + ammo" },
            };
            float y = h.S(170), cx = W / 2f;
            for (int i = 0; i < binds.GetLength(0); i++, y += h.S(40))
            {
                h.Text(new Rect(cx - h.S(420), y, h.S(400), h.S(36)), binds[i, 0], 26, new Color(1f, 0.85f, 0.4f), TextAnchor.MiddleRight, true, Hud.UiFont.Menu);
                h.Text(new Rect(cx + h.S(30), y, h.S(420), h.S(36)), binds[i, 1], 22, new Color(1, 1, 1, 0.85f), TextAnchor.MiddleLeft, false, Hud.UiFont.Note);
            }
            DrawRows(h, _items[Page.Controls], cx - h.S(160), y + h.S(30), h.S(320), h.S(54), 0f, 0f);
            Footer(h, W, H, "ESC  back");
        }

        /// <summary>
        /// Draw a column of rows and remember their rects for mouse hit-testing. valueW &gt; 0 puts values in a
        /// right-hand zone of that width (Settings); 0 shows them inline after the label (main menu map row).
        /// Returns the y below the last row.
        /// </summary>
        float DrawRows(Hud h, List<Item> items, float x, float y, float w, float rowH, float gap, float valueW)
        {
            _rowRects.Clear(); _barRects.Clear(); _zoneRects.Clear();
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                var r = new Rect(x, y, w, rowH);
                bool sel = i == _sel;
                _rowRects.Add(r);
                Hud.Fill(r, new Color(0f, 0f, 0f, sel ? 0.5f : 0.38f));
                // Highlighted row: a bloody brush smear instead of a flat bar.
                if (sel) Hud.Blood(new Rect(r.x - h.S(24), r.y - rowH * 0.12f, r.width + h.S(48), rowH * 1.24f), Gore.Smear, 0.95f, i % 2 == 1);
                // Main menu: small splatters beside some of the buttons.
                if (_page == Page.Main && i % 2 == 0)
                    Hud.Blood(new Rect(i % 4 == 0 ? r.x - h.S(110) : r.xMax - h.S(10), r.y - h.S(6), h.S(120), rowH * 0.9f), Gore.Flick, 0.55f, i % 4 == 0);
                var labelCol = sel ? Color.white : new Color(1, 1, 1, 0.78f);
                var accent = new Color(1f, 0.85f, 0.4f, sel ? 1f : 0.8f);
                float fs = rowH > h.S(55) ? 28 : 22;
                var bar = Rect.zero;
                var zone = Rect.zero;

                if (it.Value == null)
                    h.Text(r, it.Label, fs, labelCol, TextAnchor.MiddleCenter, true, Hud.UiFont.Menu);   // plain button: centred
                else if (valueW <= 0f)
                {
                    // Inline: "MAP   ◀ PARKING LOT ▶"
                    zone = r;
                    h.Text(new Rect(r.x + h.S(26), r.y, h.S(120), r.height), it.Label, fs * 0.75f, new Color(1, 1, 1, 0.55f), TextAnchor.MiddleLeft, true, Hud.UiFont.Menu);
                    // Value in Bebas, arrows (not in that font) in the default face hugging either side of it.
                    var vr = new Rect(r.x + h.S(90), r.y, r.width - h.S(110), r.height);
                    string val = it.Value();
                    float half = h.Measure(val, fs, Hud.UiFont.Menu) / 2f + h.S(26);
                    h.Text(vr, val, fs, accent, TextAnchor.MiddleCenter, true, Hud.UiFont.Menu);
                    h.Text(new Rect(vr.center.x - half - h.S(20), r.y, h.S(30), r.height), "◀", fs * 0.8f, accent);
                    h.Text(new Rect(vr.center.x + half - h.S(10), r.y, h.S(30), r.height), "▶", fs * 0.8f, accent);
                }
                else
                {
                    h.Text(new Rect(r.x + h.S(26), r.y, r.width - valueW, r.height), it.Label, fs, labelCol, TextAnchor.MiddleLeft, true, Hud.UiFont.Menu);
                    zone = new Rect(r.xMax - valueW - h.S(16), r.y, valueW, r.height);
                    h.Text(new Rect(zone.x, zone.y, h.S(30), zone.height), "◀", fs * 0.8f, accent);
                    h.Text(new Rect(zone.xMax - h.S(30), zone.y, h.S(30), zone.height), "▶", fs * 0.8f, accent);
                    if (it.Fill != null)
                    {
                        // Slider: bar + number.
                        bar = new Rect(zone.x + h.S(40), zone.center.y - h.S(5), zone.width - h.S(170), h.S(10));
                        h.Bar(bar, it.Fill(), new Color(0.85f, 0.18f, 0.12f), new Color(1, 1, 1, 0.15f));
                        h.Text(new Rect(bar.xMax, zone.y, zone.xMax - h.S(30) - bar.xMax, zone.height), it.Value(), fs * 0.9f, accent, TextAnchor.MiddleCenter, true, Hud.UiFont.Menu);
                    }
                    else h.Text(new Rect(zone.x + h.S(30), zone.y, zone.width - h.S(60), zone.height), it.Value(), fs * 0.9f, accent, TextAnchor.MiddleCenter, true, Hud.UiFont.Menu);
                }
                _barRects.Add(bar);
                _zoneRects.Add(zone);
                y += rowH + gap;

                // Hint for the selected row, tucked under it.
                if (sel && it.Note != null)
                {
                    string note = it.Note();
                    if (!string.IsNullOrEmpty(note))
                    {
                        h.Text(new Rect(r.x, r.yMax, r.width, h.S(24)), note, 17, new Color(1, 1, 1, 0.65f), TextAnchor.MiddleCenter, false, Hud.UiFont.Note);
                        y += h.S(22);
                    }
                }
            }
            return y;
        }

        /// <summary>Hover selects (only when the mouse actually moved), click activates/steps, drag sets sliders.</summary>
        void HandleMouse(List<Item> items)
        {
            var e = Event.current;
            var m = e.mousePosition;
            int hit = _rowRects.FindIndex(r => r.Contains(m));
            // Hover uses the real cursor (Input.mousePosition, flipped to GUI space): Event.mousePosition is not
            // meaningful on keyboard events, which made ↑/↓ look like mouse movement and jump to the hovered row.
            var cursor = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            if (_resetMouse) { _lastMouse = cursor; _resetMouse = false; }
            if (e.type == EventType.Repaint && (cursor - _lastMouse).sqrMagnitude > 1f)
            {
                int over = _rowRects.FindIndex(r => r.Contains(cursor));
                if (over >= 0 && over < items.Count && over != _sel && !_dragging) { _sel = over; Tick(); }
                _lastMouse = cursor;
            }
            if (Time.frameCount == _openedFrame) { if (e.type == EventType.MouseDown) e.Use(); return; }

            if (e.type == EventType.MouseUp) _dragging = false;
            if (e.type == EventType.MouseDrag && _dragging && _sel < items.Count && _sel < _barRects.Count && items[_sel].Set != null)
            {
                var b = _barRects[_sel];
                items[_sel].Set(Mathf.Clamp01((m.x - b.x) / b.width));
                e.Use();
                return;
            }
            if (e.type != EventType.MouseDown || e.button != 0 || hit < 0 || hit >= items.Count) return;
            e.Use();
            var it = items[hit];
            _sel = hit;
            var bar = _barRects[hit];
            if (it.Set != null && bar.width > 0 && m.x >= bar.x - 4 && m.x <= bar.xMax + 4)
            {
                // Click on the bar: jump there and keep following the mouse while held.
                _dragging = true;
                it.Set(Mathf.Clamp01((m.x - bar.x) / bar.width));
            }
            else if (it.Activate != null) it.Activate();
            else if (it.Adjust != null)
            {
                // Left half of the value area (the ◀ side) steps down, right half steps up; the label steps up.
                var zone = _zoneRects[hit];
                it.Adjust(zone.width > 0 && zone.Contains(m) && m.x < zone.center.x ? -1 : 1);
            }
        }

        static void Text(Hud h, Rect r, string s, float size, Color c) => h.Text(r, s, size, c);

        static void Footer(Hud h, float W, float H, string s) =>
            h.Text(new Rect(0, H - h.S(56), W, h.S(30)), s, 19, new Color(1, 1, 1, 0.6f), TextAnchor.MiddleCenter, false, Hud.UiFont.Note);
    }
}
