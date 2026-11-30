using UnityEngine;

namespace RoadOfTheOldKing.UI
{
    // Accessibility scales for screen effects: 1 = full, 0 = off. Every flash, vignette and camera kick reads the
    // runtime values; the settings page saves the player's choice (outside the save slot) and loads it at start.
    public static class FeedbackSettings
    {
        private const string FlashKey = "RoadOfTheOldKing.Settings.FlashScale", ShakeKey = "RoadOfTheOldKing.Settings.ShakeScale";
        public static float FlashScale = 1f;
        public static float ShakeScale = 1f;

        public static void SetFlash(float scale) => FlashScale = Save(FlashKey, scale);
        public static void SetShake(float scale) => ShakeScale = Save(ShakeKey, scale);

        // Reduce motion (29 Nov, for players sensitive to motion): the camera keeps still of its own accord (no look-ahead,
        // sprint zoom or fight lean), trees sway less, water glints drift less often and no leaves blow.
        private const string MotionKey = "RoadOfTheOldKing.Settings.ReduceMotion";
        private static readonly int CalmId = Shader.PropertyToID("_TreeWindCalm");
        public static bool ReduceMotion { get; private set; }

        public static void SetReduceMotion(bool on)
        {
            ReduceMotion = on;
            PlayerPrefs.SetInt(MotionKey, on ? 1 : 0);
            PlayerPrefs.Save();
            Shader.SetGlobalFloat(CalmId, on ? 1f : 0f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            FlashScale = Mathf.Clamp01(PlayerPrefs.GetFloat(FlashKey, 1f));
            ShakeScale = Mathf.Clamp01(PlayerPrefs.GetFloat(ShakeKey, 1f));
            ReduceMotion = PlayerPrefs.GetInt(MotionKey, 0) == 1;
            Shader.SetGlobalFloat(CalmId, ReduceMotion ? 1f : 0f);
        }

        private static float Save(string key, float scale)
        {
            scale = Mathf.Clamp01(scale);
            PlayerPrefs.SetFloat(key, scale);
            PlayerPrefs.Save();
            return scale;
        }
    }

    // Master volume on the listener and one volume per mixer channel, outside the save slot like the other settings.
    public static class SoundSettings
    {
        private const string VolumeKey = "RoadOfTheOldKing.Settings.Volume";
        private static readonly string[] ChannelKeys =
            { "RoadOfTheOldKing.Settings.MusicVolume", "RoadOfTheOldKing.Settings.AmbienceVolume", "RoadOfTheOldKing.Settings.EffectsVolume" };
        public static float Volume => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));

        public static void SetVolume(float volume)
        {
            PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(volume));
            PlayerPrefs.Save();
            AudioListener.volume = Volume;
        }

        public static float ChannelVolume(Audio.AudioChannel channel) => Mathf.Clamp01(PlayerPrefs.GetFloat(ChannelKeys[(int)channel], 1f));

        public static void SetChannelVolume(Audio.AudioChannel channel, float volume)
        {
            PlayerPrefs.SetFloat(ChannelKeys[(int)channel], Mathf.Clamp01(volume));
            PlayerPrefs.Save();
            Audio.AudioChannels.SetVolume(channel, ChannelVolume(channel));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            AudioListener.volume = Volume;
            // A mixer ignores SetFloat before its first frame, so the channel volumes go on from a Start.
            var host = new GameObject("Sound settings") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(host);
            host.AddComponent<ChannelVolumesOnStart>();
        }

        private sealed class ChannelVolumesOnStart : MonoBehaviour
        {
            private void Start()
            {
                foreach (Audio.AudioChannel channel in System.Enum.GetValues(typeof(Audio.AudioChannel)))
                    Audio.AudioChannels.SetVolume(channel, ChannelVolume(channel));
                Destroy(gameObject);
            }
        }
    }
}
