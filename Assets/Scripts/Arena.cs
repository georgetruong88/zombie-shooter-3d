using System.Collections.Generic;
using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// Builds the night-time parking-lot arena: ground, perimeter walls, wrecked cars, crates,
    /// concrete barriers, street lights and burning barrels. Returns the zombie spawn points.
    /// </summary>
    public static class Arena
    {
        public const float Half = 40f;        // arena is 80 x 80 m
        const float ObstacleRadius = 31f;     // keep cover away from the spawn ring so zombies never rise inside a car
        public static readonly Color FogColor = new Color(0.07f, 0.08f, 0.11f);

        public static List<Vector3> Build(Transform root)
        {
            // Deterministic layout every run, then restore randomness for gameplay.
            var oldState = Random.state;
            Random.InitState(1337);

            ApplyAtmosphere();
            BuildGround(root);
            BuildWalls(root);

            var placed = new List<Vector3> { Vector3.zero };  // keep the player start clear
            for (int i = 0; i < 9; i++) if (TryPlace(placed, 6f, out var p)) Car(root, p, Random.Range(0f, 360f));
            for (int i = 0; i < 14; i++) if (TryPlace(placed, 3.5f, out var p)) CrateStack(root, p);
            for (int i = 0; i < 10; i++) if (TryPlace(placed, 3.5f, out var p)) Barrier(root, p, Random.Range(0f, 180f));
            for (int i = 0; i < 6; i++) if (TryPlace(placed, 3f, out var p)) Barrel(root, p);

            // Street lights in a fixed ring so the arena is evenly (dimly) lit.
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI * 2f / 6f + 0.3f;
                StreetLight(root, new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 20f);
            }

            // Moonlight.
            var moon = new GameObject("Moon").AddComponent<Light>();
            moon.transform.SetParent(root);
            moon.type = LightType.Directional;
            moon.color = new Color(0.55f, 0.63f, 0.9f);
            moon.intensity = 0.45f;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.75f;
            moon.transform.rotation = Quaternion.Euler(38f, -30f, 0f);

            // Spawn ring just inside the walls.
            var spawns = new List<Vector3>();
            for (int i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI * 2f / 16f;
                var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                // project onto the square so points hug the walls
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
            RenderSettings.fogDensity = 0.032f;
            RenderSettings.fogColor = FogColor;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.13f, 0.15f, 0.21f);
            RenderSettings.skybox = null;
        }

        /// <summary>Rejection-sample a free spot inside the obstacle radius.</summary>
        static bool TryPlace(List<Vector3> placed, float minDist, out Vector3 pos)
        {
            for (int attempt = 0; attempt < 40; attempt++)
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

        static void BuildGround(Transform root)
        {
            float size = Half * 2f + 10f;
            Art.Box(root, new Vector3(0, -0.5f, 0), new Vector3(size, 1f, size), Art.Mat(new Color(0.15f, 0.16f, 0.17f), 0.25f), true, "Ground");

            // Faded parking bay lines.
            var paint = Art.Mat(new Color(0.55f, 0.52f, 0.35f), 0.1f);
            for (int row = -1; row <= 1; row += 2)
                for (int i = -6; i <= 6; i++)
                    Art.Box(root, new Vector3(i * 5f, 0.005f, row * 14f), new Vector3(0.15f, 0.01f, 5f), paint);

            // Dark asphalt patches for visual variety.
            var patch = Art.Mat(new Color(0.1f, 0.1f, 0.11f), 0.4f);
            for (int i = 0; i < 18; i++)
            {
                var c = Random.insideUnitCircle * (Half - 4f);
                var g = Art.Prim(PrimitiveType.Cylinder, root, new Vector3(c.x, 0.004f, c.y),
                                 new Vector3(Random.Range(2f, 6f), 0.002f, Random.Range(2f, 6f)), patch);
                g.transform.rotation = Quaternion.Euler(0, Random.Range(0f, 360f), 0);
            }
        }

        static void BuildWalls(Transform root)
        {
            var wall = Art.Mat(new Color(0.25f, 0.24f, 0.23f), 0.05f);
            var trim = Art.Mat(new Color(0.4f, 0.12f, 0.1f), 0.1f);
            float h = 4.5f, len = Half * 2f + 1f;
            var defs = new[]
            {
                (new Vector3(0, h / 2, Half), new Vector3(len, h, 1f)),
                (new Vector3(0, h / 2, -Half), new Vector3(len, h, 1f)),
                (new Vector3(Half, h / 2, 0), new Vector3(1f, h, len)),
                (new Vector3(-Half, h / 2, 0), new Vector3(1f, h, len)),
            };
            foreach (var (pos, scale) in defs)
            {
                Art.Box(root, pos, scale, wall, true, "Wall");
                Art.Box(root, pos + Vector3.up * (h / 2f - 0.2f), scale + new Vector3(0.1f, -h + 0.4f, 0.1f), trim);
            }
        }

        /// <summary>Wrecked car: body + cabin (both solid), wheels, dead headlights.</summary>
        static void Car(Transform root, Vector3 pos, float yaw)
        {
            var car = new GameObject("Car").transform;
            car.SetParent(root);
            car.position = pos;
            car.rotation = Quaternion.Euler(0, yaw, Random.Range(-3f, 3f));
            var paint = Art.Mat(Color.HSVToRGB(Random.value, 0.45f, 0.35f), 0.55f);
            var glass = Art.Mat(new Color(0.05f, 0.07f, 0.09f), 0.9f);
            var tyre = Art.Mat(new Color(0.04f, 0.04f, 0.04f), 0.1f);
            Art.Box(car, new Vector3(0, 0.7f, 0), new Vector3(2f, 0.8f, 4.3f), paint, true);
            Art.Box(car, new Vector3(0, 1.4f, -0.2f), new Vector3(1.8f, 0.65f, 2.2f), paint, true);
            Art.Box(car, new Vector3(0, 1.4f, -0.2f), new Vector3(1.85f, 0.5f, 2.0f), glass);
            Art.Box(car, new Vector3(0, 1.42f, 0.92f), new Vector3(1.6f, 0.45f, 0.02f), glass);
            foreach (float x in new[] { -0.95f, 0.95f })
                foreach (float z in new[] { -1.35f, 1.35f })
                {
                    var w = Art.Prim(PrimitiveType.Cylinder, car, new Vector3(x, 0.38f, z), new Vector3(0.75f, 0.15f, 0.75f), tyre);
                    w.transform.localRotation = Quaternion.Euler(0, 0, 90);
                }
            var lamp = Art.Mat(new Color(0.9f, 0.85f, 0.6f), 0.8f, 0.4f);
            Art.Box(car, new Vector3(-0.65f, 0.8f, 2.16f), new Vector3(0.4f, 0.18f, 0.02f), lamp);
            Art.Box(car, new Vector3(0.65f, 0.8f, 2.16f), new Vector3(0.4f, 0.18f, 0.02f), lamp);
        }

        static void CrateStack(Transform root, Vector3 pos)
        {
            var wood = Art.Mat(new Color(0.42f, 0.29f, 0.16f), 0.05f);
            var dark = Art.Mat(new Color(0.3f, 0.2f, 0.1f), 0.05f);
            int n = Random.Range(1, 4);
            float top = 0f;   // stack height so far: each crate sits on the one below
            for (int i = 0; i < n; i++)
            {
                float s = Random.Range(1f, 1.4f) * (i == 0 ? 1f : 0.85f);
                var off = i == 0 ? Vector3.zero : new Vector3(Random.Range(-0.15f, 0.15f), 0, Random.Range(-0.15f, 0.15f));
                float y = top + s / 2f;
                top += s;
                var c = Art.Box(root, pos + off + Vector3.up * y, Vector3.one * s, i % 2 == 0 ? wood : dark, true, "Crate");
                c.transform.rotation = Quaternion.Euler(0, Random.Range(0f, 90f), 0);
            }
        }

        static void Barrier(Transform root, Vector3 pos, float yaw)
        {
            var concrete = Art.Mat(new Color(0.48f, 0.47f, 0.44f), 0.05f);
            var stripe = Art.Mat(new Color(0.8f, 0.6f, 0.1f), 0.2f);
            var b = new GameObject("Barrier").transform;
            b.SetParent(root);
            b.position = pos;
            b.rotation = Quaternion.Euler(0, yaw, 0);
            Art.Box(b, new Vector3(0, 0.5f, 0), new Vector3(3f, 1f, 0.6f), concrete, true);
            Art.Box(b, new Vector3(0, 0.75f, 0), new Vector3(3.02f, 0.15f, 0.62f), stripe);
        }

        /// <summary>Rusty oil drum with a fire and flickering orange light.</summary>
        static void Barrel(Transform root, Vector3 pos)
        {
            var rust = Art.Mat(new Color(0.35f, 0.15f, 0.08f), 0.2f);
            var fire = Art.Mat(new Color(1f, 0.45f, 0.1f), 0f, 3f);
            Art.Prim(PrimitiveType.Cylinder, root, pos + Vector3.up * 0.5f, new Vector3(0.75f, 0.5f, 0.75f), rust, true, "Barrel");
            for (int i = 0; i < 3; i++)
            {
                var f = Art.Prim(PrimitiveType.Sphere, root, pos + new Vector3(Random.Range(-0.15f, 0.15f), 1.05f + i * 0.12f, Random.Range(-0.15f, 0.15f)),
                                 Vector3.one * (0.45f - i * 0.12f), fire);
                f.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            var l = new GameObject("Fire Light").AddComponent<Light>();
            l.transform.SetParent(root);
            l.transform.position = pos + Vector3.up * 1.6f;
            l.type = LightType.Point;
            l.color = new Color(1f, 0.5f, 0.2f);
            l.range = 11f;
            l.intensity = 2.2f;
            l.gameObject.AddComponent<Flicker>();
        }

        static void StreetLight(Transform root, Vector3 pos)
        {
            var metal = Art.Mat(new Color(0.2f, 0.21f, 0.22f), 0.4f);
            var bulb = Art.Mat(new Color(1f, 0.8f, 0.5f), 0.5f, 2.5f);
            Art.Prim(PrimitiveType.Cylinder, root, pos + Vector3.up * 3f, new Vector3(0.18f, 3f, 0.18f), metal, true, "Lamp Post");
            Art.Box(root, pos + new Vector3(0, 6f, 0.5f), new Vector3(0.25f, 0.12f, 1.2f), metal);
            Art.Box(root, pos + new Vector3(0, 5.92f, 0.9f), new Vector3(0.35f, 0.06f, 0.5f), bulb);
            var l = new GameObject("Street Light").AddComponent<Light>();
            l.transform.SetParent(root);
            l.transform.position = pos + new Vector3(0, 5.6f, 0.9f);
            l.type = LightType.Point;
            l.color = new Color(1f, 0.78f, 0.5f);
            l.range = 17f;
            l.intensity = 2.6f;
        }
    }
}
