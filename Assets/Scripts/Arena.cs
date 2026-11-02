using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ZombieShooter
{
    /// <summary>
    /// Builds the night-time parking-lot arena: PBR asphalt ground and concrete perimeter walls,
    /// wrecked cars, an abandoned police cruiser with flashing lights, shipping containers, dumpsters,
    /// trash, tyre piles, chain-link barriers, burning barrels and sodium street lamps.
    /// Returns the zombie spawn points.
    /// </summary>
    public static class Arena
    {
        public const float Half = 40f;        // arena is 80 x 80 m
        const float ObstacleRadius = 31f;     // keep cover away from the spawn ring so zombies never rise inside a car
        public static readonly Color FogColor = new Color(0.045f, 0.05f, 0.065f);

        static readonly List<Light> Lamps = new List<Light>();
        static NavMeshDataInstance _nav;

        /// <summary>
        /// Bakes a NavMesh over the arena from its colliders (ground, walls, cars, containers, props) so zombies
        /// can path around cover instead of getting trapped in corners. Call after the props exist and before
        /// any dynamic colliders (player, zombies) are spawned.
        /// </summary>
        public static void BakeNavMesh()
        {
            if (_nav.valid) NavMesh.RemoveNavMeshData(_nav);
            var bounds = new Bounds(Vector3.zero, new Vector3(Half * 2f + 10f, 20f, Half * 2f + 10f));
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.45f;
            settings.agentHeight = 1.8f;
            settings.agentClimb = 0.4f;
            settings.agentSlope = 45f;
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            _nav = NavMesh.AddNavMeshData(data);
            Debug.Log($"[Arena] NavMesh baked from {sources.Count} sources, valid={_nav.valid}");
        }

        /// <summary>Street lamps stutter (dim/flash) for a few seconds, e.g. when the Butcher rises.</summary>
        public static void FlickerLamps(float seconds)
        {
            foreach (var l in Lamps)
                if (l != null) l.gameObject.AddComponent<LampStutter>().Duration = seconds * Random.Range(0.8f, 1.2f);
        }

        public static List<Vector3> Build(Transform root)
        {
            Lamps.Clear();
            // Deterministic layout every run, then restore randomness for gameplay.
            var oldState = Random.state;
            Random.InitState(1337);

            ApplyAtmosphere();
            BuildGround(root);
            BuildWalls(root);

            var placed = new List<Vector3> { Vector3.zero };  // keep the player start clear

            // Big cover first, then clutter.
            for (int i = 0; i < 3; i++) if (TryPlace(placed, 9f, out var p)) Models.Prop("Props/container", root, p, Random.Range(0, 4) * 90f + Random.Range(-8f, 8f), fit: 6.1f);
            if (TryPlace(placed, 8f, out var cop)) PoliceCar(root, cop, Random.Range(0f, 360f));
            for (int i = 0; i < 8; i++) if (TryPlace(placed, 6f, out var p)) Models.Prop("Props/broken_car", root, p, Random.Range(0f, 360f), fit: 4.7f);
            for (int i = 0; i < 4; i++) if (TryPlace(placed, 5f, out var p)) DumpsterCluster(root, p, Random.Range(0f, 360f));
            for (int i = 0; i < 9; i++) if (TryPlace(placed, 4f, out var p)) Models.Prop("Props/barrier_fence", root, p, Random.Range(0f, 180f), fit: 3.6f);
            for (int i = 0; i < 6; i++) if (TryPlace(placed, 3f, out var p)) Models.Prop("Props/tires", root, p, Random.Range(0f, 360f), fit: 1.6f);
            for (int i = 0; i < 6; i++) if (TryPlace(placed, 3f, out var p)) BurningBarrel(root, p);

            // Street lamps in a ring so the lot is evenly (dimly) lit.
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI * 2f / 6f + 0.3f;
                StreetLight(root, new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 20f, a);
            }

            // Moonlight.
            var moon = new GameObject("Moon").AddComponent<Light>();
            moon.transform.SetParent(root);
            moon.type = LightType.Directional;
            moon.color = new Color(0.55f, 0.65f, 0.95f);
            moon.intensity = 0.35f;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.85f;
            moon.transform.rotation = Quaternion.Euler(42f, -30f, 0f);

            // Spawn ring just inside the walls.
            var spawns = new List<Vector3>();
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI * 2f / 16f;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                float scale = (Half - 3f) / Mathf.Max(Mathf.Abs(dir.x), Mathf.Abs(dir.z));
                spawns.Add(dir * scale);
            }

            Random.state = oldState;
            return spawns;
        }

        /// <summary>Fog, ambient light and skybox. Also saved into the scene by the editor setup script so builds keep fog shaders.</summary>
        public static void ApplyAtmosphere()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.034f;
            RenderSettings.fogColor = FogColor;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.09f, 0.11f, 0.17f);
            RenderSettings.ambientEquatorColor = new Color(0.06f, 0.065f, 0.08f);
            RenderSettings.ambientGroundColor = new Color(0.03f, 0.03f, 0.035f);
            RenderSettings.skybox = null;
        }

        /// <summary>Rejection-sample a free spot inside the obstacle radius.</summary>
        static bool TryPlace(List<Vector3> placed, float minDist, out Vector3 pos)
        {
            for (int attempt = 0; attempt < 60; attempt++)
            {
                var c = Random.insideUnitCircle * ObstacleRadius;
                pos = new Vector3(c.x, 0, c.y);
                if (pos.magnitude < 7f) continue;  // open space around spawn
                bool ok = true;
                foreach (var q in placed) if ((q - pos).sqrMagnitude < minDist * minDist) { ok = false; break; }
                if (!ok) continue;
                placed.Add(pos);
                return true;
            }
            pos = Vector3.zero;
            return false;
        }

        /// <summary>PBR material from Resources (created by ProjectSetup), with a tiling override; falls back to flat colour.</summary>
        static Material Pbr(string name, Vector2 tiling, Color fallback)
        {
            var template = Resources.Load<Material>(name);
            if (template == null) return Art.Mat(fallback, 0.2f);
            var m = new Material(template);
            m.mainTextureScale = tiling;
            return m;
        }

        static void BuildGround(Transform root)
        {
            float size = Half * 2f + 10f;
            var asphalt = Pbr("ZS_Asphalt", new Vector2(size / 3.5f, size / 3.5f), new Color(0.15f, 0.16f, 0.17f));
            Art.Box(root, new Vector3(0, -0.5f, 0), new Vector3(size, 1f, size), asphalt, true, "Ground");

            // Faded parking bay lines.
            var paint = Art.Mat(new Color(0.42f, 0.4f, 0.3f), 0.15f);
            for (int row = -1; row <= 1; row += 2)
                for (int i = -6; i <= 6; i++)
                {
                    var line = Art.Box(root, new Vector3(i * 5f, 0.004f, row * 14f), new Vector3(0.14f, 0.004f, 5f), paint);
                    line.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
        }

        static void BuildWalls(Transform root)
        {
            float h = 4.5f, len = Half * 2f + 1f;
            var concrete = Pbr("ZS_Concrete", new Vector2(len / 3f, h / 3f), new Color(0.25f, 0.24f, 0.23f));
            var defs = new[]
            {
                (new Vector3(0, h / 2, Half), new Vector3(len, h, 1f)),
                (new Vector3(0, h / 2, -Half), new Vector3(len, h, 1f)),
                (new Vector3(Half, h / 2, 0), new Vector3(1f, h, len)),
                (new Vector3(-Half, h / 2, 0), new Vector3(1f, h, len)),
            };
            foreach (var (pos, scale) in defs) Art.Box(root, pos, scale, concrete, true, "Wall");
        }

        /// <summary>Dumpster with trash bags piled around it.</summary>
        static void DumpsterCluster(Transform root, Vector3 pos, float yaw)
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

        /// <summary>Abandoned cruiser with red/blue lights strobing on the roof.</summary>
        static void PoliceCar(Transform root, Vector3 pos, float yaw)
        {
            var car = Models.Prop("Props/police_car", root, pos, yaw, fit: 4.7f);
            var b = Models.RendererBounds(car.transform);
            var red = MakeLight(car.transform, b.center + Vector3.up * (b.extents.y + 0.3f) + car.transform.right * 0.4f, new Color(1f, 0.1f, 0.08f), 9f, 0f);
            var blue = MakeLight(car.transform, b.center + Vector3.up * (b.extents.y + 0.3f) - car.transform.right * 0.4f, new Color(0.15f, 0.3f, 1f), 9f, 0f);
            var s = car.AddComponent<Strobe>();
            s.A = red; s.B = blue;
        }

        /// <summary>Hazard drum with a fire inside: glowing embers, flickering orange light.</summary>
        static void BurningBarrel(Transform root, Vector3 pos)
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

        static void StreetLight(Transform root, Vector3 pos, float angle)
        {
            // Face the lamp arm toward the centre of the lot.
            float yaw = Mathf.Atan2(-pos.x, -pos.z) * Mathf.Rad2Deg;
            var pole = Models.Prop("Props/street_light", root, pos, yaw, fit: 6.2f, fitHeight: true);
            var b = Models.RendererBounds(pole.transform);
            // The lamp head is the far end of the arm from the pole.
            var toArm = new Vector3(b.center.x - pos.x, 0, b.center.z - pos.z);
            var lampPos = pos + toArm * 2f + Vector3.up * (b.max.y - 0.35f);
            var l = MakeLight(root, lampPos, new Color(1f, 0.72f, 0.42f), 19f, 3.2f);
            l.shadows = LightShadows.None;
            Lamps.Add(l);
        }

        static Light MakeLight(Transform parent, Vector3 pos, Color color, float range, float intensity)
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

    /// <summary>Alternating red/blue police strobe.</summary>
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
