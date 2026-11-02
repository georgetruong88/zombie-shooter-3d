using System.Collections.Generic;
using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// Bullet holes and blood decals: alpha-cutout quads stuck to surfaces, with procedurally
    /// generated textures. Each kind is capped (oldest removed first) so long fights stay cheap.
    /// </summary>
    public static class Decals
    {
        const int MaxHoles = 120, MaxBlood = 80;
        static readonly Queue<GameObject> HoleQueue = new Queue<GameObject>(), BloodQueue = new Queue<GameObject>();
        static Material _holeMat, _bloodMat;

        static Material HoleMat => _holeMat != null ? _holeMat : _holeMat = Make(HoleTexture(), new Color(0.9f, 0.9f, 0.9f), 0.2f);
        static Material BloodMat => _bloodMat != null ? _bloodMat : _bloodMat = Make(BloodTexture(), new Color(0.45f, 0.02f, 0.02f), 0.85f);

        /// <summary>Clones the cutout template (Resources/ZS_Decal, created by ProjectSetup) with a texture.</summary>
        static Material Make(Texture2D tex, Color color, float smoothness)
        {
            var template = Resources.Load<Material>("ZS_Decal");
            var m = template != null ? new Material(template) : new Material(Art.Mat(color));
            m.mainTexture = tex;
            m.color = color;
            m.SetFloat("_Glossiness", smoothness);
            m.SetFloat("_Cutoff", 0.5f);
            return m;
        }

        /// <summary>Bullet hole where a shot hit the environment.</summary>
        public static void BulletHole(Vector3 point, Vector3 normal, Transform parent = null)
            => Place(HoleQueue, MaxHoles, HoleMat, point, normal, Random.Range(0.07f, 0.1f), parent);

        /// <summary>Blood sprayed behind a hit zombie (on the wall/ground the bullet direction points at) and under it.</summary>
        public static void Blood(Vector3 point, Vector3 dir, float scale)
        {
            if (Physics.Raycast(point, dir, out var hit, 3f, ~0, QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<Zombie>() == null)
                Place(BloodQueue, MaxBlood, BloodMat, hit.point, hit.normal, Random.Range(0.4f, 0.8f), null);
            if (Random.value < 0.5f && Physics.Raycast(point, Vector3.down, out var floor, 3f, ~0, QueryTriggerInteraction.Ignore) && floor.collider.GetComponentInParent<Zombie>() == null)
                Place(BloodQueue, MaxBlood, BloodMat, floor.point + new Vector3(Random.Range(-0.3f, 0.3f), 0, Random.Range(-0.3f, 0.3f)), Vector3.up, Random.Range(0.3f, 0.6f) * scale, null);
        }

        /// <summary>Large pool of blood where a zombie died.</summary>
        public static void Pool(Vector3 feet, float scale)
            => Place(BloodQueue, MaxBlood, BloodMat, feet, Vector3.up, Random.Range(1.4f, 2f) * scale, null);

        static void Place(Queue<GameObject> queue, int max, Material mat, Vector3 point, Vector3 normal, float size, Transform parent)
        {
            GameObject go;
            if (queue.Count >= max) { go = queue.Dequeue(); if (go == null) go = NewQuad(mat); }
            else go = NewQuad(mat);
            if (parent == null && GameManager.I != null) parent = GameManager.I.WorldRoot;
            go.transform.SetParent(parent, true);
            // Quad's visible face is -Z, so look away from the normal; random spin hides repetition.
            go.transform.SetPositionAndRotation(point + normal * 0.006f + normal * Random.value * 0.002f,
                Quaternion.LookRotation(-normal) * Quaternion.Euler(0, 0, Random.Range(0f, 360f)));
            go.transform.localScale = Vector3.one * size;
            go.SetActive(true);
            queue.Enqueue(go);
        }

        static GameObject NewQuad(Material mat)
        {
            var go = Art.Prim(PrimitiveType.Quad, null, Vector3.zero, Vector3.one, mat, false, "Decal");
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = true;
            return go;
        }

        /// <summary>Called on restart: decals live in the world root, which is destroyed with it.</summary>
        public static void Clear() { HoleQueue.Clear(); BloodQueue.Clear(); }

        // ------------------------------------------------------------------ textures

        /// <summary>Dark punched hole with a scorched ring and short radial cracks.</summary>
        static Texture2D HoleTexture()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var rng = new System.Random(3);
            float[] crack = new float[24];
            for (int i = 0; i < crack.Length; i++) crack[i] = (float)rng.NextDouble();
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = (Mathf.Atan2(dy, dx) / (2f * Mathf.PI) + 0.5f) * crack.Length;
                    float c = crack[(int)ang % crack.Length];
                    float edge = 0.32f + 0.25f * c * c;                       // ragged outline
                    float a = r < edge ? 1f : 0f;
                    float shade = r < 0.16f ? 0.02f : Mathf.Lerp(0.12f, 0.45f, (r - 0.16f) / 0.4f);
                    tex.SetPixel(x, y, new Color(shade, shade * 0.95f, shade * 0.9f, a));
                }
            tex.Apply();
            return tex;
        }

        /// <summary>Irregular splat: noisy core plus scattered droplets.</summary>
        static Texture2D BloodTexture()
        {
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var rng = new System.Random(11);
            var drops = new List<Vector3>();
            for (int i = 0; i < 26; i++)
            {
                float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = 0.35f + (float)rng.NextDouble() * 0.6f;
                drops.Add(new Vector3(Mathf.Cos(a) * d, Mathf.Sin(a) * d, 0.03f + (float)rng.NextDouble() * 0.07f));
            }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float noise = Mathf.PerlinNoise(x * 0.09f, y * 0.09f) * 0.35f + Mathf.PerlinNoise(x * 0.31f + 50, y * 0.31f) * 0.12f;
                    float v = 0.45f + noise - r;
                    foreach (var dr in drops) v = Mathf.Max(v, dr.z - Vector2.Distance(new Vector2(dx, dy), dr));
                    float a = v > 0f ? 1f : 0f;
                    float dark = Mathf.Lerp(0.6f, 1f, Mathf.PerlinNoise(x * 0.2f + 9, y * 0.2f));
                    tex.SetPixel(x, y, new Color(dark, dark, dark, a));
                }
            tex.Apply();
            return tex;
        }
    }
}
