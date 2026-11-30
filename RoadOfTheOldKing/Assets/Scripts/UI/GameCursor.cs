using UnityEngine;

namespace RoadOfTheOldKing.UI
{
    // The mouse pointer in the kit's bronze and gold (user, 18 Nov: "custom cursor"), drawn by Tools/Art/UI/ui_kit.py.
    // About the size of the system arrow (user, 29 Nov: "the cursor is pretty large in game compared to normal windows
    // mouse"): two screen pixels per art pixel at 100% display scaling, more as Windows scales up (the display's DPI, else
    // the window's height), always a whole multiple so it stays crisp. Rebuilt when that changes. Showing and hiding it
    // (controller, menus) stays with ActiveInput and HudHider; this only sets its look.
    public static class GameCursor
    {
        private const string ArtPath = "UI/Pointer";
        private static Texture2D art, scaled;
        private static int scale;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatic() { art = scaled = null; scale = 0; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            art = Resources.Load<Texture2D>(ArtPath);
            if (art == null || !art.isReadable) return;
            var host = new GameObject("Game cursor") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(host);
            host.AddComponent<Watcher>();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.playModeStateChanged += Restore;
#endif
        }

        private static void Apply()
        {
            int next = Screen.dpi > 0f ? Mathf.Max(1, Mathf.RoundToInt(1.75f * Screen.dpi / 96f)) : Mathf.Max(1, Screen.height / 540);
            if (next == scale) return;
            scale = next;
            if (scaled != null) Object.Destroy(scaled);
            int w = art.width, h = art.height;
            var source = art.GetPixels32();
            var pixels = new Color32[w * scale * h * scale];
            for (int y = 0; y < h * scale; y++)
                for (int x = 0; x < w * scale; x++)
                    pixels[y * w * scale + x] = source[(y / scale) * w + x / scale];
            scaled = new Texture2D(w * scale, h * scale, TextureFormat.RGBA32, false) { name = "Game cursor", filterMode = FilterMode.Point };
            scaled.SetPixels32(pixels);
            scaled.Apply(false, false);
            // The tip is the art's top-left pixel; the hotspot sits in its middle. Drawn by Unity at its exact size: Windows
            // scales a hardware cursor by the display's DPI, which would resample the pixels.
            Cursor.SetCursor(scaled, new Vector2(scale / 2, scale / 2), CursorMode.ForceSoftware);
        }

        private sealed class Watcher : MonoBehaviour
        {
            private void Update() => Apply();
        }

#if UNITY_EDITOR
        private static void Restore(UnityEditor.PlayModeStateChange change)
        {
            if (change != UnityEditor.PlayModeStateChange.ExitingPlayMode) return;
            Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
            UnityEditor.EditorApplication.playModeStateChanged -= Restore;
        }
#endif
    }
}
