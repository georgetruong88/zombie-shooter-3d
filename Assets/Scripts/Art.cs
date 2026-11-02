using System.Collections.Generic;
using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// Material and primitive helpers. The whole game is built from Unity primitives at runtime,
    /// so there are no imported meshes, textures or prefabs to keep in sync.
    /// </summary>
    public static class Art
    {
        // Template materials live in Assets/Resources (created by Editor/ProjectSetup). Shipping them as assets is
        // what makes Unity include the Standard / Sprites shaders (and the emission variant) in player builds;
        // materials created purely at runtime would render magenta.
        static Material _lit, _litEmissive, _unlit;
        static readonly Dictionary<string, Material> Cache = new Dictionary<string, Material>();

        /// <summary>Loads a template from Resources, falling back to the primitive default material (fine in the editor).</summary>
        static Material Template(ref Material slot, string resource)
        {
            if (slot != null) return slot;
            slot = Resources.Load<Material>(resource);
            if (slot == null)
            {
                var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slot = tmp.GetComponent<Renderer>().sharedMaterial;
                Object.DestroyImmediate(tmp);
            }
            return slot;
        }

        /// <summary>Cached lit material of a given color. emission &gt; 0 makes it glow (lamps, eyes, fire).</summary>
        public static Material Mat(Color color, float smoothness = 0.1f, float emission = 0f)
        {
            string key = ColorUtility.ToHtmlStringRGBA(color) + "|" + smoothness.ToString("0.00") + "|" + emission.ToString("0.00");
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;

            var template = emission > 0f ? Template(ref _litEmissive, "ZS_LitEmissive") : Template(ref _lit, "ZS_Lit");
            var m = new Material(template) { color = color, name = "Mat_" + key };
            m.SetFloat("_Glossiness", smoothness);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * emission);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            Cache[key] = m;
            return m;
        }

        /// <summary>Unlit material for line renderers (bullet tracers). Falls back to a glowing lit material.</summary>
        public static Material Unlit
        {
            get
            {
                if (_unlit == null)
                {
                    _unlit = Resources.Load<Material>("ZS_Tracer");
                    if (_unlit == null)
                    {
                        var shader = Shader.Find("Sprites/Default");
                        _unlit = shader != null ? new Material(shader) : Mat(Color.yellow, 0f, 2f);
                    }
                }
                return _unlit;
            }
        }

        /// <summary>
        /// Creates a primitive under <paramref name="parent"/> in local space.
        /// Colliders are removed unless <paramref name="collider"/> is true (most parts are purely visual).
        /// </summary>
        public static GameObject Prim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale,
                                      Material mat, bool collider = false, string name = null)
        {
            var go = GameObject.CreatePrimitive(type);
            if (name != null) go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        /// <summary>Shorthand for a box primitive.</summary>
        public static GameObject Box(Transform parent, Vector3 localPos, Vector3 localScale, Material mat,
                                     bool collider = false, string name = null)
            => Prim(PrimitiveType.Cube, parent, localPos, localScale, mat, collider, name);

        /// <summary>Empty transform used as a rotation pivot (shoulders, hips, gun root).</summary>
        public static Transform Pivot(Transform parent, Vector3 localPos, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }
    }

    /// <summary>
    /// Tiny physics-free particle: flies, falls, shrinks and dies. Used for blood, sparks and dirt
    /// (avoids needing particle-system materials).
    /// </summary>
    public class Debris : MonoBehaviour
    {
        public Vector3 Velocity;
        public float Life = 0.6f;
        float _t;
        Vector3 _startScale;

        void Start() => _startScale = transform.localScale;

        void Update()
        {
            float dt = Time.deltaTime;
            Velocity += Physics.gravity * dt;
            transform.position += Velocity * dt;
            _t += dt;
            transform.localScale = _startScale * Mathf.Max(0f, 1f - _t / Life);
            if (_t >= Life) Destroy(gameObject);
        }

        /// <summary>Spawns <paramref name="count"/> small cubes spraying around <paramref name="normal"/>.</summary>
        public static void Burst(Vector3 pos, Vector3 normal, Material mat, int count, float speed, float size, Transform parent = null)
        {
            for (int i = 0; i < count; i++)
            {
                var go = Art.Box(parent, Vector3.zero, Vector3.one * size * Random.Range(0.6f, 1.4f), mat);
                go.transform.position = pos;
                go.transform.rotation = Random.rotation;
                var d = go.AddComponent<Debris>();
                d.Velocity = (normal + Random.insideUnitSphere * 0.9f).normalized * speed * Random.Range(0.5f, 1.2f);
                d.Life = Random.Range(0.35f, 0.7f);
            }
        }
    }

    /// <summary>Flickering light for burning barrels.</summary>
    public class Flicker : MonoBehaviour
    {
        Light _light;
        float _base, _seed;

        void Awake()
        {
            _light = GetComponent<Light>();
            _base = _light.intensity;
            _seed = Random.value * 100f;
        }

        void Update() => _light.intensity = _base * (0.7f + 0.6f * Mathf.PerlinNoise(_seed, Time.time * 7f));
    }

    /// <summary>Destroys a GameObject after a delay; used by short-lived effects such as tracers.</summary>
    public class AutoDestroy : MonoBehaviour
    {
        public float Delay = 0.05f;
        void Update() { Delay -= Time.deltaTime; if (Delay <= 0f) Destroy(gameObject); }
    }
}
