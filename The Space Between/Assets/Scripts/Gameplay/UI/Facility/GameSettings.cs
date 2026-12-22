using UnityEngine;
using UnityEngine.InputSystem;

namespace TheSpaceBetween
{
    /// <summary>The volume groups the settings control. Each AudioSource joins one with an AudioChannel.</summary>
    public enum AudioChannelKind
    {
        Effects,
        Ambience,
        Music
    }

    /// <summary>
    /// The player's display and audio settings, kept in PlayerPrefs and applied to Unity's own systems: the screen,
    /// the quality level, VSync, the AudioListener (master) and the AudioChannel groups. Nothing here is shown on screen;
    /// the Settings screen reads and changes these values.
    /// </summary>
    public static class GameSettings
    {
        private const string Prefix = "TheSpaceBetween.Settings.";

        // Raised when old saved values need a second look. Version 1: a master volume of 0 is the player's own choice.
        private const int SavedVersion = 1;

        private static bool loaded;
        private static int width;
        private static int height;
        private static bool fullscreen;
        private static bool vSync;
        private static int quality;
        private static float master;
        private static float effects;
        private static float ambience;
        private static float music;
        private static int jumpKey = -1;

        /// <summary>The keyboard keys jump can be on, in the order the Settings screen offers them.</summary>
        public static readonly string[] JumpKeyNames = { "W", "SPACE" };
        private static readonly string[] JumpKeyPaths = { "<Keyboard>/w", "<Keyboard>/space" };

        public static int Width { get { Load(); return width; } }
        public static int Height { get { Load(); return height; } }

        public static bool Fullscreen
        {
            get { Load(); return fullscreen; }
            set { Load(); fullscreen = value; ApplyDisplay(); }
        }

        public static bool VSync
        {
            get { Load(); return vSync; }
            set { Load(); vSync = value; ApplyFrameTiming(); }
        }

        public static int Quality
        {
            get { Load(); return quality; }
            set { Load(); quality = Mathf.Clamp(value, 0, QualitySettings.names.Length - 1); ApplyQuality(); }
        }

        public static float Master
        {
            get { Load(); return master; }
            set { Load(); master = Mathf.Clamp01(value); AudioListener.volume = master; }
        }

        /// <summary>The volume of one group, from 0 to 1.</summary>
        public static float Volume(AudioChannelKind kind)
        {
            Load();
            switch (kind)
            {
                case AudioChannelKind.Ambience: return ambience;
                case AudioChannelKind.Music: return music;
                default: return effects;
            }
        }

        public static void SetVolume(AudioChannelKind kind, float value)
        {
            Load();
            value = Mathf.Clamp01(value);
            switch (kind)
            {
                case AudioChannelKind.Ambience: ambience = value; break;
                case AudioChannelKind.Music: music = value; break;
                default: effects = value; break;
            }

            AudioChannel.RefreshAll();
        }

        public static void SetResolution(int newWidth, int newHeight)
        {
            Load();
            width = newWidth;
            height = newHeight;
            ApplyDisplay();
        }

        /// <summary>
        /// The keyboard key for jump: 0 W, 1 Space. Until it is chosen in Settings the player keeps the key it was built
        /// with, and this reports that key. Changing it rebinds every player in the scene at once. Remembered in a build;
        /// in the Editor only until Play Mode stops.
        /// </summary>
        public static int JumpKey
        {
            get
            {
                Load();
                if (jumpKey >= 0)
                {
                    return jumpKey;
                }

                PlaceholderPlayerController player = Object.FindAnyObjectByType<PlaceholderPlayerController>();
                int index = player != null ? KeyboardBinding(player.JumpAction) : -1;
                return index >= 0 && player.JumpAction.bindings[index].effectivePath.ToLowerInvariant().Contains("space") ? 1 : 0;
            }
            set
            {
                Load();
                jumpKey = Mathf.Clamp(value, 0, JumpKeyPaths.Length - 1);
                foreach (PlaceholderPlayerController player in Object.FindObjectsByType<PlaceholderPlayerController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    ApplyJumpKey(player.JumpAction);
                }
            }
        }

        /// <summary>Puts the chosen jump key on a player's jump action. Nothing changes until a key has been chosen.</summary>
        public static void ApplyJumpKey(InputAction jump)
        {
            Load();
            int index = jump != null ? KeyboardBinding(jump) : -1;
            if (jumpKey >= 0 && index >= 0)
            {
                jump.ApplyBindingOverride(index, JumpKeyPaths[jumpKey]);
            }
        }

        // The jump action's keyboard binding, the one the setting changes.
        private static int KeyboardBinding(InputAction action)
        {
            for (int i = 0; i < action.bindings.Count; i++)
            {
                if (!action.bindings[i].isComposite && action.bindings[i].path.StartsWith("<Keyboard>"))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Applies every setting. The Facility UI calls it once a scene has started.</summary>
        public static void ApplyAll()
        {
            Load();
            ApplyQuality();
            ApplyDisplay();
            AudioListener.volume = master;
            AudioChannel.RefreshAll();
        }

        public static void Save()
        {
            Load();
            PlayerPrefs.SetInt(Prefix + "Width", width);
            PlayerPrefs.SetInt(Prefix + "Height", height);
            PlayerPrefs.SetInt(Prefix + "Fullscreen", fullscreen ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "VSync", vSync ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "Quality", quality);
            PlayerPrefs.SetInt(Prefix + "Version", SavedVersion);
            PlayerPrefs.SetFloat(Prefix + "Master", master);
            PlayerPrefs.SetFloat(Prefix + "Effects", effects);
            PlayerPrefs.SetFloat(Prefix + "Ambience", ambience);
            PlayerPrefs.SetFloat(Prefix + "Music", music);
            if (jumpKey >= 0 && !Application.isEditor)
            {
                PlayerPrefs.SetInt(Prefix + "JumpKey", jumpKey);
            }

            PlayerPrefs.Save();
        }

        // Defaults are what the game does today: the current screen and quality, and VSync off, because the playtest
        // runs at a capped 60 frames per second on every computer.
        private static void Load()
        {
            if (loaded)
            {
                return;
            }

            Resolution current = Screen.currentResolution;
            width = PlayerPrefs.GetInt(Prefix + "Width", Screen.fullScreen ? current.width : Screen.width);
            height = PlayerPrefs.GetInt(Prefix + "Height", Screen.fullScreen ? current.height : Screen.height);
            fullscreen = PlayerPrefs.GetInt(Prefix + "Fullscreen", Screen.fullScreen ? 1 : 0) == 1;
            vSync = PlayerPrefs.GetInt(Prefix + "VSync", 0) == 1;
            quality = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Quality", QualitySettings.GetQualityLevel()), 0, QualitySettings.names.Length - 1);
            master = PlayerPrefs.GetFloat(Prefix + "Master", 1f);

            // Before version 1 a second click on Settings could land on the slider under it and leave the game silent, so a
            // zero from then is not trusted: the game starts at full volume once. From now on a zero stays a zero.
            if (master <= 0f && PlayerPrefs.GetInt(Prefix + "Version", 0) < SavedVersion)
            {
                master = 1f;
            }

            effects = PlayerPrefs.GetFloat(Prefix + "Effects", 1f);
            ambience = PlayerPrefs.GetFloat(Prefix + "Ambience", 0.7f);
            music = PlayerPrefs.GetFloat(Prefix + "Music", 0.6f);
            // In a build the chosen jump key is remembered. In the Editor it lasts for one Play Mode session only, so the
            // tests, which press the prefab's own key, are never changed by a key picked while playing in the Editor.
            jumpKey = Application.isEditor ? -1 : PlayerPrefs.GetInt(Prefix + "JumpKey", -1);

            // Last, so a load that is interrupted is tried again instead of leaving every volume at zero.
            loaded = true;
        }

        /// <summary>
        /// Forgets a jump key chosen in this Editor session, so players keep the key they were built with. In a build the
        /// saved choice is kept. Used by tests after changing the key.
        /// </summary>
        public static void UseBuiltInJumpKey()
        {
            if (!Application.isEditor)
            {
                return;
            }

            Load();
            jumpKey = -1;
            foreach (PlaceholderPlayerController player in Object.FindObjectsByType<PlaceholderPlayerController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                player.JumpAction.RemoveAllBindingOverrides();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void StartEditorSessionWithTheBuiltInJumpKey()
        {
            if (Application.isEditor)
            {
                jumpKey = -1;
            }
        }

        // The Editor's Game view has no real screen mode, so the screen is only changed in a build.
        private static void ApplyDisplay()
        {
            if (Application.isEditor)
            {
                return;
            }

            Screen.SetResolution(width, height, fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed);
        }

        // Changing the quality level resets VSync, so the frame timing is applied after it.
        private static void ApplyQuality()
        {
            if (QualitySettings.GetQualityLevel() != quality)
            {
                QualitySettings.SetQualityLevel(quality, true);
            }

            ApplyFrameTiming();
        }

        // With VSync on, Unity ignores the playtest's frame rate cap and follows the monitor instead.
        private static void ApplyFrameTiming()
        {
            QualitySettings.vSyncCount = vSync ? 1 : 0;
        }
    }
}
