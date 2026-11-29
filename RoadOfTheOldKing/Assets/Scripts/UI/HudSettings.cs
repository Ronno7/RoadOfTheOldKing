using UnityEngine;

namespace RoadOfTheOldKing.UI
{
    // Player HUD preferences, kept in PlayerPrefs apart from the save slot (a new run keeps them).
    // AlwaysShowVitals: health, stamina and flask meters stay in the corner instead of appearing
    // only when relevant (stamina otherwise shows as the arc over the hero during combat).
    public static class HudSettings
    {
        private const string AlwaysShowVitalsKey = "RoadOfTheOldKing.Settings.AlwaysShowVitals";

        public static bool AlwaysShowVitals
        {
            get => PlayerPrefs.GetInt(AlwaysShowVitalsKey, 0) == 1;
            set { PlayerPrefs.SetInt(AlwaysShowVitalsKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }
    }

    // Interface sizes (user, 28 Nov: "text and hud first" of the accessibility ideas). HUD size scales the HUD panel
    // (vitals, prompts, notices, the boss bar); Text size scales the menu panel (menus, signs, dialogue, the defeat screen,
    // the title). The steps keep the pixel font on whole screen pixels at 1080p, where the panels draw two screen pixels
    // to a reference pixel. World-space bars and the awareness mark keep their size. The panel settings are shared assets,
    // so in the editor their scale is put back when Play stops and a choice never changes the asset.
    public static class InterfaceScale
    {
        public static readonly string[] HudNames = { "Normal", "Large", "Larger" }, TextNames = { "Normal", "Large" };
        private static readonly float[] HudSteps = { 1f, 1.25f, 1.5f }, TextSteps = { 1f, 1.25f };
        private const string HudKey = "RoadOfTheOldKing.Settings.HudSize", TextKey = "RoadOfTheOldKing.Settings.TextSize";
        private static readonly System.Collections.Generic.Dictionary<UnityEngine.UIElements.PanelSettings, float> original =
            new System.Collections.Generic.Dictionary<UnityEngine.UIElements.PanelSettings, float>();

        public static int Hud
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(HudKey, 0), 0, HudSteps.Length - 1);
            set { PlayerPrefs.SetInt(HudKey, Mathf.Clamp(value, 0, HudSteps.Length - 1)); PlayerPrefs.Save(); Apply(); }
        }

        public static int Text
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(TextKey, 0), 0, TextSteps.Length - 1);
            set { PlayerPrefs.SetInt(TextKey, Mathf.Clamp(value, 0, TextSteps.Length - 1)); PlayerPrefs.Save(); Apply(); }
        }

        // Every loaded panel settings asset by name: the shared HUD and menu panels, not runtime copies.
        public static void Apply()
        {
            foreach (var panel in Resources.FindObjectsOfTypeAll<UnityEngine.UIElements.PanelSettings>())
            {
                if (panel == null) continue;
                if (panel.name == "HudPanel") Set(panel, HudSteps[Hud]);
                else if (panel.name == "PauseMenuPanel") Set(panel, TextSteps[Text]);
            }
        }

        private static void Set(UnityEngine.UIElements.PanelSettings panel, float step)
        {
            if (!original.TryGetValue(panel, out float scale)) original[panel] = scale = panel.scale;
            panel.scale = scale * step;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic() => original.Clear();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            Apply();
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, __) => Apply();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged += Restore;
#endif
        }

#if UNITY_EDITOR
        private static void Restore(UnityEditor.PlayModeStateChange change)
        {
            if (change != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
            foreach (var entry in original) if (entry.Key != null) entry.Key.scale = entry.Value;
            original.Clear();
            UnityEditor.EditorApplication.playModeStateChanged -= Restore;
        }
#endif
    }
}
