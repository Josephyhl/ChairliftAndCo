using System;
using System.Collections.Generic;
using ChairliftCo.Core.Languages;
using UnityEngine;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// How the player wants the interface: its language, its size, full screen or a window, and the readouts for development. Sizes are for a
    /// screen of <see cref="DrawnWidth"/> × <see cref="DrawnHeight"/> and follow the window. They stay readable in a small one, and
    /// never get so large for it that panels cover each other.
    /// </summary>
    public sealed class UiOptions
    {
        public const int Smallest = 80, Largest = 130;

        /// <summary>The screen that everything is laid out for, in pixels.</summary>
        public const int DrawnWidth = 1920, DrawnHeight = 1080;

        /// <summary>Panels are not drawn smaller than this share of their size on a 1920 × 1080 screen while there is room for them.</summary>
        public const float LeastScale = 0.6f;

        /// <summary>Where the player's language is kept on this computer.</summary>
        public const string LanguageKey = "ui.language";

        const string SizeKey = "ui.size", CalmKey = "ui.reducedMotion", LivingKey = "title.moving";

        /// <summary>The languages of the game, each with its own name for itself and the sign it is kept by.</summary>
        public static readonly IReadOnlyList<(Language Language, string Name, string Sign)> Languages = new[]
        {
            (Language.English, "English", "en"),
            (Language.SimplifiedChinese, "简体中文", "zh-Hans"),
        };

        readonly PanelSettings _panel;
        readonly Action<bool> _showReadouts;
        int _size;
        bool _readouts;

        /// <param name="showReadouts">Shows and hides the readouts for development; null in a release, which has none.</param>
        public UiOptions(PanelSettings panel, Action<bool> showReadouts)
        {
            _panel = panel;
            _showReadouts = showReadouts;
            _size = Clamp(PlayerPrefs.GetInt(SizeKey, 100));
            Speech.Speak(Chosen());
        }

        /// <summary>
        /// Set, the game begins in this language whatever was chosen or the computer speaks, and what is chosen is not kept. For tests, which read
        /// what the game says and leave the player's choice alone.
        /// </summary>
        public static Language? Pinned { get; set; }

        /// <summary>What the game speaks: what was chosen on this computer, and before that the computer's own language if the game has it. The screen that shows puts itself up anew when it changes.</summary>
        public Language Language
        {
            get => Speech.Spoken;
            set
            {
                if (Pinned.HasValue) Pinned = value;
                else
                    foreach (var l in Languages)
                        if (l.Language == value) PlayerPrefs.SetString(LanguageKey, l.Sign);
                Speech.Speak(value);
            }
        }

        static Language Chosen()
        {
            if (Pinned.HasValue) return Pinned.Value;
            string sign = PlayerPrefs.GetString(LanguageKey, "");
            foreach (var l in Languages)
                if (l.Sign == sign) return l.Language;
            return Application.systemLanguage is SystemLanguage.Chinese or SystemLanguage.ChineseSimplified or SystemLanguage.ChineseTraditional ? Language.SimplifiedChinese : Language.English;
        }

        /// <summary>How the picture is made, and how the camera is steered.</summary>
        public GraphicsOptions Graphics { get; } = new GraphicsOptions();

        public CameraOptions Camera { get; set; } = new CameraOptions(null);

        /// <summary>How loud the music and the sounds are.</summary>
        public SoundOptions Sound { get; set; } = new SoundOptions(null);

        /// <summary>Percent of the normal size.</summary>
        public int Size
        {
            get => _size;
            set
            {
                value = Clamp(value);
                if (value == _size) return;
                _size = value;
                PlayerPrefs.SetInt(SizeKey, value);
            }
        }

        /// <summary>The game starts in full screen. A window gets four fifths of the screen, counted in the screen's own pixels: a number of pixels that fills one screen is a stamp on a finer one.</summary>
        public bool FullScreen
        {
            get => Screen.fullScreen;
            set
            {
                var most = Screen.currentResolution;
                if (value) Screen.SetResolution(most.width, most.height, FullScreenMode.FullScreenWindow);
                else Screen.SetResolution(most.width * 4 / 5, most.height * 4 / 5, FullScreenMode.Windowed);
            }
        }

        /// <summary>Nothing moves that need not: panels come at once and the mountain behind the title stands still.</summary>
        public bool ReducedMotion
        {
            get => PlayerPrefs.GetInt(CalmKey, 0) != 0;
            set => PlayerPrefs.SetInt(CalmKey, value ? 1 : 0);
        }

        /// <summary>The mountain behind the title is alive; it stands still with <see cref="ReducedMotion"/> whatever this says.</summary>
        public bool MovingBackground
        {
            get => PlayerPrefs.GetInt(LivingKey, 1) != 0;
            set => PlayerPrefs.SetInt(LivingKey, value ? 1 : 0);
        }

        /// <summary>Everything as it is when the game is new, but for the language and the size of the window.</summary>
        public void Reset()
        {
            Size = 100;
            ReducedMotion = false;
            MovingBackground = true;
            Graphics.Quality = 2;
            Graphics.Shadows = 3;
            Graphics.Weather = Graphics.Sync = true;
            Graphics.Limit = 1;
            Camera.Speed = Camera.Zoom = 100;
            Camera.ZoomTurned = Camera.TiltTurned = false;
            Sound.Reset();
        }

        public bool HasReadouts => _showReadouts != null;

        public bool Readouts
        {
            get => _readouts;
            set
            {
                _readouts = value;
                _showReadouts(value);
            }
        }

        public static int Clamp(int size) => Mathf.Clamp(Mathf.RoundToInt(size / 10f) * 10, Smallest, Largest);

        /// <summary>The factor on top of the one that fits 1920 × 1080 into a window of this size.</summary>
        public static float Factor(int size, float width, float height)
        {
            float fit = Mathf.Min(width / DrawnWidth, height / DrawnHeight);
            return fit > 0f ? Mathf.Clamp(LeastScale / fit, size / 100f, Largest / 100f) : 1f;
        }

        /// <summary>Keeps the size right while the window changes.</summary>
        public void Step(float width, float height)
        {
            if (_panel == null || width < 1f || height < 1f) return;
            float factor = Factor(_size, width, height);
            if (Mathf.Abs(_panel.scale - factor) > 0.001f) _panel.scale = factor;
        }
    }
}
