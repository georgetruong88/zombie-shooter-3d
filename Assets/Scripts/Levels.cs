using UnityEngine;

namespace ZombieShooter
{
    /// <summary>Everything that makes a map different: size, atmosphere, zombie mix, pickups, boss, layout.</summary>
    public class LevelDef
    {
        public string Name, Tagline;
        public int Seed = 1337;
        public float HalfX = 40f, HalfZ = 40f, WallHeight = 4.5f;
        public string GroundMaterial = "ZS_Asphalt";
        public Color GroundTint = Color.white;

        // Atmosphere
        public Color FogColor = new Color(0.045f, 0.05f, 0.065f);
        public float FogDensity = 0.034f;
        public Color AmbientSky = new Color(0.09f, 0.11f, 0.17f), AmbientEquator = new Color(0.06f, 0.065f, 0.08f), AmbientGround = new Color(0.03f, 0.03f, 0.035f);
        public Color SkyColor = new Color(0.55f, 0.65f, 0.95f);   // moon (or sun)
        public float SkyIntensity = 0.35f;
        public Vector3 SkyEuler = new Vector3(42f, -30f, 0f);
        public Color LampColor = new Color(1f, 0.72f, 0.42f);      // sodium
        public float LampIntensity = 3.2f;                         // 0 = lamps off (daytime)
        public bool LampsFlicker;
        public float Temperature = -14f;                           // colour grading (negative = cold)

        // Gameplay
        public float RunnerWeight = 1f, CrawlerWeight = 1f, BruteWeight = 1f;
        public float PickupMultiplier = 1f, BossHealthMultiplier = 1f;
        public string[] PreferredBodies;                           // Asset Store body names favoured on this map
        public float PreferredChance = 0.5f;

        public System.Action<LevelContext> Layout;
    }

    /// <summary>
    /// The six maps. Clear 5 waves (the Butcher on wave 5) to unlock the next; difficulty keeps climbing
    /// across maps (effective wave = level * 2 + wave).
    /// </summary>
    public static class Levels
    {
        public const int WavesPerLevel = 5;

        public static readonly LevelDef[] All =
        {
            new LevelDef
            {
                Name = "PARKING LOT", Tagline = "Night. Fog. Something moves between the cars.",
                Seed = 1337, Layout = ParkingLot,
            },
            new LevelDef
            {
                Name = "DOWNTOWN", Tagline = "A long street. They come from both ends.",
                Seed = 2024, HalfX = 16f, HalfZ = 55f, WallHeight = 0f,
                FogColor = new Color(0.04f, 0.055f, 0.05f), FogDensity = 0.036f,
                AmbientSky = new Color(0.08f, 0.11f, 0.1f), AmbientEquator = new Color(0.05f, 0.065f, 0.06f),
                Temperature = -8f, RunnerWeight = 1.6f, Layout = Downtown,
            },
            new LevelDef
            {
                Name = "GAS STATION", Tagline = "Tight cover under a dying canopy light.",
                Seed = 77, HalfX = 28f, HalfZ = 28f,
                FogColor = new Color(0.05f, 0.05f, 0.06f), FogDensity = 0.032f,
                CrawlerWeight = 1.5f, PickupMultiplier = 0.85f, Layout = GasStation,
            },
            new LevelDef
            {
                Name = "HOSPITAL YARD", Tagline = "The evacuation failed. The patients are still here.",
                Seed = 911, HalfX = 32f, HalfZ = 32f,
                FogColor = new Color(0.05f, 0.07f, 0.09f), FogDensity = 0.048f,
                AmbientSky = new Color(0.08f, 0.11f, 0.16f), AmbientEquator = new Color(0.05f, 0.07f, 0.09f),
                SkyColor = new Color(0.6f, 0.75f, 1f), SkyIntensity = 0.25f,
                LampColor = new Color(0.75f, 0.85f, 1f), LampIntensity = 3f, LampsFlicker = true, Temperature = -24f,
                CrawlerWeight = 1.7f,
                PreferredBodies = new[] { "DOCTOR", "POLICEWOMAN", "WOMAN", "ELDERLY WOMAN", "CHILD (BOY)", "CHILD (GIRL)" }, PreferredChance = 0.6f,
                Layout = Hospital,
            },
            new LevelDef
            {
                Name = "CONSTRUCTION SITE", Tagline = "Dawn breaks. So do the brutes.",
                Seed = 5150, HalfX = 36f, HalfZ = 36f,
                FogColor = new Color(0.42f, 0.33f, 0.27f), FogDensity = 0.022f,
                AmbientSky = new Color(0.36f, 0.31f, 0.29f), AmbientEquator = new Color(0.24f, 0.2f, 0.18f), AmbientGround = new Color(0.08f, 0.07f, 0.06f),
                SkyColor = new Color(1f, 0.7f, 0.45f), SkyIntensity = 1.15f, SkyEuler = new Vector3(14f, 60f, 0f),
                LampIntensity = 0f, Temperature = 16f,
                BruteWeight = 2.2f,
                PreferredBodies = new[] { "CONSTRUCTION WORKER", "SHIRTLESS MAN", "LABOURER" }, PreferredChance = 0.5f,
                Layout = Construction,
            },
            new LevelDef
            {
                Name = "ROOFTOP", Tagline = "Final stand. Nowhere left to run.",
                Seed = 666, HalfX = 15f, HalfZ = 15f, WallHeight = 1.1f, GroundMaterial = "ZS_Concrete", GroundTint = new Color(0.7f, 0.7f, 0.72f),
                FogColor = new Color(0.05f, 0.04f, 0.07f), FogDensity = 0.022f,
                AmbientSky = new Color(0.1f, 0.09f, 0.16f),
                SkyColor = new Color(0.65f, 0.6f, 0.95f), SkyIntensity = 0.45f,
                Temperature = -10f, BruteWeight = 2.2f, RunnerWeight = 1.3f, BossHealthMultiplier = 1.4f, PickupMultiplier = 1.3f,
                Layout = Rooftop,
            },
        };

        // ------------------------------------------------------------------ layouts

        /// <summary>The original map: wrecks, containers, a police cruiser, burning barrels, a ring of lamps.</summary>
        static void ParkingLot(LevelContext c)
        {
            var r = c.Root;
            for (int row = -1; row <= 1; row += 2)
                for (int i = -6; i <= 6; i++) Arena.PaintLine(r, new Vector3(i * 5f, 0, row * 14f), new Vector3(0.14f, 0, 5f));
            for (int i = 0; i < 3; i++) if (c.TryPlace(9f, out var p, 9f)) Arena.Container(r, p, Random.Range(0, 4) * 90f + Random.Range(-8f, 8f));
            if (c.TryPlace(8f, out var cop, 9f)) Arena.PoliceCar(r, cop, Random.Range(0f, 360f));
            for (int i = 0; i < 8; i++) if (c.TryPlace(6f, out var p, 9f)) Arena.Car(r, p, Random.Range(0f, 360f));
            for (int i = 0; i < 4; i++) if (c.TryPlace(5f, out var p, 9f)) Arena.DumpsterCluster(r, p, Random.Range(0f, 360f));
            for (int i = 0; i < 9; i++) if (c.TryPlace(4f, out var p, 9f)) Arena.Barrier(r, p, Random.Range(0f, 180f));
            for (int i = 0; i < 6; i++) if (c.TryPlace(3f, out var p, 9f)) Arena.Tires(r, p);
            for (int i = 0; i < 6; i++) if (c.TryPlace(3f, out var p, 9f)) Arena.BurningBarrel(r, p);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI * 2f / 6f + 0.3f;
                Arena.StreetLight(r, new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 20f, Vector3.zero);
            }
        }

        /// <summary>
        /// A 110 m street between building fronts. Container + cruiser blockades make chicanes; the horde
        /// pours in from both ends and from two doorways on each side.
        /// </summary>
        static void Downtown(LevelContext c)
        {
            var r = c.Root;
            float hx = c.Level.HalfX, hz = c.Level.HalfZ;
            Arena.Facade(r, new Vector3(-hx - 1f, 0, 0), new Vector3(2f, 16f, hz * 2f + 2f));
            Arena.Facade(r, new Vector3(hx + 1f, 0, 0), new Vector3(2f, 14f, hz * 2f + 2f), 0.22f, new Color(0.7f, 0.85f, 1f));
            Arena.Wall(r, new Vector3(0, 2.25f, hz), new Vector3(hx * 2f, 4.5f, 1f));
            Arena.Wall(r, new Vector3(0, 2.25f, -hz), new Vector3(hx * 2f, 4.5f, 1f));
            for (float z = -hz + 3f; z < hz - 3f; z += 6f) Arena.PaintLine(r, new Vector3(0, 0, z), new Vector3(0.15f, 0, 3f), new Color(0.5f, 0.45f, 0.2f));
            Arena.PaintLine(r, new Vector3(-hx + 3.5f, 0, 0), new Vector3(0.12f, 0, hz * 2f - 2f), new Color(0.45f, 0.45f, 0.45f));
            Arena.PaintLine(r, new Vector3(hx - 3.5f, 0, 0), new Vector3(0.12f, 0, hz * 2f - 2f), new Color(0.45f, 0.45f, 0.45f));

            // Spawns: both ends of the street + doorways.
            for (float x = -10f; x <= 10f; x += 5f) { c.Spawns.Add(new Vector3(x, 0, hz - 3f)); c.Spawns.Add(new Vector3(x, 0, -hz + 3f)); }
            foreach (float z in new[] { -24f, 26f }) { c.Spawns.Add(new Vector3(-hx + 2f, 0, z)); c.Spawns.Add(new Vector3(hx - 2f, 0, z + 4f)); }

            // Blockades: a container across one lane plus a cruiser, alternating sides, at +-20 and +-38.
            foreach (float z in new[] { -38f, -18f, 20f, 38f })
            {
                float side = Mathf.Sign(z) * (Mathf.Abs(z) > 30f ? 1f : -1f);
                var cont = new Vector3(side * 5f, 0, z);
                Arena.Container(r, cont, 90f + Random.Range(-6f, 6f)); c.Reserve(cont);
                var cop = new Vector3(-side * 6.5f, 0, z + 3f);
                Arena.PoliceCar(r, cop, Random.Range(20f, 60f)); c.Reserve(cop);
            }
            // Parked wrecks along the kerbs, barrels and barriers in the road.
            for (float z = -46f; z < 46f; z += Random.Range(9f, 14f))
            {
                var p = new Vector3((Random.value < 0.5f ? -1f : 1f) * Random.Range(10.5f, 11.5f), 0, z);
                if (Mathf.Abs(z) < 6f) continue;
                Arena.Car(r, p, Random.Range(-10f, 10f) + (Random.value < 0.5f ? 0f : 180f)); c.Reserve(p);
            }
            for (int i = 0; i < 6; i++) if (c.TryPlace(6f, out var p, 4f)) Arena.BurningBarrel(r, p);
            for (int i = 0; i < 6; i++) if (c.TryPlace(6f, out var p, 4f)) Arena.Barrier(r, p, Random.Range(-30f, 30f));
            for (int i = 0; i < 3; i++) if (c.TryPlace(6f, out var p, 4f)) Arena.DumpsterCluster(r, p, 90f);
            for (float z = -40f; z <= 40f; z += 20f) Arena.StreetLight(r, new Vector3(z % 40f == 0 ? -hx + 2f : hx - 2f, 0, z), new Vector3(0, 0, z));
        }

        /// <summary>Gas station: a canopy with buzzing fluorescent panels over three pump islands, a lit store, tight cover.</summary>
        static void GasStation(LevelContext c)
        {
            var r = c.Root;
            c.PlayerStart = new Vector3(0, 0, -6f);
            // Canopy roof on four pillars.
            var steel = Art.Mat(new Color(0.75f, 0.75f, 0.78f), 0.4f);
            var roofCenter = new Vector3(0, 5.2f, 6f);
            Art.Box(r, roofCenter, new Vector3(18f, 0.5f, 10f), Art.Mat(new Color(0.8f, 0.15f, 0.12f), 0.3f), true, "Canopy");
            Art.Box(r, roofCenter + Vector3.down * 0.3f, new Vector3(17.6f, 0.05f, 9.6f), Art.Mat(new Color(0.9f, 0.95f, 1f), 0.2f, 1.6f));
            foreach (float x in new[] { -7f, 7f })
                foreach (float z in new[] { 2.5f, 9.5f })
                    Art.Box(r, new Vector3(x, 2.5f, z), new Vector3(0.5f, 5f, 0.5f), steel, true, "Pillar");
            foreach (float x in new[] { -5f, 5f })
            {
                var l = Arena.MakeLight(r, new Vector3(x, 4.6f, 6f), new Color(0.85f, 0.92f, 1f), 16f, 2.6f);
                l.gameObject.AddComponent<FaultyLamp>();
            }
            // Pump islands.
            var pumpMat = Art.Mat(new Color(0.85f, 0.85f, 0.85f), 0.4f);
            var pumpRed = Art.Mat(new Color(0.7f, 0.08f, 0.06f), 0.4f);
            foreach (float x in new[] { -5f, 0f, 5f })
            {
                Art.Box(r, new Vector3(x, 0.15f, 6f), new Vector3(1.2f, 0.3f, 4f), Art.Mat(new Color(0.5f, 0.5f, 0.5f), 0.1f), true, "Island");
                Art.Box(r, new Vector3(x, 1.1f, 5f), new Vector3(0.8f, 1.6f, 0.6f), pumpMat, true, "Pump");
                Art.Box(r, new Vector3(x, 1.5f, 4.69f), new Vector3(0.6f, 0.3f, 0.02f), Art.Mat(new Color(0.3f, 0.9f, 0.6f), 0.3f, 1.5f));
                Art.Box(r, new Vector3(x, 1.1f, 7f), new Vector3(0.8f, 1.6f, 0.6f), pumpRed, true, "Pump");
                c.Reserve(new Vector3(x, 0, 6f));
            }
            // Store at the back with a lit shop window.
            Arena.Wall(r, new Vector3(0, 2.5f, 21f), new Vector3(20f, 5f, 7f));
            Art.Box(r, new Vector3(0, 1.6f, 17.45f), new Vector3(10f, 2.4f, 0.05f), Art.Mat(new Color(1f, 0.9f, 0.7f), 0.8f, 1.4f));
            Art.Box(r, new Vector3(0, 4.3f, 17.45f), new Vector3(8f, 0.6f, 0.05f), Art.Mat(new Color(1f, 0.15f, 0.1f), 0.3f, 3f));
            Arena.MakeLight(r, new Vector3(0, 2f, 16.2f), new Color(1f, 0.85f, 0.6f), 10f, 1.8f);
            c.Reserve(new Vector3(-6f, 0, 18f)); c.Reserve(new Vector3(6f, 0, 18f)); c.Reserve(new Vector3(0, 0, 18f));
            // Cars at the pumps and around the lot, dumpsters by the store, tyres and fences.
            Arena.Car(r, new Vector3(-2.5f, 0, 6f), 0f);
            Arena.Car(r, new Vector3(7.5f, 0, 1f), 160f);
            Arena.DumpsterCluster(r, new Vector3(12f, 0, 16f), 0f); c.Reserve(new Vector3(12f, 0, 16f));
            Arena.DumpsterCluster(r, new Vector3(-12f, 0, 16f), 0f); c.Reserve(new Vector3(-12f, 0, 16f));
            for (int i = 0; i < 5; i++) if (c.TryPlace(6f, out var p, 6f)) Arena.Car(r, p, Random.Range(0f, 360f));
            for (int i = 0; i < 5; i++) if (c.TryPlace(3.5f, out var p, 6f)) Arena.Tires(r, p);
            for (int i = 0; i < 7; i++) if (c.TryPlace(4f, out var p, 5f)) Arena.Barrier(r, p, Random.Range(0f, 180f));
            for (int i = 0; i < 3; i++) if (c.TryPlace(4f, out var p, 6f)) Arena.BurningBarrel(r, p);
            Arena.StreetLight(r, new Vector3(-20f, 0, -18f), Vector3.zero);
            Arena.StreetLight(r, new Vector3(20f, 0, -18f), Vector3.zero);
        }

        /// <summary>Hospital yard: the building's lit wards and red cross, ambulances strobing blue, triage barriers, failing lamps.</summary>
        static void Hospital(LevelContext c)
        {
            var r = c.Root;
            float hz = c.Level.HalfZ;
            c.PlayerStart = new Vector3(0, 0, -8f);
            Arena.Facade(r, new Vector3(0, 0, hz - 1.5f), new Vector3(c.Level.HalfX * 2f - 2f, 15f, 3f), 0.3f, new Color(0.75f, 0.9f, 1f));
            var red = Art.Mat(new Color(1f, 0.08f, 0.06f), 0.3f, 3.5f);
            Art.Box(r, new Vector3(0, 11f, hz - 3.1f), new Vector3(3f, 0.9f, 0.1f), red);
            Art.Box(r, new Vector3(0, 11f, hz - 3.1f), new Vector3(0.9f, 3f, 0.1f), red);
            Arena.MakeLight(r, new Vector3(0, 10f, hz - 5f), new Color(1f, 0.15f, 0.1f), 14f, 2f);
            // Entrance canopy and ambulances.
            Art.Box(r, new Vector3(0, 3.5f, hz - 6f), new Vector3(10f, 0.3f, 4f), Art.Mat(new Color(0.8f, 0.82f, 0.85f), 0.3f), true, "Entrance");
            Arena.PoliceCar(r, new Vector3(-6f, 0, hz - 9f), 80f, ambulance: true); c.Reserve(new Vector3(-6f, 0, hz - 9f));
            Arena.PoliceCar(r, new Vector3(7f, 0, hz - 11f), 110f, ambulance: true); c.Reserve(new Vector3(7f, 0, hz - 11f));
            // Triage lanes of barriers, a fallen-over checkpoint, trash.
            for (int lane = -1; lane <= 1; lane += 2)
                for (float z = -6f; z <= 14f; z += 5f)
                {
                    var p = new Vector3(lane * 9f, 0, z);
                    Arena.Barrier(r, p, 90f + Random.Range(-12f, 12f)); c.Reserve(p);
                }
            for (int i = 0; i < 4; i++) if (c.TryPlace(6f, out var p, 6f)) Arena.Car(r, p, Random.Range(0f, 360f));
            for (int i = 0; i < 4; i++) if (c.TryPlace(5f, out var p, 6f)) Arena.DumpsterCluster(r, p, Random.Range(0f, 360f));
            for (int i = 0; i < 3; i++) if (c.TryPlace(4f, out var p, 6f)) Arena.BurningBarrel(r, p);
            foreach (var p in new[] { new Vector3(-18f, 0, -18f), new Vector3(18f, 0, -18f), new Vector3(-18f, 0, 12f), new Vector3(18f, 0, 12f) })
                Arena.StreetLight(r, p, Vector3.zero);
            c.PerimeterSpawns(14, 3f);
            c.Spawns.RemoveAll(s => s.z > hz - 6f);   // nobody rises inside the hospital wall
        }

        /// <summary>Construction site at dawn: stacked containers, scaffolding, crate stacks, a warm low sun.</summary>
        static void Construction(LevelContext c)
        {
            var r = c.Root;
            // Container stacks (two high) as big cover.
            foreach (var (p, yaw) in new[] { (new Vector3(-14f, 0, 10f), 0f), (new Vector3(12f, 0, -12f), 90f), (new Vector3(16f, 0, 14f), 20f) })
            {
                Arena.Container(r, p, yaw);
                var top = Models.Prop("Props/container", r, p, yaw + 4f, fit: 6.1f);
                top.transform.position += Vector3.up * Models.RendererBounds(top.transform).size.y;
                c.Reserve(p);
            }
            foreach (var (p, yaw) in new[] { (new Vector3(-26f, 0, -20f), 0f), (new Vector3(-26f, 0, -14f), 0f), (new Vector3(24f, 0, 2f), 90f), (new Vector3(0f, 0, 26f), 0f) })
            { Arena.Scaffold(r, p, yaw); c.Reserve(p); }
            for (int i = 0; i < 8; i++) if (c.TryPlace(4f, out var p, 7f)) Arena.Crates(r, p);
            for (int i = 0; i < 5; i++) if (c.TryPlace(3.5f, out var p, 7f)) Arena.Tires(r, p);
            for (int i = 0; i < 8; i++) if (c.TryPlace(4f, out var p, 6f)) Arena.Barrier(r, p, Random.Range(0f, 180f));
            for (int i = 0; i < 2; i++) if (c.TryPlace(5f, out var p, 7f)) Arena.DumpsterCluster(r, p, Random.Range(0f, 360f));
            for (int i = 0; i < 3; i++) if (c.TryPlace(4f, out var p, 7f)) Arena.BurningBarrel(r, p);
            for (int i = 0; i < 2; i++) if (c.TryPlace(6f, out var p, 8f)) Arena.Car(r, p, Random.Range(0f, 360f));
        }

        /// <summary>
        /// Rooftop: a small parapet-ringed roof high above a night skyline. Zombies burst out of four stairwell huts;
        /// AC units and a water tank are the only cover. The Butcher here is much tougher.
        /// </summary>
        static void Rooftop(LevelContext c)
        {
            var r = c.Root;
            float h = c.Level.HalfX;
            // Distant skyline (decor, far outside the playable area).
            for (int i = 0; i < 26; i++)
            {
                float a = i / 26f * Mathf.PI * 2f + Random.Range(-0.1f, 0.1f);
                float d = Random.Range(55f, 80f);
                var p = new Vector3(Mathf.Cos(a) * d, -30f, Mathf.Sin(a) * d);
                var size = new Vector3(Random.Range(10f, 18f), Random.Range(40f, 80f), Random.Range(10f, 18f));
                Arena.Facade(r, p, size, 0.12f, Random.value < 0.5f ? new Color(1f, 0.8f, 0.5f) : new Color(0.7f, 0.85f, 1f));
            }
            // Stairwell huts in the corners; zombies come out of their doors.
            var hut = Art.Mat(new Color(0.35f, 0.34f, 0.33f), 0.1f);
            var door = Art.Mat(new Color(0.08f, 0.07f, 0.06f), 0.4f);
            foreach (var s in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
            {
                var p = new Vector3(s.x * (h - 3f), 0, s.y * (h - 3f));
                Art.Box(r, p + Vector3.up * 1.6f, new Vector3(3f, 3.2f, 3f), hut, true, "Stairwell");
                var doorPos = p + new Vector3(-s.x * 1.52f, 1.1f, 0);
                Art.Box(r, doorPos, new Vector3(0.05f, 2.2f, 1.2f), door);
                c.Spawns.Add(p + new Vector3(-s.x * 3.2f, 0, 0));
                c.Spawns.Add(p + new Vector3(0, 0, -s.y * 3.2f));
                c.Reserve(p);
                var l = Arena.MakeLight(r, doorPos + Vector3.up * 1.5f + new Vector3(-s.x * 0.3f, 0, 0), new Color(1f, 0.6f, 0.35f), 7f, 1.6f);
                l.gameObject.AddComponent<FaultyLamp>();
            }
            // Helipad.
            var paint = new Color(0.75f, 0.72f, 0.5f);
            Arena.PaintLine(r, new Vector3(-1.2f, 0, 0), new Vector3(0.35f, 0, 3.6f), paint);
            Arena.PaintLine(r, new Vector3(1.2f, 0, 0), new Vector3(0.35f, 0, 3.6f), paint);
            Arena.PaintLine(r, Vector3.zero, new Vector3(2.4f, 0, 0.35f), paint);
            // AC units and a water tank.
            var metal = Art.Mat(new Color(0.55f, 0.57f, 0.6f), 0.5f);
            foreach (var p in new[] { new Vector3(-6f, 0, 4f), new Vector3(6f, 0, -5f), new Vector3(5f, 0, 6f), new Vector3(-7f, 0, -6f) })
            { Art.Box(r, p + Vector3.up * 0.7f, new Vector3(2.2f, 1.4f, 1.6f), metal, true, "AC Unit"); c.Reserve(p); }
            var tank = Art.Prim(PrimitiveType.Cylinder, r, new Vector3(9f, 1.6f, 1f), new Vector3(2.6f, 1.6f, 2.6f), Art.Mat(new Color(0.4f, 0.32f, 0.25f), 0.2f), true, "Water Tank");
            c.Reserve(tank.transform.position);
            for (int i = 0; i < 3; i++) if (c.TryPlace(3f, out var p, 3f, 4f)) Arena.BurningBarrel(r, p);
            for (int i = 0; i < 2; i++) if (c.TryPlace(4f, out var p, 3f, 4f)) Arena.Barrier(r, p, Random.Range(0f, 180f));
            // Floodlights on the parapet.
            foreach (var p in new[] { new Vector3(0, 0, -h + 1f), new Vector3(0, 0, h - 1f) }) Arena.StreetLight(r, p, Vector3.zero);
        }
    }
}
