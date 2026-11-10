using UnityEngine;

namespace Jamlloween.Core
{
    /// <summary>
    /// The player's settings from the main menu, kept in PlayerPrefs between sessions.
    /// MasterVolume is the ceiling for AudioListener.volume (fades go from 0 up to it, never to 1).
    /// MouseSensitivity multiplies the walker's own mouse speed.
    /// </summary>
    public static class GameSettings
    {
        const string VolumeKey = "settings.volume", MouseKey = "settings.mouse";

        public const float MinMouse = 0.25f, MaxMouse = 3f;

        public static float MasterVolume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));
            set { PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value)); PlayerPrefs.Save(); }
        }

        public static float MouseSensitivity
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(MouseKey, 1f), MinMouse, MaxMouse);
            set { PlayerPrefs.SetFloat(MouseKey, Mathf.Clamp(value, MinMouse, MaxMouse)); PlayerPrefs.Save(); }
        }
    }
}
