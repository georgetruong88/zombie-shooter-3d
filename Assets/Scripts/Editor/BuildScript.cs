using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ZombieShooter.EditorTools
{
    /// <summary>
    /// Menu + command-line builds.
    /// CLI: Unity -batchmode -quit -projectPath . -executeMethod ZombieShooter.EditorTools.BuildScript.BuildLinux
    /// </summary>
    public static class BuildScript
    {
        [MenuItem("Zombie Shooter/Build Linux")]
        public static void BuildLinux() => Build(BuildTarget.StandaloneLinux64, "Builds/Linux/DeadZone.x86_64");

        [MenuItem("Zombie Shooter/Build Windows")]
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Builds/Windows/DeadZone.exe");

        static void Build(BuildTarget target, string path)
        {
            ProjectSetup.EnsureMaterials();
            if (!System.IO.File.Exists(ProjectSetup.ScenePath)) ProjectSetup.CreateMainScene();
            PlayerSettings.productName = "Dead Zone";
            PlayerSettings.companyName = "georgetruong88";

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = path,
                target = target,
                options = BuildOptions.None
            });
            var s = report.summary;
            Debug.Log($"[ZombieShooter] Build {s.result}: {path} ({s.totalSize / (1024 * 1024)} MB, {s.totalErrors} errors)");
            if (Application.isBatchMode && s.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
