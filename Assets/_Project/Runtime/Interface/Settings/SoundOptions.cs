using ChairliftCo.Runtime.Audio;
using UnityEngine;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>How loud the player wants the game on this computer (14.6): all of it, the music, and the sounds of buttons and of what happens.</summary>
    public sealed class SoundOptions
    {
        public const int Step = 10, Loudest = 100, UsualMusic = 70, UsualCues = 80;

        const string AllKey = "sound.all", MusicKey = "sound.music", CuesKey = "sound.effects";

        readonly GameSound _sound;

        /// <param name="sound">Null in a scene without sound.</param>
        public SoundOptions(GameSound sound)
        {
            _sound = sound;
            Apply();
        }

        /// <summary>Percent, for everything.</summary>
        public int All { get => Get(AllKey, Loudest); set => Set(AllKey, value); }

        /// <summary>Percent of that for the music.</summary>
        public int Music { get => Get(MusicKey, UsualMusic); set => Set(MusicKey, value); }

        /// <summary>And for the cues.</summary>
        public int Cues { get => Get(CuesKey, UsualCues); set => Set(CuesKey, value); }

        public void Reset()
        {
            All = Loudest;
            Music = UsualMusic;
            Cues = UsualCues;
        }

        static int Clamp(int percent) => Mathf.Clamp(Mathf.RoundToInt(percent / (float)Step) * Step, 0, Loudest);
        static int Get(string key, int usual) => Clamp(PlayerPrefs.GetInt(key, usual));

        void Set(string key, int value)
        {
            PlayerPrefs.SetInt(key, Clamp(value));
            Apply();
        }

        void Apply()
        {
            if (_sound == null) return;
            _sound.MusicVolume = All * Music / 10_000f;
            _sound.CueVolume = All * Cues / 10_000f;
        }
    }
}
