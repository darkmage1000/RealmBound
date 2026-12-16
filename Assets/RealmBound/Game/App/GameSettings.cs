using UnityEngine;

namespace RealmBound.Game.App
{
    public enum PerfProfile { BatterySaver, Balanced, Performance, Ultra }

    /// <summary>Device-local settings (PlayerPrefs). World data lives in the portable save file instead.</summary>
    public static class GameSettings
    {
        /// <summary>A profile used for this run only (the developer benchmark); never saved.</summary>
        public static PerfProfile? Override;
        public static PerfProfile Profile
        {
            get => Override ?? (PerfProfile)PlayerPrefs.GetInt("rb.profile", Application.isMobilePlatform ? (int)PerfProfile.Balanced : (int)PerfProfile.Ultra);
            set => PlayerPrefs.SetInt("rb.profile", (int)value);
        }
        public static float UiScale { get => PlayerPrefs.GetFloat("rb.ui", Application.isMobilePlatform ? 1.25f : 1f); set => PlayerPrefs.SetFloat("rb.ui", value); }
        public static float Music { get => PlayerPrefs.GetFloat("rb.music", 0.35f); set => PlayerPrefs.SetFloat("rb.music", value); }
        public static float Sound { get => PlayerPrefs.GetFloat("rb.sfx", 0.7f); set => PlayerPrefs.SetFloat("rb.sfx", value); }
        /// <summary>Phones: keep copies of your realm in Downloads, where uninstalling the game doesn't delete them.</summary>
        public static bool DownloadsCopy { get => PlayerPrefs.GetInt("rb.downloadscopy", 1) == 1; set => PlayerPrefs.SetInt("rb.downloadscopy", value ? 1 : 0); }
        public static bool AutoPerf { get => PlayerPrefs.GetInt("rb.autoperf", 1) == 1; set => PlayerPrefs.SetInt("rb.autoperf", value ? 1 : 0); }
        /// <summary>A frame-rate readout at the top of the screen (Settings, for checking how smoothly the game runs).</summary>
        public static bool ShowFps { get => PlayerPrefs.GetInt("rb.fps", 0) == 1; set => PlayerPrefs.SetInt("rb.fps", value ? 1 : 0); }
        public static bool ShowJoystick { get => PlayerPrefs.GetInt("rb.joy", Application.isMobilePlatform ? 1 : 0) == 1; set => PlayerPrefs.SetInt("rb.joy", value ? 1 : 0); }
        public static string LastWorldFile { get => PlayerPrefs.GetString("rb.lastworld", ""); set => PlayerPrefs.SetString("rb.lastworld", value); }
        public static int LastServer { get => PlayerPrefs.GetInt("rb.lastserver", 1); set => PlayerPrefs.SetInt("rb.lastserver", value); }

        /// <summary>A profile's name in plain words (for buttons).</summary>
        public static string ProfileName(PerfProfile p) => p switch
        {
            PerfProfile.BatterySaver => "Battery saver",
            PerfProfile.Balanced => "Balanced",
            PerfProfile.Performance => "Smooth",
            _ => "Best looking",
        };

        public struct ProfileValues
        {
            public int Fps; public float RenderRadius; public int MaxAdventurers; public int MaxMonsters; public float ShadowDistance; public bool Shadows; public float LodBias; public float SimBudgetMs;
        }

        /// <summary>
        /// The frame rate a profile really runs at. Phones only show whole fractions of the screen's refresh rate
        /// (120 Hz: 120, 60, 40, 30), so a 45 fps target on a 120 Hz phone used to land on 40 with uneven pacing.
        /// On phones this picks the smallest such fraction at or above the profile's target; -1 means uncapped (vsync).
        /// </summary>
        public static int PacedFps(int fps)
        {
            if (fps < 0 || !Application.isMobilePlatform) return fps;
            float hz = (float)Screen.currentResolution.refreshRateRatio.value;
            if (hz < 30f) return fps;
            int best = Mathf.RoundToInt(hz);
            for (int n = 2; n <= 8; n++) { float f = hz / n; if (f + 0.5f < fps) break; best = Mathf.RoundToInt(f); }
            return best;
        }

        public static ProfileValues Values(PerfProfile p)
        {
            var v = Raw(p); v.Fps = PacedFps(v.Fps); return v;
        }

        static ProfileValues Raw(PerfProfile p)
        {
            switch (p)
            {
                case PerfProfile.BatterySaver: return new ProfileValues { Fps = 30, RenderRadius = 45, MaxAdventurers = 15, MaxMonsters = 20, ShadowDistance = 0, Shadows = false, LodBias = 0.6f, SimBudgetMs = 3 };
                case PerfProfile.Balanced: return new ProfileValues { Fps = 45, RenderRadius = 60, MaxAdventurers = 35, MaxMonsters = 35, ShadowDistance = 40, Shadows = true, LodBias = 1f, SimBudgetMs = 5 };
                case PerfProfile.Performance: return new ProfileValues { Fps = 60, RenderRadius = 80, MaxAdventurers = 70, MaxMonsters = 50, ShadowDistance = 70, Shadows = true, LodBias = 1.5f, SimBudgetMs = 8 };
                default: return new ProfileValues { Fps = -1, RenderRadius = 110, MaxAdventurers = 150, MaxMonsters = 80, ShadowDistance = 110, Shadows = true, LodBias = 2f, SimBudgetMs = 12 };
            }
        }
    }
}
