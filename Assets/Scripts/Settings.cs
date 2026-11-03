using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ZombieShooter
{
    /// <summary>
    /// Player options, persisted in PlayerPrefs ("ZombieShooter.Opt.*") and applied live where possible.
    /// Edited from the Settings page of the main / pause menu (<see cref="Menu"/>).
    /// Display mode and resolution are remembered by Unity itself, so they're not stored here.
    /// </summary>
    public static class Settings
    {
        const string P = "ZombieShooter.Opt.";

        public static float MasterVolume = 1f;   // 0..1, scales everything (AudioListener.volume)
        public static float MusicVolume = 1f;    // 0..1, scales the soundtrack on top of master
        public static float Sensitivity = 2f;    // mouse degrees per count
        public static bool InvertY;
        public static int Fov = 75;              // first-person FOV; third person uses Fov - 5
        public static bool LowGraphics;          // no shadows/AO, forward rendering (forced on by -lowgfx)
        public static bool VSync = true;
        public static bool ShowFps;
        public static float Brightness;          // -1..+1 exposure offset added to the post-processing grade

        /// <summary>Read every option from PlayerPrefs (defaults for anything never saved).</summary>
        public static void Load()
        {
            MasterVolume = PlayerPrefs.GetFloat(P + "Master", 1f);
            MusicVolume = PlayerPrefs.GetFloat(P + "Music", 1f);
            Sensitivity = PlayerPrefs.GetFloat(P + "Sens", 2f);
            InvertY = PlayerPrefs.GetInt(P + "InvertY", 0) == 1;
            Fov = PlayerPrefs.GetInt(P + "Fov", 75);
            LowGraphics = PlayerPrefs.GetInt(P + "LowGfx", 0) == 1;
            VSync = PlayerPrefs.GetInt(P + "VSync", 1) == 1;
            ShowFps = PlayerPrefs.GetInt(P + "ShowFps", 0) == 1;
            Brightness = PlayerPrefs.GetFloat(P + "Bright", 0f);
        }

        /// <summary>Write every option. Bot runs (smoke tests) never touch the player's settings.</summary>
        public static void Save()
        {
            if (SmokeTest.Active) return;
            PlayerPrefs.SetFloat(P + "Master", MasterVolume);
            PlayerPrefs.SetFloat(P + "Music", MusicVolume);
            PlayerPrefs.SetFloat(P + "Sens", Sensitivity);
            PlayerPrefs.SetInt(P + "InvertY", InvertY ? 1 : 0);
            PlayerPrefs.SetInt(P + "Fov", Fov);
            PlayerPrefs.SetInt(P + "LowGfx", LowGraphics ? 1 : 0);
            PlayerPrefs.SetInt(P + "VSync", VSync ? 1 : 0);
            PlayerPrefs.SetInt(P + "ShowFps", ShowFps ? 1 : 0);
            PlayerPrefs.SetFloat(P + "Bright", Brightness);
            PlayerPrefs.Save();
        }

        /// <summary>Push the options that take effect instantly (audio, frame pacing, camera, brightness).</summary>
        public static void ApplyLive()
        {
            AudioListener.volume = MasterVolume;
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = VSync ? -1 : 120;   // vsync paces frames itself; otherwise cap at 120
            var player = GameManager.I != null ? GameManager.I.Player : null;
            if (player != null) player.ApplyFov();
            PostFX.SetBrightness(Brightness);
        }

        // ------------------------------------------------------------------ display

        /// <summary>Distinct window sizes the monitor supports, smallest first (refresh rates collapsed).</summary>
        public static List<Vector2Int> Resolutions()
        {
            var list = Screen.resolutions.Select(r => new Vector2Int(r.width, r.height))
                                         .Where(r => r.x >= 800 && r.y >= 600)
                                         .Distinct().OrderBy(r => r.x * r.y).ToList();
            var cur = new Vector2Int(Screen.width, Screen.height);
            if (!list.Contains(cur)) { list.Add(cur); list = list.OrderBy(r => r.x * r.y).ToList(); }
            return list;
        }

        /// <summary>Step the resolution up/down the supported list, keeping the current window mode.</summary>
        public static void StepResolution(int delta)
        {
            var list = Resolutions();
            int i = list.IndexOf(new Vector2Int(Screen.width, Screen.height));
            int n = Mathf.Clamp(i + delta, 0, list.Count - 1);
            if (n == i) return;
            Screen.SetResolution(list[n].x, list[n].y, Screen.fullScreenMode);
        }

        public static void ToggleFullscreen()
        {
            if (Screen.fullScreenMode == FullScreenMode.Windowed)
            {
                // Borderless fullscreen at the desktop's native size.
                var native = Screen.currentResolution;
                Screen.SetResolution(native.width, native.height, FullScreenMode.FullScreenWindow);
            }
            else Screen.SetResolution(Mathf.Min(1600, Screen.width), Mathf.Min(900, Screen.height), FullScreenMode.Windowed);
        }
    }
}
