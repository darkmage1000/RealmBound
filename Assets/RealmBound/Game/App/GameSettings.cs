using UnityEngine;

namespace RealmBound.Game.App
{
    public enum PerfProfile { BatterySaver, Balanced, Performance, Ultra }

    /// <summary>Device-local settings (PlayerPrefs). World data lives in the portable save file instead.</summary>
    public static class GameSettings
    {
        public static PerfProfile Profile
        {
            get => (PerfProfile)PlayerPrefs.GetInt("rb.profile", Application.isMobilePlatform ? (int)PerfProfile.Balanced : (int)PerfProfile.Ultra);
            set => PlayerPrefs.SetInt("rb.profile", (int)value);
        }
        public static float UiScale { get => PlayerPrefs.GetFloat("rb.ui", Application.isMobilePlatform ? 1.25f : 1f); set => PlayerPrefs.SetFloat("rb.ui", value); }
        public static float Music { get => PlayerPrefs.GetFloat("rb.music", 0.35f); set => PlayerPrefs.SetFloat("rb.music", value); }
        public static float Sound { get => PlayerPrefs.GetFloat("rb.sfx", 0.7f); set => PlayerPrefs.SetFloat("rb.sfx", value); }
        public static bool AutoPerf { get => PlayerPrefs.GetInt("rb.autoperf", 1) == 1; set => PlayerPrefs.SetInt("rb.autoperf", value ? 1 : 0); }
        public static bool ShowJoystick { get => PlayerPrefs.GetInt("rb.joy", Application.isMobilePlatform ? 1 : 0) == 1; set => PlayerPrefs.SetInt("rb.joy", value ? 1 : 0); }
        public static string LastWorldFile { get => PlayerPrefs.GetString("rb.lastworld", ""); set => PlayerPrefs.SetString("rb.lastworld", value); }
        public static int LastServer { get => PlayerPrefs.GetInt("rb.lastserver", 1); set => PlayerPrefs.SetInt("rb.lastserver", value); }

        public struct ProfileValues
        {
            public int Fps; public float RenderRadius; public int MaxAdventurers; public int MaxMonsters; public float ShadowDistance; public bool Shadows; public float LodBias; public float SimBudgetMs;
        }

        public static ProfileValues Values(PerfProfile p)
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
