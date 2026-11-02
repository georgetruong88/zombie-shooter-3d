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
