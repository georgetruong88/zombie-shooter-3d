using System.Collections.Generic;
using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// Gory display text and blood decals for the UI, all generated in code (only the fonts are assets:
    /// OFL Google Fonts in Resources/Fonts — Creepster, Nosifer, Butcherman, Eater).
    ///
    /// A word is baked once into a texture: glyphs are rasterised from the font atlas on the CPU, then
    /// chewed (noise-ragged edges), stained with grime, given wet highlights and blood drips running off the
    /// letters' bottoms, optionally cut by claw scratches (dark core, fresh red rim), and drop-shadowed.
    /// Splatter, smear (selected menu row), flick (kill popups) and drop (animated drips) textures are made
    /// the same way. Baking happens outside OnGUI (GPU readback there would upset the GUI's GL state):
    /// <see cref="Get"/> queues missing words and <see cref="ProcessQueue"/> bakes them from an Update.
    /// </summary>
    public static class Gore
    {
        public enum Kind { Logo, Heading, Died, Banner, Boss }

        /// <summary>A baked word plus where its drips end (for the animated drops drawn on top).</summary>
        public class Baked
        {
            public Texture2D Tex;
            public float BakeSize;                 // font pixel size the texture was baked at
            public float TextTop, TextBottom;      // glyph box in texture pixels, measured from the top
            public readonly List<Vector3> Drips = new List<Vector3>();   // (tip x, tip y from top, width), pixels
        }

        /// <summary>How hard each kind of text is treated (in-game kinds are toned down to stay readable).</summary>
        struct Style
        {
            public string Font; public int Size;
            public float DripDensity, DripLength, Grime, Chew;
            public float Bright;   // 0..1 push toward bright red: in-game text must read over a dark scene
            public int Claws;
        }

        static Style StyleOf(Kind k)
        {
            switch (k)
            {
                case Kind.Logo:    return new Style { Font = "Creepster-Regular",  Size = 200, DripDensity = 1.0f, DripLength = 0.55f, Grime = 0.6f,  Chew = 1.0f, Claws = 4 };
                case Kind.Heading: return new Style { Font = "Eater-Regular",      Size = 130, DripDensity = 0.5f, DripLength = 0.3f,  Grime = 0.5f,  Chew = 0.8f, Claws = 3, Bright = 0.15f };
                case Kind.Died:    return new Style { Font = "Nosifer-Regular",    Size = 150, DripDensity = 0.8f, DripLength = 0.6f,  Grime = 0.35f, Chew = 0.5f, Claws = 1, Bright = 0.25f };
                case Kind.Banner:  return new Style { Font = "Butcherman-Regular", Size = 110, DripDensity = 0.3f, DripLength = 0.25f, Grime = 0.3f,  Chew = 0.35f, Claws = 0, Bright = 0.5f };
                default:           return new Style { Font = "Butcherman-Regular", Size = 64,  DripDensity = 0.3f, DripLength = 0.2f,  Grime = 0.2f,  Chew = 0.25f, Claws = 0, Bright = 0.65f };
            }
        }

        static readonly Dictionary<string, Baked> Cache = new Dictionary<string, Baked>();
        static readonly List<(string, Kind)> Queue = new List<(string, Kind)>();
        static readonly Dictionary<string, Font> Fonts = new Dictionary<string, Font>();
        static readonly Dictionary<Font, Texture2D> AtlasCopies = new Dictionary<Font, Texture2D>();

        static string Key(string text, Kind k) => (int)k + "|" + text;

        /// <summary>The baked word, or null (and queued for baking) if it isn't ready yet — draw plain text meanwhile.</summary>
        public static Baked Get(string text, Kind kind)
        {
            if (string.IsNullOrEmpty(text)) return null;
            if (Cache.TryGetValue(Key(text, kind), out var b)) return b;
            if (!Queue.Contains((text, kind))) Queue.Add((text, kind));
            return null;
        }

        /// <summary>Bake now (call from Update/Start, never from OnGUI).</summary>
        public static Baked Bake(string text, Kind kind)
        {
            var key = Key(text, kind);
            if (Cache.TryGetValue(key, out var b)) return b;
            b = BakeWord(text, kind);
            Cache[key] = b;   // null on failure too, so it isn't retried every frame
            return b;
        }

        /// <summary>Bake queued words, one per call so a burst of new text doesn't hitch a single frame.</summary>
        public static void ProcessQueue()
        {
            if (Queue.Count == 0) return;
            var (t, k) = Queue[0];
            Queue.RemoveAt(0);
            Bake(t, k);
        }

        public static void Prewarm(Kind kind, params string[] words) { foreach (var w in words) Get(w, kind); }

        // ------------------------------------------------------------------ fonts

        static Font LoadFont(string name)
        {
            if (Fonts.TryGetValue(name, out var f)) return f;
            f = Resources.Load<Font>("Fonts/" + name);
            if (f == null) Debug.LogWarning("[Gore] missing font " + name);
            Fonts[name] = f;
            return f;
        }

        /// <summary>
        /// CPU copy of a dynamic font's glyph atlas (the atlas itself isn't readable): blit to a render
        /// texture and read it back. Coverage is in alpha (Alpha8 atlas); falls back to red if alpha is empty.
        /// </summary>
        static Texture2D ReadAtlas(Font f)
        {
            var src = f.material.mainTexture;
            if (AtlasCopies.TryGetValue(f, out var old) && old != null) Object.Destroy(old);
            var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var prev = RenderTexture.active;
            Graphics.Blit(src, rt);
            RenderTexture.active = rt;
            var t = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            t.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
            t.Apply(false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            AtlasCopies[f] = t;
            return t;
        }

        // ------------------------------------------------------------------ noise helpers

        static float N(float x, float y, float seed) => Mathf.PerlinNoise(x + seed * 17.13f, y + seed * 31.7f);

        /// <summary>Fractal noise, 0..1.</summary>
        static float Fbm(float x, float y, float seed, int oct = 4)
        {
            float sum = 0, amp = 0.5f, norm = 0;
            for (int i = 0; i < oct; i++) { sum += N(x, y, seed + i) * amp; norm += amp; x *= 2.03f; y *= 2.03f; amp *= 0.5f; }
            return sum / norm;
        }

        // ------------------------------------------------------------------ word baking

        static Baked BakeWord(string text, Kind kind)
        {
            var st = StyleOf(kind);
            var font = LoadFont(st.Font);
            if (font == null) return null;
            int size = st.Size;
            font.RequestCharactersInTexture(text, size, FontStyle.Normal);
            var atlas = ReadAtlas(font);
            var apix = atlas.GetPixels32();
            bool useRed = true;
            foreach (var c in apix) if (c.a > 0 && c.a < 255) { useRed = false; break; }   // alpha holds coverage

            // Measure.
            float spacing = size * 0.03f, pen = 0, minY = float.MaxValue, maxY = float.MinValue;
            foreach (char ch in text)
            {
                if (!font.GetCharacterInfo(ch, out var ci, size, FontStyle.Normal)) { pen += size * 0.3f; continue; }
                if (ci.maxY > ci.minY) { minY = Mathf.Min(minY, ci.minY); maxY = Mathf.Max(maxY, ci.maxY); }
                pen += ci.advance + spacing;
            }
            if (minY > maxY) return null;
            float pad = size * 0.15f, dripPad = size * st.DripLength + size * 0.12f;
            int W = Mathf.CeilToInt(pen + pad * 2), H = Mathf.CeilToInt(maxY - minY + pad * 2 + dripPad);
            float baseY = dripPad + pad - minY;   // baseline, pixels from the bottom (texture rows go up)
            var A = new float[W * H];

            // Rasterise each glyph from the atlas copy (handles flipped/rotated atlas UVs via the 4 corners).
            pen = pad;
            foreach (char ch in text)
            {
                if (!font.GetCharacterInfo(ch, out var ci, size, FontStyle.Normal)) { pen += size * 0.3f; continue; }
                int x0 = Mathf.FloorToInt(pen + ci.minX), x1 = Mathf.CeilToInt(pen + ci.maxX);
                int y0 = Mathf.FloorToInt(baseY + ci.minY), y1 = Mathf.CeilToInt(baseY + ci.maxY);
                float gw = Mathf.Max(1, ci.maxX - ci.minX), gh = Mathf.Max(1, ci.maxY - ci.minY);
                for (int y = Mathf.Max(0, y0); y < Mathf.Min(H, y1); y++)
                    for (int x = Mathf.Max(0, x0); x < Mathf.Min(W, x1); x++)
                    {
                        float tx = (x + 0.5f - (pen + ci.minX)) / gw, ty = (y + 0.5f - (baseY + ci.minY)) / gh;
                        if (tx < 0 || tx > 1 || ty < 0 || ty > 1) continue;
                        var uv = Vector2.Lerp(Vector2.Lerp(ci.uvBottomLeft, ci.uvBottomRight, tx), Vector2.Lerp(ci.uvTopLeft, ci.uvTopRight, tx), ty);
                        var c = atlas.GetPixelBilinear(uv.x, uv.y);
                        float a = useRed ? c.r : c.a;
                        int i = y * W + x;
                        if (a > A[i]) A[i] = a;
                    }
                pen += ci.advance + spacing;
            }

            float seed = text.GetHashCode() % 1000 * 0.37f + (int)kind;
            var rng = new System.Random(text.GetHashCode() ^ ((int)kind * 7919));
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            // Chewed edges: push the coverage threshold around with noise, so outlines go ragged and bitten.
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    if (A[i] <= 0.01f) continue;
                    float n = Fbm(x * 0.06f, y * 0.06f, seed, 3) * 0.7f + N(x * 0.3f, y * 0.3f, seed + 9) * 0.3f;
                    A[i] = Mathf.Clamp01((A[i] - 0.5f) * 3.5f + 0.5f + (n - 0.5f) * st.Chew * 1.8f);
                }

            // Drips run down from the lowest letter pixel in randomly chosen columns.
            var D = new float[W * H];        // drip coverage
            var Hl = new float[W * H];       // wet highlight inside drips
            var b = new Baked { BakeSize = size };
            int dripCount = Mathf.RoundToInt(W / (float)size * 3f * st.DripDensity);
            for (int d = 0; d < dripCount * 3 && b.Drips.Count < dripCount; d++)
            {
                int x = (int)R(pad, W - pad);
                int yb = -1;
                for (int y = 0; y < H; y++) if (A[y * W + x] > 0.6f) { yb = y; break; }
                if (yb < 0) continue;
                bool crowded = false;
                foreach (var o in b.Drips) if (Mathf.Abs(o.x - x) < size * 0.1f) crowded = true;
                if (crowded) continue;
                float w = size * R(0.025f, 0.06f), len = size * st.DripLength * R(0.2f, 1f);
                float tipY = yb - len;
                for (int y = Mathf.Max(0, Mathf.FloorToInt(tipY - w)); y <= yb + 2 && y < H; y++)
                {
                    float t = Mathf.Clamp01((yb - y) / Mathf.Max(1f, len));   // 0 at the letter, 1 at the tip
                    float hw = w * 0.5f * (1f - 0.35f * t) * (1f + Mathf.Max(0f, 0.18f - t) * 5f)   // flared where it leaves the letter
                               * (0.9f + 0.2f * N(y * 0.05f, x, seed));
                    float cx = x + Mathf.Sin(y * 0.04f + x) * w * 0.15f;
                    for (int xx = Mathf.FloorToInt(cx - w * 1.2f); xx <= Mathf.CeilToInt(cx + w * 1.2f); xx++)
                    {
                        if (xx < 0 || xx >= W) continue;
                        float dist = Mathf.Abs(xx - cx);
                        float cov = Mathf.Clamp01(hw - dist + 0.5f);
                        // Round bulb at the tip.
                        float bd = Vector2.Distance(new Vector2(xx, y), new Vector2(cx, tipY + w * 0.2f));
                        cov = Mathf.Max(cov, Mathf.Clamp01(w * 0.62f - bd + 0.5f));
                        int i = y * W + xx;
                        if (cov > D[i]) D[i] = cov;
                        // Highlight stripe on the left third of the drip and a glint on the bulb.
                        float stripe = Mathf.Clamp01(1f - Mathf.Abs((xx - (cx - hw * 0.4f)) / Mathf.Max(0.8f, hw * 0.25f)));
                        float glint = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(xx, y), new Vector2(cx - w * 0.2f, tipY + w * 0.35f)) / (w * 0.22f));
                        Hl[i] = Mathf.Max(Hl[i], cov * Mathf.Max(stripe * 0.55f, glint));
                    }
                }
                b.Drips.Add(new Vector3(x, H - tipY, w));
            }
            for (int i = 0; i < A.Length; i++) A[i] = Mathf.Max(A[i], D[i]);

            // Claw scratches: parallel slanted strokes, dark core cut out, fresh red rim on the letters.
            var Rim = new float[W * H];
            if (st.Claws > 0)
            {
                var dir = new Vector2(0.42f, -1f).normalized;       // steep slash, top-left to bottom-right
                var nrm = new Vector2(-dir.y, dir.x);
                float glyphH = maxY - minY, gap = size * (st.Claws == 1 ? 0f : 0.17f);
                var centre = new Vector2(W * R(0.35f, 0.65f), baseY + minY + glyphH * 0.5f);
                if (st.Claws == 1) dir = new Vector2(1f, -0.32f).normalized;   // one long slash across "YOU DIED"
                nrm = new Vector2(-dir.y, dir.x);
                float halfLen = st.Claws == 1 ? W * 0.45f : glyphH * 0.75f, wMax = size * (st.Claws == 1 ? 0.06f : 0.045f);   // thin enough that the letters stay readable
                for (int c = 0; c < st.Claws; c++)
                {
                    var cc = centre + nrm * (c - (st.Claws - 1) * 0.5f) * gap + dir * R(-0.1f, 0.1f) * glyphH;
                    float lenK = R(0.75f, 1.1f);
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                        {
                            var p = new Vector2(x, y) - cc;
                            float along = Vector2.Dot(p, dir) / (halfLen * lenK);
                            if (along < -1f || along > 1f) continue;
                            float width = wMax * (1f - along * along) * (0.75f + 0.5f * N(along * 6f, c, seed + 3));
                            float perp = Mathf.Abs(Vector2.Dot(p, nrm)) + (N(x * 0.4f, y * 0.4f, seed + c) - 0.5f) * size * 0.012f;   // ragged edge
                            int i = y * W + x;
                            if (perp < width * 0.5f) { A[i] *= Mathf.Clamp01((perp - width * 0.42f) / Mathf.Max(0.5f, width * 0.08f)); D[i] = 0; }
                            else if (perp < width * 1.05f && A[i] > 0.1f) Rim[i] = Mathf.Max(Rim[i], 1f - (perp - width * 0.5f) / (width * 0.55f));
                        }
                }
            }

            // Colour: blood red with low-frequency variation, grime stains and speckle, wet top-left highlights.
            var dark = new Color(0.26f, 0.01f, 0.01f);
            var mid = new Color(0.66f, 0.05f, 0.035f);
            var dirt = new Color(0.16f, 0.09f, 0.05f);
            var cols = new Color32[W * H];
            int so = Mathf.Max(2, Mathf.RoundToInt(size * 0.03f));   // drop shadow offset
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    float a = A[i];
                    // Shadow: coverage shifted down-right (texture y goes up, so +y is "above").
                    int sx = x - so, sy = y + so;
                    float sa = sx >= 0 && sy < H ? A[sy * W + sx] * 0.75f : 0f;
                    float outA = a + sa * (1f - a);
                    if (outA <= 0.002f) { cols[i] = new Color32(0, 0, 0, 0); continue; }

                    var col = Color.Lerp(dark, mid, Fbm(x * 0.012f, y * 0.012f, seed + 5, 3) * 1.3f - 0.1f);
                    col = Color.Lerp(col, new Color(0.95f, 0.1f, 0.06f), st.Bright);
                    col = Color.Lerp(col, new Color(0.5f, 0.015f, 0.015f), D[i] * 0.6f);   // drips: darker, glossier
                    float g = Fbm(x * 0.025f, y * 0.025f, seed + 11);
                    if (g > 0.52f) col = Color.Lerp(col, dirt, Mathf.Clamp01((g - 0.52f) * st.Grime * 5f));
                    float speck = N(x * 0.9f, y * 0.9f, seed + 13);
                    if (speck > 0.72f) col *= 1f - st.Grime * 0.6f;
                    // Wet rim light where the up-left neighbour is empty.
                    int ux = Mathf.Max(0, x - 2), uy = Mathf.Min(H - 1, y + 2);
                    float edge = Mathf.Clamp01(a - A[uy * W + ux]);
                    col += new Color(0.5f, 0.3f, 0.26f) * (edge * 0.55f + Hl[i] * 0.8f);
                    if (Rim[i] > 0f) col = Color.Lerp(col, new Color(0.95f, 0.1f, 0.06f), Rim[i] * 0.85f);

                    var o = col * (a / outA);   // shadow is black: premultiply the letter over it
                    cols[i] = new Color(o.r, o.g, o.b, outA);
                }

            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp, name = "Gore " + text };
            tex.SetPixels32(cols);
            tex.Apply(true, true);
            b.Tex = tex;
            b.TextTop = H - (baseY + maxY);
            b.TextBottom = H - (baseY + minY);
            return b;
        }

        // ------------------------------------------------------------------ decal textures

        static Texture2D _splat, _smear, _flick, _drop, _dot;

        /// <summary>Big blood splatter: a noisy central blob, radial spray dots and streaks.</summary>
        public static Texture2D Splatter => _splat != null ? _splat : _splat = MakeSplat(512, 256, 7, 1f);
        /// <summary>Small flick of blood (kill popups).</summary>
        public static Texture2D Flick => _flick != null ? _flick : _flick = MakeSplat(256, 128, 3, 1.5f);

        static Texture2D MakeSplat(int w, int h, int seed, float blobScale)
        {
            var rng = new System.Random(seed);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var A = new float[w * h];
            void Stamp(float cx, float cy, float rx, float ry, float ang)
            {
                float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang), rmax = Mathf.Max(rx, ry) + 2;
                for (int y = Mathf.Max(0, (int)(cy - rmax)); y < Mathf.Min(h, cy + rmax); y++)
                    for (int x = Mathf.Max(0, (int)(cx - rmax)); x < Mathf.Min(w, cx + rmax); x++)
                    {
                        float dx = x - cx, dy = y - cy;
                        float u = (dx * ca + dy * sa) / rx, v = (-dx * sa + dy * ca) / ry;
                        float d = Mathf.Sqrt(u * u + v * v);
                        float edge = 1f + (N(Mathf.Atan2(v, u) * 2f, d, seed) - 0.5f) * 0.5f;   // lumpy outline
                        float cov = Mathf.Clamp01((edge - d) * Mathf.Min(rx, ry) * 0.8f);
                        int i = y * w + x;
                        if (cov > A[i]) A[i] = cov;
                    }
            }
            float cxm = w * 0.5f, cym = h * 0.5f, unit = h * 0.5f;
            // Central blob from overlapping lumps.
            for (int i = 0; i < 10; i++) Stamp(cxm + R(-0.35f, 0.35f) * unit * blobScale * 1.6f, cym + R(-0.2f, 0.2f) * unit * blobScale, R(0.12f, 0.3f) * unit * blobScale, R(0.1f, 0.22f) * unit * blobScale, R(0, 6.28f));
            // Spray: dots flung outward, smaller the further they fly; some stretched into streaks.
            for (int i = 0; i < 160; i++)
            {
                float ang = R(0, Mathf.PI * 2), dist = unit * (0.25f + Mathf.Pow(R(0, 1), 1.8f) * 1.9f);
                float px = cxm + Mathf.Cos(ang) * dist * 1.8f, py = cym + Mathf.Sin(ang) * dist * 0.8f;
                float r = unit * R(0.006f, 0.04f) * (1.4f - dist / (unit * 2.2f));
                if (r < 0.8f) continue;
                bool streak = R(0, 1) < 0.25f;
                Stamp(px, py, streak ? r * 3.5f : r, r, streak ? Mathf.Atan2(Mathf.Sin(ang) * 0.8f, Mathf.Cos(ang) * 1.8f) : 0f);
            }
            return Tint(A, w, h, seed, 0.92f);
        }

        /// <summary>Brush-stroke smear for the highlighted menu row: thick start, dry-brush breakup toward the end.</summary>
        public static Texture2D Smear
        {
            get
            {
                if (_smear != null) return _smear;
                const int w = 512, h = 64;
                var A = new float[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float u = x / (float)w, v = y / (float)h;
                        float edgeT = 0.12f + 0.08f * N(u * 8f, 0, 21), edgeB = 0.88f - 0.08f * N(u * 8f, 5, 21);
                        float vert = Mathf.Clamp01((v - edgeT) * 18f) * Mathf.Clamp01((edgeB - v) * 18f);
                        float start = Mathf.Clamp01((u - 0.02f - 0.03f * N(0, v * 6f, 22)) * 25f);
                        float end = Mathf.Clamp01((0.97f - 0.06f * N(5, v * 6f, 22) - u) * 12f);
                        float bristle = N(u * 3f, v * 22f, 23);                     // streaks along the stroke
                        float dry = bristle > u * 0.75f - 0.05f ? 1f : 0.25f;        // breaks up toward the end
                        A[y * w + x] = vert * start * end * dry * (0.55f + 0.45f * bristle);
                    }
                return _smear = Tint(A, w, h, 24, 0.85f);
            }
        }

        /// <summary>Vertical blood column (stretched for growing drips); highlight down the left side.</summary>
        public static Texture2D Drop
        {
            get
            {
                if (_drop != null) return _drop;
                const int w = 16, h = 4;
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float u = (x + 0.5f) / w, a = Mathf.Clamp01((0.5f - Mathf.Abs(u - 0.5f)) * 8f);
                        float hl = Mathf.Clamp01(1f - Mathf.Abs(u - 0.32f) * 9f) * 0.5f;
                        t.SetPixel(x, y, new Color(0.45f + hl, 0.015f + hl * 0.5f, 0.015f + hl * 0.45f, a));
                    }
                t.Apply();
                return _drop = t;
            }
        }

        /// <summary>Round blood bead with a glint (drip tips, falling drops).</summary>
        public static Texture2D Dot
        {
            get
            {
                if (_dot != null) return _dot;
                const int n = 32;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n - 0.5f, dy = (y + 0.5f) / n - 0.5f;
                        float a = Mathf.Clamp01((0.5f - Mathf.Sqrt(dx * dx + dy * dy)) * n * 0.5f);
                        float g = Mathf.Clamp01(1f - Vector2.Distance(new Vector2(dx, dy), new Vector2(-0.15f, 0.15f)) * 7f);
                        t.SetPixel(x, y, new Color(0.5f + g * 0.5f, 0.02f + g * 0.45f, 0.02f + g * 0.4f, a));
                    }
                t.Apply();
                return _dot = t;
            }
        }

        /// <summary>Coverage → blood-coloured texture with dark/bright variation and a wet sheen.</summary>
        static Texture2D Tint(float[] A, int w, int h, int seed, float alpha)
        {
            var cols = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float a = A[y * w + x];
                    if (a <= 0.003f) { cols[y * w + x] = new Color32(0, 0, 0, 0); continue; }
                    float n = Fbm(x * 0.02f, y * 0.02f, seed, 3);
                    var c = Color.Lerp(new Color(0.24f, 0.01f, 0.01f), new Color(0.6f, 0.035f, 0.03f), n * 1.4f - 0.2f);
                    c += new Color(0.25f, 0.08f, 0.07f) * Mathf.Clamp01((N(x * 0.15f, y * 0.15f, seed + 1) - 0.75f) * 4f);   // wet glints
                    cols[y * w + x] = new Color(c.r, c.g, c.b, a * alpha);
                }
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            t.SetPixels32(cols);
            t.Apply(true, true);
            return t;
        }
    }
}
