using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ZombieShooter
{
    /// <summary>
    /// Builds a level (see <see cref="Levels"/>): atmosphere (fog, ambient, moon/sun), ground and perimeter walls,
    /// then the level's own layout, which uses the prop toolkit below (wrecked cars, police cruiser with strobes,
    /// containers, dumpsters, burning barrels, sodium lamps, building facades, crates, scaffolding...).
    /// Also bakes the NavMesh the zombies path on.
    /// </summary>
    public static class Arena
    {
        public static Color FogColor { get; private set; } = new Color(0.045f, 0.05f, 0.065f);
        public static LevelDef Current { get; private set; }

        static readonly List<Light> Lamps = new List<Light>();
        static NavMeshDataInstance _nav;
        static Bounds _area = new Bounds(Vector3.zero, new Vector3(90f, 20f, 90f));

        public class Built
        {
            public List<Vector3> Spawns;
            public Vector3 PlayerStart;
        }

        public static Built Build(Transform root, LevelDef lvl)
        {
            Lamps.Clear();
            Current = lvl;
            // Deterministic layout per level, then restore randomness for gameplay.
            var oldState = Random.state;
            Random.InitState(lvl.Seed);

            ApplyAtmosphere(lvl);
            _area = new Bounds(Vector3.zero, new Vector3(lvl.HalfX * 2f + 10f, 20f, lvl.HalfZ * 2f + 10f));
            var ctx = new LevelContext(root, lvl);
            Ground(root, lvl.HalfX + 5f, lvl.HalfZ + 5f, lvl.GroundMaterial, lvl.GroundTint);
            if (lvl.WallHeight > 0f) Walls(root, lvl.HalfX, lvl.HalfZ, lvl.WallHeight);
            lvl.Layout(ctx);
            SkyLight(root, lvl);
            if (ctx.Spawns.Count == 0) ctx.PerimeterSpawns(16, 3f);

            Random.state = oldState;
            return new Built { Spawns = ctx.Spawns, PlayerStart = ctx.PlayerStart };
        }

        /// <summary>Editor scene setup: the first level's atmosphere (keeps fog shader variants in builds).</summary>
        public static void ApplyAtmosphere() => ApplyAtmosphere(Levels.All[0]);

        public static void ApplyAtmosphere(LevelDef l)
        {
            FogColor = l.FogColor;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = l.FogDensity;
            RenderSettings.fogColor = l.FogColor;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = l.AmbientSky;
            RenderSettings.ambientEquatorColor = l.AmbientEquator;
            RenderSettings.ambientGroundColor = l.AmbientGround;
            RenderSettings.skybox = null;
        }

        /// <summary>Moonlight (or a low dawn sun) with soft shadows.</summary>
        static void SkyLight(Transform root, LevelDef l)
        {
            var sky = new GameObject("Sky Light").AddComponent<Light>();
            sky.transform.SetParent(root);
            sky.type = LightType.Directional;
            sky.color = l.SkyColor;
            sky.intensity = l.SkyIntensity;
            sky.shadows = LightShadows.Soft;
            sky.shadowStrength = 0.85f;
            sky.transform.rotation = Quaternion.Euler(l.SkyEuler);
        }

        /// <summary>
        /// Bakes a NavMesh over the level from its colliders so zombies path around cover instead of getting
        /// trapped in corners. Call after the props exist and before any dynamic colliders are spawned.
        /// </summary>
        public static void BakeNavMesh()
        {
            if (_nav.valid) NavMesh.RemoveNavMeshData(_nav);
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(_area, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.45f;
            settings.agentHeight = 1.8f;
            settings.agentClimb = 0.4f;
            settings.agentSlope = 45f;
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, _area, Vector3.zero, Quaternion.identity);
            _nav = NavMesh.AddNavMeshData(data);
            Debug.Log($"[Arena] {Current?.Name}: NavMesh baked from {sources.Count} sources, valid={_nav.valid}");
        }

        /// <summary>Street lamps stutter (dim/flash) for a few seconds, e.g. when the Butcher rises.</summary>
        public static void FlickerLamps(float seconds)
        {
            foreach (var l in Lamps)
                if (l != null) l.gameObject.AddComponent<LampStutter>().Duration = seconds * Random.Range(0.8f, 1.2f);
        }

        // ------------------------------------------------------------------ materials

        /// <summary>PBR material from Resources (created by ProjectSetup), tiled and tinted; falls back to flat colour.</summary>
        public static Material Pbr(string name, Vector2 tiling, Color fallback, Color? tint = null)
        {
            var template = Resources.Load<Material>(name);
            if (template == null) return Art.Mat(fallback, 0.2f);
            var m = new Material(template) { mainTextureScale = tiling };
            if (tint.HasValue) m.color = tint.Value;
            return m;
        }

        // ------------------------------------------------------------------ structure

        public static void Ground(Transform root, float halfX, float halfZ, string material, Color tint)
        {
            var mat = Pbr(material, new Vector2(halfX * 2f / 3.5f, halfZ * 2f / 3.5f), new Color(0.15f, 0.16f, 0.17f), tint);
            Art.Box(root, new Vector3(0, -0.5f, 0), new Vector3(halfX * 2f, 1f, halfZ * 2f), mat, true, "Ground");
        }

        public static void Walls(Transform root, float halfX, float halfZ, float h)
        {
            var concrete = Pbr("ZS_Concrete", new Vector2(Mathf.Max(halfX, halfZ) * 2f / 3f, h / 3f), new Color(0.25f, 0.24f, 0.23f));
            Wall(root, new Vector3(0, h / 2, halfZ), new Vector3(halfX * 2f + 1f, h, 1f), concrete);
            Wall(root, new Vector3(0, h / 2, -halfZ), new Vector3(halfX * 2f + 1f, h, 1f), concrete);
            Wall(root, new Vector3(halfX, h / 2, 0), new Vector3(1f, h, halfZ * 2f + 1f), concrete);
            Wall(root, new Vector3(-halfX, h / 2, 0), new Vector3(1f, h, halfZ * 2f + 1f), concrete);
        }

        public static GameObject Wall(Transform root, Vector3 center, Vector3 size, Material mat = null)
            => Art.Box(root, center, size, mat ?? Pbr("ZS_Concrete", new Vector2(Mathf.Max(size.x, size.z) / 3f, size.y / 3f), new Color(0.25f, 0.24f, 0.23f)), true, "Wall");

        /// <summary>Faded painted lines on the ground (parking bays, road markings).</summary>
        public static void PaintLine(Transform root, Vector3 center, Vector3 size, Color? color = null)
        {
            var line = Art.Box(root, center + Vector3.up * 0.004f, new Vector3(size.x, 0.004f, size.z), Art.Mat(color ?? new Color(0.42f, 0.4f, 0.3f), 0.15f));
            line.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>
        /// Building front: a concrete block with a grid of windows, a few lit warm/cold (someone left the lights on),
        /// the rest dark glass. Solid, so it bounds the playable street.
        /// </summary>
        public static void Facade(Transform root, Vector3 center, Vector3 size, float litChance = 0.18f, Color? lit = null)
        {
            var b = Wall(root, center + Vector3.up * (size.y / 2f), size);
            b.name = "Building";
            var dark = Art.Mat(new Color(0.05f, 0.06f, 0.07f), 0.9f);
            var glow = Art.Mat(lit ?? new Color(1f, 0.78f, 0.45f), 0.5f, 1.8f);
            bool alongX = size.x >= size.z;
            float len = alongX ? size.x : size.z;
            // Windows on the face that points toward the centre of the level.
            var toCentre = -new Vector3(alongX ? 0 : Mathf.Sign(center.x), 0, alongX ? Mathf.Sign(center.z) : 0);
            float depth = (alongX ? size.z : size.x) / 2f + 0.03f;
            for (float u = -len / 2f + 2f; u <= len / 2f - 2f; u += 3f)
                for (float y = 3.5f; y < size.y - 1f; y += 3.2f)
                {
                    var pos = center + toCentre * depth + (alongX ? new Vector3(u, y, 0) : new Vector3(0, y, u));
                    var win = Art.Box(root, pos, alongX ? new Vector3(1.4f, 1.6f, 0.05f) : new Vector3(0.05f, 1.6f, 1.4f), Random.value < litChance ? glow : dark);
                    win.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
        }

        // ------------------------------------------------------------------ props

        public static void Car(Transform root, Vector3 pos, float yaw) => Models.Prop("Props/broken_car", root, pos, yaw, fit: 4.7f);
        public static void Container(Transform root, Vector3 pos, float yaw) => Models.Prop("Props/container", root, pos, yaw, fit: 6.1f);
        public static void Barrier(Transform root, Vector3 pos, float yaw) => Models.Prop("Props/barrier_fence", root, pos, yaw, fit: 3.6f);
        public static void Tires(Transform root, Vector3 pos) => Models.Prop("Props/tires", root, pos, Random.Range(0f, 360f), fit: 1.6f);

        /// <summary>Dumpster with trash bags piled around it.</summary>
        public static void DumpsterCluster(Transform root, Vector3 pos, float yaw)
        {
            Models.Prop("Props/dumpster", root, pos, yaw, fit: 2.2f);
            var rot = Quaternion.Euler(0, yaw, 0);
            int bags = Random.Range(1, 4);
            for (int i = 0; i < bags; i++)
            {
                var off = rot * new Vector3(Random.Range(-1.4f, 1.4f), 0, Random.Range(1.1f, 1.7f) * (Random.value < 0.5f ? 1 : -1));
                Models.Prop("Props/trash_bags", root, pos + off, Random.Range(0f, 360f), fit: Random.Range(0.8f, 1.1f), collider: false);
            }
        }

        /// <summary>Abandoned cruiser (or ambulance: blue only) with lights strobing on the roof.</summary>
        public static void PoliceCar(Transform root, Vector3 pos, float yaw, bool ambulance = false)
        {
            var car = Models.Prop("Props/police_car", root, pos, yaw, fit: 4.7f);
            if (ambulance)
            {
                var mpb = new MaterialPropertyBlock();
                foreach (var r in car.GetComponentsInChildren<Renderer>())
                {
                    r.GetPropertyBlock(mpb);
                    mpb.SetColor("baseColorFactor", new Color(1.3f, 1.3f, 1.25f));
                    r.SetPropertyBlock(mpb);
                }
            }
            var b = Models.RendererBounds(car.transform);
            var a = MakeLight(car.transform, b.center + Vector3.up * (b.extents.y + 0.3f) + car.transform.right * 0.4f, ambulance ? new Color(0.2f, 0.35f, 1f) : new Color(1f, 0.1f, 0.08f), 9f, 0f);
            var c = MakeLight(car.transform, b.center + Vector3.up * (b.extents.y + 0.3f) - car.transform.right * 0.4f, new Color(0.15f, 0.3f, 1f), 9f, 0f);
            var s = car.AddComponent<Strobe>();
            s.A = a; s.B = c;
        }

        /// <summary>Hazard drum with a fire inside: glowing embers, flickering orange light.</summary>
        public static void BurningBarrel(Transform root, Vector3 pos)
        {
            var barrel = Models.Prop("Props/hazard_barrel", root, pos, Random.Range(0f, 360f), fit: 0.95f, fitHeight: true);
            var fire = Art.Mat(new Color(1f, 0.42f, 0.08f), 0f, 4f);
            for (int i = 0; i < 4; i++)
            {
                var f = Art.Prim(PrimitiveType.Sphere, barrel.transform,
                                 new Vector3(Random.Range(-0.12f, 0.12f), 0.98f + i * 0.1f, Random.Range(-0.12f, 0.12f)),
                                 Vector3.one * (0.42f - i * 0.09f), fire);
                f.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                f.AddComponent<FireLick>();
            }
            var l = MakeLight(root, pos + Vector3.up * 1.6f, new Color(1f, 0.5f, 0.2f), 11f, 2.4f);
            l.gameObject.AddComponent<Flicker>();
        }

        /// <summary>Street lamp whose arm points at <paramref name="facing"/>; lamp colour/flicker come from the level.</summary>
        public static void StreetLight(Transform root, Vector3 pos, Vector3 facing)
        {
            var lvl = Current;
            float yaw = Mathf.Atan2(facing.x - pos.x, facing.z - pos.z) * Mathf.Rad2Deg;
            var pole = Models.Prop("Props/street_light", root, pos, yaw, fit: 6.2f, fitHeight: true);
            var b = Models.RendererBounds(pole.transform);
            // The lamp head is the far end of the arm from the pole.
            var toArm = new Vector3(b.center.x - pos.x, 0, b.center.z - pos.z);
            var lampPos = pos + toArm * 2f + Vector3.up * (b.max.y - 0.35f);
            if (lvl.LampIntensity <= 0f) return;   // daytime: lamps off
            var l = MakeLight(root, lampPos, lvl.LampColor, 19f, lvl.LampIntensity);
            l.shadows = LightShadows.None;
            if (lvl.LampsFlicker) l.gameObject.AddComponent<FaultyLamp>();
            Lamps.Add(l);
        }

        /// <summary>Stack of wooden crates (construction site).</summary>
        public static void Crates(Transform root, Vector3 pos)
        {
            var wood = Art.Mat(new Color(0.42f, 0.3f, 0.17f), 0.05f);
            var dark = Art.Mat(new Color(0.3f, 0.21f, 0.11f), 0.05f);
            int n = Random.Range(1, 4);
            float top = 0f;
            for (int i = 0; i < n; i++)
            {
                float s = Random.Range(1.0f, 1.3f) * (i == 0 ? 1f : 0.85f);
                var off = i == 0 ? Vector3.zero : new Vector3(Random.Range(-0.15f, 0.15f), 0, Random.Range(-0.15f, 0.15f));
                var c = Art.Box(root, pos + off + Vector3.up * (top + s / 2f), Vector3.one * s, i % 2 == 0 ? wood : dark, true, "Crate");
                c.transform.rotation = Quaternion.Euler(0, Random.Range(0f, 90f), 0);
                top += s;
            }
        }

        /// <summary>Scaffolding bay: steel uprights, two decks and rails. Decks are solid, the frame is see-through.</summary>
        public static void Scaffold(Transform root, Vector3 pos, float yaw)
        {
            var steel = Art.Mat(new Color(0.55f, 0.5f, 0.35f), 0.5f);
            var plank = Art.Mat(new Color(0.45f, 0.36f, 0.22f), 0.1f);
            var t = new GameObject("Scaffold").transform;
            t.SetParent(root);
            t.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            foreach (float x in new[] { -2f, 2f })
                foreach (float z in new[] { -0.8f, 0.8f })
                    Art.Box(t, new Vector3(x, 3f, z), new Vector3(0.08f, 6f, 0.08f), steel, true);
            foreach (float y in new[] { 2f, 4f })
            {
                Art.Box(t, new Vector3(0, y, 0), new Vector3(4.2f, 0.08f, 1.8f), plank, true);
                Art.Box(t, new Vector3(0, y + 1f, 0.85f), new Vector3(4.2f, 0.05f, 0.05f), steel);
            }
            Art.Box(t, new Vector3(0, 1.2f, 0.85f), new Vector3(4.2f, 0.05f, 0.05f), steel);
        }

        public static Light MakeLight(Transform parent, Vector3 pos, Color color, float range, float intensity)
        {
            var l = new GameObject("Light").AddComponent<Light>();
            l.transform.SetParent(parent, true);
            l.transform.position = pos;
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            return l;
        }
    }

    /// <summary>
    /// Layout helper handed to each level: rejection-sampled free spots inside the level rectangle
    /// (away from the player start and spawn points), the spawn list and the player start.
    /// </summary>
    public class LevelContext
    {
        public readonly Transform Root;
        public readonly LevelDef Level;
        public readonly List<Vector3> Spawns = new List<Vector3>();
        public readonly List<Vector3> Placed = new List<Vector3>();
        public Vector3 PlayerStart = Vector3.zero;

        public LevelContext(Transform root, LevelDef level) { Root = root; Level = level; }

        /// <summary>Random free spot at least <paramref name="minDist"/> from other props, <paramref name="margin"/> inside the walls.</summary>
        public bool TryPlace(float minDist, out Vector3 pos, float margin = 8f, float clearStart = 7f)
        {
            for (int attempt = 0; attempt < 80; attempt++)
            {
                pos = new Vector3(Random.Range(-Level.HalfX + margin, Level.HalfX - margin), 0, Random.Range(-Level.HalfZ + margin, Level.HalfZ - margin));
                if ((pos - PlayerStart).sqrMagnitude < clearStart * clearStart) continue;
                bool ok = true;
                foreach (var q in Placed) if ((q - pos).sqrMagnitude < minDist * minDist) { ok = false; break; }
                foreach (var s in Spawns) if ((s - pos).sqrMagnitude < 5f * 5f) { ok = false; break; }
                if (!ok) continue;
                Placed.Add(pos);
                return true;
            }
            pos = Vector3.zero;
            return false;
        }

        /// <summary>Mark a hand-placed prop so random placement keeps clear of it.</summary>
        public void Reserve(Vector3 pos) => Placed.Add(pos);

        /// <summary><paramref name="count"/> spawn points evenly around the rectangle, <paramref name="inset"/> inside the walls.</summary>
        public void PerimeterSpawns(int count, float inset)
        {
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float sx = (Level.HalfX - inset) / Mathf.Max(0.001f, Mathf.Abs(dir.x));
                float sz = (Level.HalfZ - inset) / Mathf.Max(0.001f, Mathf.Abs(dir.z));
                Spawns.Add(dir * Mathf.Min(sx, sz));
            }
        }
    }

    /// <summary>Temporary electrical stutter on a lamp; restores the original intensity and removes itself.</summary>
    public class LampStutter : MonoBehaviour
    {
        public float Duration = 3f;
        Light _l;
        float _base, _t;
        void Start() { _l = GetComponent<Light>(); _base = _l.intensity; }
        void Update()
        {
            _t += Time.deltaTime;
            if (_t >= Duration) { _l.intensity = _base; Destroy(this); return; }
            // Mostly dark with random bright pops, like a failing sodium lamp.
            _l.intensity = Random.value < 0.18f ? _base * Random.Range(0.8f, 1.4f) : _base * Random.Range(0f, 0.12f);
        }
    }

    /// <summary>Permanently failing lamp (hospital yard): steady most of the time, with random dropouts and buzzing flickers.</summary>
    public class FaultyLamp : MonoBehaviour
    {
        Light _l;
        float _base, _next, _until;
        void Start() { _l = GetComponent<Light>(); _base = _l.intensity; _next = Time.time + Random.Range(1f, 6f); }
        void Update()
        {
            if (Time.time >= _next) { _until = Time.time + Random.Range(0.2f, 1.2f); _next = _until + Random.Range(2f, 9f); }
            _l.intensity = Time.time < _until ? (Random.value < 0.5f ? 0f : _base * Random.Range(0.3f, 1.1f)) : _base;
        }
    }

    /// <summary>Alternating two-colour strobe (police red/blue, ambulance blue/blue).</summary>
    public class Strobe : MonoBehaviour
    {
        public Light A, B;
        void Update()
        {
            float t = Time.time * 2.2f;
            bool phase = Mathf.Repeat(t, 1f) < 0.5f;
            // Double-flash pattern: two quick pulses per phase.
            float pulse = Mathf.Repeat(t * 4f, 1f) < 0.55f ? 1f : 0.05f;
            if (A != null) A.intensity = phase ? 4.5f * pulse : 0f;
            if (B != null) B.intensity = phase ? 0f : 4.5f * pulse;
        }
    }

    /// <summary>Makes fire blobs wobble and pulse so barrel fires feel alive.</summary>
    public class FireLick : MonoBehaviour
    {
        Vector3 _base, _basePos;
        float _seed;
        void Start() { _base = transform.localScale; _basePos = transform.localPosition; _seed = Random.value * 50f; }
        void Update()
        {
            float t = Time.time * 5f + _seed;
            transform.localScale = _base * (0.75f + 0.45f * Mathf.PerlinNoise(t, _seed));
            transform.localPosition = _basePos + new Vector3(Mathf.PerlinNoise(t, 1) - 0.5f, Mathf.PerlinNoise(t, 2) * 0.6f, Mathf.PerlinNoise(t, 3) - 0.5f) * 0.12f;
        }
    }
}
