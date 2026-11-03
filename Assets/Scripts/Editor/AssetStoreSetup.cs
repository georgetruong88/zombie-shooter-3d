using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ZombieShooter.EditorTools
{
    /// <summary>
    /// Imports the free Unity Asset Store zombie/character packs that Package Manager downloaded
    /// (~/.local/share/unity3d/Asset Store-5.x), converts their URP materials to the Built-in Standard
    /// shader, and builds Resources/ZombieRoster.asset (bodies + shared Humanoid zombie clips).
    /// CLI: Unity -batchmode -quit -projectPath . -executeMethod ZombieShooter.EditorTools.AssetStoreSetup.Run
    /// </summary>
    public static class AssetStoreSetup
    {
        static readonly string[] Packages =
        {
            "Studio New Punch/3D ModelsCharactersHumanoids/FREE Zombie Male AAB.unitypackage",
            "Studio New Punch/3D ModelsCharactersHumanoids/FREE Shirtless Zombie.unitypackage",
            "AisenCorporation/3D ModelsCharactersCreatures/Free Female Zombie.unitypackage",
            "Pxltiger/3D ModelsCharactersHumanoids/Zombie.unitypackage",
            "Artalasky/3D ModelsCharactersHumanoids/Modern Zombie Free.unitypackage",
            "Denys Almaral/3D ModelsCharacters/City People FREE Samples.unitypackage",
            "Kevin Iglesias/3D ModelsCharactersHumanoidsFantasy/Zombie Monster Animations FREE.unitypackage",
        };

        // Folders the packs import into (used for material conversion).
        static readonly string[] PackFolders =
        {
            "Assets/ZombieMale_AAB", "Assets/NewPunch", "Assets/Female Zombie", "Assets/Zombie",
            "Assets/DenysAlmaral", "Assets/Kevin Iglesias",
        };

        [MenuItem("Zombie Shooter/Import Asset Store Zombies")]
        public static void Run()
        {
            ImportPackages();
            Configure();
        }

        /// <summary>Batch step 1: import the packages (imports finish when the editor run ends).</summary>
        public static void ImportOnly() => ImportPackages();

        /// <summary>Batch step 2 (separate editor run): fix materials and (re)build the roster.</summary>
        [MenuItem("Zombie Shooter/Rebuild Zombie Roster")]
        public static void Configure()
        {
            ConvertUrpMaterials();
            BuildRoster();
        }

        static void ImportPackages()
        {
            string store = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".local/share/unity3d/Asset Store-5.x");
            foreach (var rel in Packages)
            {
                string p = Path.Combine(store, rel);
                if (!File.Exists(p)) { Debug.LogWarning("[AssetStore] not downloaded: " + rel); continue; }
                // Skip if already imported (marker: the pack's folder exists).
                Debug.Log("[AssetStore] importing " + Path.GetFileName(p));
                AssetDatabase.ImportPackage(p, false);
            }
            AssetDatabase.Refresh();
        }

        /// <summary>
        /// URP Lit materials render magenta in the Built-in pipeline. Re-point them at Standard and carry
        /// over base map/colour, normal map, smoothness, metallic, emission.
        /// </summary>
        static void ConvertUrpMaterials()
        {
            var standard = Shader.Find("Standard");
            int n = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Material", PackFolders.Where(AssetDatabase.IsValidFolder).ToArray()))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains("/URP/") || path.Contains("/HDRP/")) continue;   // pipeline-specific variants we don't use
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) continue;
                string sn = m.shader != null ? m.shader.name : "";
                bool broken = m.shader == null || sn.Contains("InternalErrorShader") || sn.StartsWith("Universal Render Pipeline") || sn.StartsWith("HDRP");
                if (!broken) continue;

                // Read URP properties before switching (they survive the shader swap in the saved property list).
                Texture baseMap = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                Color baseCol = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                Texture bump = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
                float smooth = m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : 0.3f;
                float metal = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f;
                Texture emis = m.HasProperty("_EmissionMap") ? m.GetTexture("_EmissionMap") : null;
                Color emisCol = m.HasProperty("_EmissionColor") ? m.GetColor("_EmissionColor") : Color.black;

                m.shader = standard;
                if (baseMap != null) m.SetTexture("_MainTex", baseMap);
                m.SetColor("_Color", baseCol);
                if (bump != null) { m.SetTexture("_BumpMap", bump); m.EnableKeyword("_NORMALMAP"); }
                m.SetFloat("_Glossiness", smooth);
                m.SetFloat("_Metallic", metal);
                if (emis != null || emisCol.maxColorComponent > 0.01f)
                {
                    if (emis != null) m.SetTexture("_EmissionMap", emis);
                    m.SetColor("_EmissionColor", emisCol);
                    m.EnableKeyword("_EMISSION");
                }
                EditorUtility.SetDirty(m);
                n++;
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[AssetStore] converted {n} URP materials to Standard");
        }

        const string BaldFbx = "Assets/Zombie/ZombieRig.fbx", BaldPackPrefab = "Assets/Zombie/ZombieRig.prefab",
                     BaldFixed = "Assets/Zombie/ZombieRigHumanoid.prefab";

        /// <summary>
        /// The Pxltiger pack's ZombieRig.prefab has a flattened hierarchy (no "metarig" parent above "hips"), so its
        /// Humanoid avatar can't bind: no bones, no retargeted animation, no head to measure, and the body stayed at
        /// its raw import size (~6 m). Rebuild it from the FBX (whose hierarchy matches the avatar) with the pack
        /// prefab's materials copied over by renderer name.
        /// </summary>
        static GameObject BaldManPrefab()
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(BaldFbx);
            var pack = AssetDatabase.LoadAssetAtPath<GameObject>(BaldPackPrefab);
            if (fbx == null) return pack;
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = "ZombieRigHumanoid";
            if (pack != null)
            {
                var mats = new Dictionary<string, Material[]>();
                foreach (var r in pack.GetComponentsInChildren<Renderer>(true)) if (!mats.ContainsKey(r.name)) mats[r.name] = r.sharedMaterials;
                foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                    if (mats.TryGetValue(r.name, out var m)) r.sharedMaterials = m;
                    else Debug.LogWarning("[AssetStore] bald man: no pack material for renderer " + r.name);
            }
            var saved = PrefabUtility.SaveAsPrefabAsset(inst, BaldFixed);
            Object.DestroyImmediate(inst);
            return saved;
        }

        /// <summary>CLI: rebuild the bald man and point the existing roster at it, then validate every body.</summary>
        public static void FixBaldMan()
        {
            var roster = AssetDatabase.LoadAssetAtPath<ZombieRoster>("Assets/Resources/ZombieRoster.asset");
            var bald = BaldManPrefab();
            foreach (var b in roster.Bodies) if (b.Name == "BALD MAN") b.Prefab = bald;
            EditorUtility.SetDirty(roster);
            AssetDatabase.SaveAssets();
            ValidateBodies();
        }

        /// <summary>Every roster body must bind its Humanoid avatar (head/hips/feet found) or it breaks in game.</summary>
        public static void ValidateBodies()
        {
            var roster = AssetDatabase.LoadAssetAtPath<ZombieRoster>("Assets/Resources/ZombieRoster.asset");
            foreach (var b in roster.Bodies)
            {
                var go = Object.Instantiate(b.Prefab);
                var a = go.GetComponentInChildren<Animator>();
                if (a != null) a.Rebind();
                var head = a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.Head) : null;
                var hips = a != null && a.isHuman ? a.GetBoneTransform(HumanBodyBones.Hips) : null;
                string verdict = head != null && hips != null ? "OK" : "BROKEN";
                Debug.Log($"[Validate] {verdict} {b.Name,-20} human={(a != null && a.isHuman)} head={(head != null ? (head.position.y - go.transform.position.y).ToString("0.00") : "none")} prefab={AssetDatabase.GetAssetPath(b.Prefab)}");
                Object.DestroyImmediate(go);
            }
        }

        static GameObject Prefab(string path)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) Debug.LogWarning("[AssetStore] missing prefab " + path);
            return go;
        }

        /// <summary>All non-preview clips inside an FBX (or a standalone .anim).</summary>
        static IEnumerable<AnimationClip> ClipsAt(string path)
            => AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__") && !c.name.Contains("[RM]"));   // skip root-motion copies: movement is code-driven

        static AnimationClip[] Clips(params string[] paths)
        {
            var list = new List<AnimationClip>();
            foreach (var p in paths)
            {
                var c = ClipsAt(p).ToList();
                if (c.Count == 0) Debug.LogWarning("[AssetStore] no clip in " + p);
                list.AddRange(c);
            }
            return list.ToArray();
        }

        static void BuildRoster()
        {
            const string rosterPath = "Assets/Resources/ZombieRoster.asset";
            var roster = AssetDatabase.LoadAssetAtPath<ZombieRoster>(rosterPath);
            if (roster == null) { roster = ScriptableObject.CreateInstance<ZombieRoster>(); AssetDatabase.CreateAsset(roster, rosterPath); }

            const string city = "Assets/DenysAlmaral/CityPeople/Prefabs/";
            var bodies = new List<ZombieRoster.Body>
            {
                // Realistic zombies
                new ZombieRoster.Body { Name = "ROTTING MAN", Prefab = Prefab("Assets/ZombieMale_AAB/Prefabs/ZombieMale_AAB.prefab") },
                new ZombieRoster.Body { Name = "SHIRTLESS MAN", Prefab = Prefab("Assets/NewPunch/ShirtlessZombieFree/Prefabs/ShirtlessZombie_FREE.prefab") },
                new ZombieRoster.Body { Name = "WOMAN", Prefab = Prefab("Assets/Female Zombie/Prefabs/Female Zombie.prefab"), Female = true },
                new ZombieRoster.Body { Name = "BALD MAN", Prefab = BaldManPrefab() },
                new ZombieRoster.Body { Name = "LABOURER", Prefab = Prefab("Assets/Zombie/Prefabs/Zombie1.prefab") },
                new ZombieRoster.Body { Name = "VAGRANT", Prefab = Prefab("Assets/Zombie/Prefabs/Zombie2.prefab") },
                new ZombieRoster.Body { Name = "CORPSE", Prefab = Prefab("Assets/Zombie/Prefabs/Zombie3.prefab") },
                // Freshly turned city people: men, women, a child, an elderly woman
                new ZombieRoster.Body { Name = "MAN", Prefab = Prefab(city + "downtown/casual_Male_K.prefab"), Civilian = true },
                new ZombieRoster.Body { Name = "DOCTOR", Prefab = Prefab(city + "professions/Doctor_Male_B.prefab"), Civilian = true },
                new ZombieRoster.Body { Name = "CONSTRUCTION WORKER", Prefab = Prefab(city + "worker_Male_constructor_B.prefab"), Civilian = true },
                new ZombieRoster.Body { Name = "WOMAN", Prefab = Prefab(city + "city/casual_Female_G.prefab"), Female = true, Civilian = true },
                new ZombieRoster.Body { Name = "WOMAN", Prefab = Prefab(city + "downtown/casual_Female_K.prefab"), Female = true, Civilian = true },
                new ZombieRoster.Body { Name = "POLICEWOMAN", Prefab = Prefab(city + "professions/police_Female_A.prefab"), Female = true, Civilian = true },
                new ZombieRoster.Body { Name = "ELDERLY WOMAN", Prefab = Prefab(city + "elder/elder_Female_A.prefab"), Female = true, Civilian = true, Age = ZombieAge.Old, Height = 0.93f },
                new ZombieRoster.Body { Name = "CHILD (BOY)", Prefab = Prefab(city + "little_kids/little_boy_B.prefab"), Civilian = true, Age = ZombieAge.Young, Height = 0.68f },
                new ZombieRoster.Body { Name = "CHILD (GIRL)", Prefab = Prefab(city + "disabilities/prostheticLeg_girl.prefab"), Female = true, Civilian = true, Age = ZombieAge.Young, Height = 0.78f },
            };
            roster.Bodies = bodies.Where(b => b.Prefab != null).ToArray();

            const string kev = "Assets/Kevin Iglesias/Zombie Animations/Animations/";
            const string pxl = "Assets/Zombie/Animations/";
            roster.Walk = Clips(kev + "Zombie@Walk01.fbx", pxl + "Zombie@Z_Walk_InPlace.FBX", pxl + "Zombie@Z_Walk1_InPlace.FBX");
            roster.Run = Clips(pxl + "Zombie@Z_Run_InPlace.FBX");
            roster.Attack = Clips(kev + "Zombie@Attack01.fbx", pxl + "Zombie@Z_Attack.FBX");
            roster.Hit = Clips(kev + "Zombie@Damage01.fbx");
            roster.Death = Clips(kev + "Zombie@Death01_A.fbx", pxl + "Zombie@Z_FallingBack.FBX", pxl + "Zombie@Z_FallingForward.FBX");
            roster.Idle = Clips(kev + "Zombie@Idle01.fbx", pxl + "Zombie@Z_Idle.FBX");
            const string cpa = "Assets/DenysAlmaral/CityPeople/Animations/";
            roster.ShambleMale = Clips(cpa + "locom_m_slowWalk_40f.fbx", cpa + "locom_m_basicWalk_30f.fbx");
            roster.ShambleFemale = Clips(cpa + "locom_f_slowWalk_40f.fbx", cpa + "locom_f_basicWalk_30f.fbx");
            // Player (third person): the casual man from City People, not used as a zombie body.
            roster.PlayerPrefab = Prefab(city + "city/casual_Male_G.prefab");
            roster.PlayerIdle = Clips(cpa + "idle_m_1_200f.fbx").FirstOrDefault();
            roster.PlayerWalk = Clips(cpa + "locom_m_basicWalk_30f.fbx").FirstOrDefault();
            roster.PlayerJog = Clips(cpa + "locom_m_jogging_30f.fbx").FirstOrDefault();
            roster.PlayerRun = Clips(cpa + "locom_m_running_20f.fbx").FirstOrDefault();

            EditorUtility.SetDirty(roster);
            AssetDatabase.SaveAssets();
            Debug.Log($"[AssetStore] roster: {roster.Bodies.Length} bodies; clips walk {roster.Walk.Length}, run {roster.Run.Length}, attack {roster.Attack.Length}, hit {roster.Hit.Length}, death {roster.Death.Length}, idle {roster.Idle.Length}");
            foreach (var b in roster.Bodies)
            {
                var anim = b.Prefab.GetComponentInChildren<Animator>();
                Debug.Log($"[AssetStore]   {b.Name,-20} {AssetDatabase.GetAssetPath(b.Prefab)}  animator={(anim != null)} human={(anim != null && anim.avatar != null && anim.avatar.isHuman)}");
            }
            foreach (var c in roster.Walk.Concat(roster.Run).Concat(roster.Attack).Concat(roster.Hit).Concat(roster.Death).Concat(roster.Idle))
                Debug.Log($"[AssetStore]   clip {c.name} {c.length:0.00}s human={c.humanMotion} loop={c.isLooping}");
        }
    }
}
