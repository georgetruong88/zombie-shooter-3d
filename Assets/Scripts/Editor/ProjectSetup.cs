using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ZombieShooter.EditorTools
{
    /// <summary>
    /// One-time project setup that runs when the editor loads the project:
    ///  - creates Assets/Scenes/Main.unity (with fog/ambient baked into the scene so builds keep fog shaders)
    ///  - registers it in Build Settings
    ///  - makes sure the legacy Input Manager is enabled (the game uses UnityEngine.Input)
    ///  - opens the scene if nothing else is open
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        public const string ScenePath = "Assets/Scenes/Main.unity";

        static ProjectSetup()
        {
            EditorApplication.delayCall += Ensure;
        }

        static void Ensure()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            EnsureLegacyInput();
            EnsureMaterials();
            if (!File.Exists(ScenePath)) CreateMainScene();
            EnsureBuildSettings();

            var active = EditorSceneManager.GetActiveScene();
            if (string.IsNullOrEmpty(active.path) && !active.isDirty && !Application.isBatchMode)
                EditorSceneManager.OpenScene(ScenePath);
        }

        [MenuItem("Zombie Shooter/Rebuild Main Scene")]
        public static void CreateMainScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Arena.ApplyAtmosphere();   // same values the game sets at runtime
            new GameObject("GameManager").AddComponent<GameManager>();
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log("[ZombieShooter] Created " + ScenePath);
        }

        /// <summary>
        /// Template materials in Assets/Resources. Art.cs clones them at runtime; their presence in the build is what
        /// keeps the Standard shader (plain + _EMISSION variant) and Sprites/Default from being stripped.
        /// </summary>
        public static void EnsureMaterials()
        {
            Directory.CreateDirectory("Assets/Resources");
            CreateMaterial("Assets/Resources/ZS_Lit.mat", "Standard", false);
            CreateMaterial("Assets/Resources/ZS_LitEmissive.mat", "Standard", true);
            CreateMaterial("Assets/Resources/ZS_Tracer.mat", "Sprites/Default", false);
            CreateDecalMaterial("Assets/Resources/ZS_Decal.mat");
            CreatePbrMaterial("Assets/Resources/ZS_Asphalt.mat", "asphalt_02", 0.85f);
            CreatePbrMaterial("Assets/Resources/ZS_Concrete.mat", "concrete_wall_003", 0.6f);
            EnsureGameRefs();
        }

        /// <summary>Standard material in Cutout mode (keywords + queue set by hand, as the shader GUI would).</summary>
        static void CreateDecalMaterial(string path)
        {
            if (File.Exists(path)) return;
            var m = new Material(Shader.Find("Standard"));
            m.SetFloat("_Mode", 1f);
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
            m.SetInt("_ZWrite", 1);
            m.EnableKeyword("_ALPHATEST_ON");
            m.DisableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            m.SetFloat("_Cutoff", 0.5f);
            AssetDatabase.CreateAsset(m, path);
            Debug.Log("[ZombieShooter] Created " + path);
        }

        /// <summary>
        /// Standard PBR material from the Poly Haven maps in Assets/Textures:
        /// albedo, OpenGL normal map, metallic/smoothness (smoothness = 1 - roughness) and AO.
        /// </summary>
        static void CreatePbrMaterial(string path, string tex, float bumpScale)
        {
            if (File.Exists(path)) return;
            // Textures imported before AssetImportRules existed keep old settings; reimport them once.
            foreach (var suffix in new[] { "_nor_gl.jpg", "_MetalSmooth.png", "_AO.jpg" })
            {
                var ti = AssetImporter.GetAtPath($"Assets/Textures/{tex}{suffix}") as TextureImporter;
                bool wrong = ti != null && (suffix == "_nor_gl.jpg" ? ti.textureType != TextureImporterType.NormalMap : ti.sRGBTexture);
                if (wrong) ti.SaveAndReimport();
            }
            var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/{tex}_Diffuse.jpg");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/{tex}_nor_gl.jpg");
            var metal = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/{tex}_MetalSmooth.png");
            var ao = AssetDatabase.LoadAssetAtPath<Texture2D>($"Assets/Textures/{tex}_AO.jpg");
            if (albedo == null) { Debug.LogWarning("[ZombieShooter] Missing textures for " + tex); return; }
            var m = new Material(Shader.Find("Standard")) { mainTexture = albedo };
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", bumpScale);
                m.EnableKeyword("_NORMALMAP");
            }
            if (metal != null)
            {
                m.SetTexture("_MetallicGlossMap", metal);
                m.SetFloat("_GlossMapScale", 0.9f);
                m.EnableKeyword("_METALLICGLOSSMAP");
            }
            if (ao != null)
            {
                m.SetTexture("_OcclusionMap", ao);
                m.SetFloat("_OcclusionStrength", 1f);
            }
            AssetDatabase.CreateAsset(m, path);
            Debug.Log("[ZombieShooter] Created " + path);
        }

        /// <summary>Resources/GameRefs.asset pointing at the post-processing package's resources.</summary>
        static void EnsureGameRefs()
        {
            const string path = "Assets/Resources/GameRefs.asset";
            var refs = AssetDatabase.LoadAssetAtPath<GameRefs>(path);
            if (refs == null)
            {
                refs = ScriptableObject.CreateInstance<GameRefs>();
                AssetDatabase.CreateAsset(refs, path);
            }
            if (refs.PostProcessResources == null)
            {
                var guids = AssetDatabase.FindAssets("t:PostProcessResources");
                if (guids.Length > 0)
                {
                    refs.PostProcessResources = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.PostProcessing.PostProcessResources>(AssetDatabase.GUIDToAssetPath(guids[0]));
                    EditorUtility.SetDirty(refs);
                    AssetDatabase.SaveAssets();
                    Debug.Log("[ZombieShooter] GameRefs -> " + AssetDatabase.GUIDToAssetPath(guids[0]));
                }
                else Debug.LogError("[ZombieShooter] PostProcessResources asset not found (is com.unity.postprocessing installed?)");
            }
        }

        static void CreateMaterial(string path, string shaderName, bool emissive)
        {
            if (File.Exists(path)) return;
            var shader = Shader.Find(shaderName);
            if (shader == null) { Debug.LogError("[ZombieShooter] Shader not found: " + shaderName); return; }
            var m = new Material(shader);
            if (emissive)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.white);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            AssetDatabase.CreateAsset(m, path);
            AssetDatabase.SaveAssets();
            Debug.Log("[ZombieShooter] Created " + path);
        }

        static void EnsureBuildSettings()
        {
            foreach (var s in EditorBuildSettings.scenes)
                if (s.path == ScenePath) return;
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes)
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };
            EditorBuildSettings.scenes = list.ToArray();
        }

        /// <summary>
        /// activeInputHandler: 0 = Input Manager (old), 1 = Input System (new), 2 = Both.
        /// If a template set it to "new only", switch to Both. Takes effect after an editor restart.
        /// </summary>
        static void EnsureLegacyInput()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (assets == null || assets.Length == 0) return;
            var so = new SerializedObject(assets[0]);
            var prop = so.FindProperty("activeInputHandler");
            if (prop == null || prop.intValue != 1) return;
            prop.intValue = 2;
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.LogWarning("[ZombieShooter] Active Input Handling switched to 'Both'. Restart the editor for it to take effect.");
        }
    }
}
