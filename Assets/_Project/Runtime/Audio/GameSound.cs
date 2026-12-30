using System;
using System.Collections.Generic;
using UnityEngine;

namespace ChairliftCo.Runtime.Audio
{
    /// <summary>
    /// Plays the music and the sounds of a scene (Step 14.6). The interface tells it the mood and asks it for cues; what is heard of that,
    /// and when, is decided by <see cref="MusicProgram"/> and <see cref="CueChoice"/>. It knows nothing of the resort, and its chance is its own.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(95)] // after everything that asks for a cue in this frame
    [AddComponentMenu("Chairlift & Co./Game Sound")]
    public sealed class GameSound : MonoBehaviour
    {
        const int Voices = 8;

        /// <summary>The music makes room for a tune: how much of it stays, and the seconds it takes to go and to come back.</summary>
        const float Aside = 0.5f, AsideSeconds = 0.15f, BackSeconds = 1.5f;

        /// <summary>News may come again when so much of a tune is over; the rest of it only rings out.</summary>
        const float TuneShare = 0.6f;

        /// <summary>A frame counts for no more than this. While the player is in another program the music stands still.</summary>
        const float LongestFrame = 0.1f;

        [SerializeField] SoundBank bank;

        readonly CueChoice _choice = new CueChoice();
        readonly System.Random _chance = new System.Random();
        readonly Dictionary<Cue, int> _takes = new Dictionary<Cue, int>();
        readonly AudioSource[] _voices = new AudioSource[Voices];
        MusicProgram _program;
        AudioSource _music;
        float _room = 1f, _stopped;
        double _tuneUntil;

        public SoundBank Bank { get => bank; set => bank = value; }

        /// <summary>What the game is like now; null for no music, as behind the curtain.</summary>
        public Mood? Mood { get; set; }

        /// <summary>How loud, 0–1, as the ear counts it: half is about half as loud.</summary>
        public float MusicVolume { get; set; } = 1f;

        /// <summary>The same for the cues.</summary>
        public float CueVolume { get; set; } = 1f;

        /// <summary>The piece of music that is played now; null while it is quiet.</summary>
        public AudioClip Piece => _program?.Piece;

        /// <summary>How loud the music is now, as Unity counts it.</summary>
        public float MusicGain => _music != null ? _music.volume : 0f;

        /// <summary>Raised for every cue that is heard.</summary>
        public event Action<Cue> Played;

        /// <summary>Asks for a cue; whether it is heard is decided at the end of the frame.</summary>
        /// <param name="step">Which note of a row it is, see <see cref="Cues.Pitch"/>; 0 for the cue as it is.</param>
        public void Ask(Cue cue, int step = 0) => _choice.Ask(cue, step);

        void Awake()
        {
            if (Application.isBatchMode) AudioListener.volume = 0f; // tests: nobody listens
            _music = Speaker(gameObject, 0);
            for (int i = 0; i < _voices.Length; i++) _voices[i] = Speaker(gameObject, 64);
        }

        void OnDisable()
        {
            if (_music != null) _music.Stop();
        }

        void LateUpdate()
        {
            if (bank == null) return;
            double now = Time.unscaledTimeAsDouble;
            if (_choice.Next(now, out int step) is Cue cue) Play(cue, step, now);
            foreach (var voice in _voices) voice.volume = Gain(CueVolume);
            PlayMusic(Mathf.Min(Time.unscaledDeltaTime, LongestFrame), now);
        }

        static AudioSource Speaker(GameObject on, int priority)
        {
            var speaker = on.AddComponent<AudioSource>();
            speaker.playOnAwake = false;
            speaker.spatialBlend = 0f;
            speaker.priority = priority;
            return speaker;
        }

        /// <summary>Loudness goes with about the square of the sound's strength.</summary>
        static float Gain(float volume) => volume * volume;

        void Play(Cue cue, int step, double now)
        {
            var clip = Take(cue);
            if (clip == null) return;
            var voice = cue == Cue.Start ? Lasting(clip) : Free();
            voice.clip = clip;
            voice.pitch = Cues.Pitch(step);
            voice.volume = Gain(CueVolume);
            voice.Play();
            if (Cues.IsTune(cue)) _choice.Hush(_tuneUntil = now + TuneShare * clip.length);
            if (cue == Cue.DayOpen) _program?.Turn(); // the day's own music follows on its tune
            Played?.Invoke(cue);
        }

        /// <summary>One of the takes of a cue, but not the one heard last.</summary>
        AudioClip Take(Cue cue)
        {
            var takes = bank.Of(cue);
            if (takes.Count == 0) return null;
            bool heard = _takes.TryGetValue(cue, out int last);
            int next = takes.Count == 1 ? 0 : heard ? (last + 1 + _chance.Next(takes.Count - 1)) % takes.Count : _chance.Next(takes.Count);
            _takes[cue] = next;
            return takes[next];
        }

        /// <summary>A voice that is silent, or else the one nearest to its end: there is least left to cut off.</summary>
        AudioSource Free()
        {
            var best = _voices[0];
            float least = float.PositiveInfinity;
            foreach (var voice in _voices)
            {
                float left = voice.isPlaying ? (voice.clip.length - voice.time) / voice.pitch : 0f;
                if (left >= least) continue;
                least = left;
                best = voice;
            }

            return best;
        }

        /// <summary>The tune a game begins with is still in the air when its scene is gone: it gets an object that stays until it is over.</summary>
        static AudioSource Lasting(AudioClip clip)
        {
            var on = new GameObject("Sound of " + clip.name);
            DontDestroyOnLoad(on);
            Destroy(on, clip.length + 0.5f);
            return Speaker(on, 0);
        }

        void PlayMusic(float seconds, double now)
        {
            _program ??= new MusicProgram(bank.Of, _chance);
            var before = _program.Piece;
            if (_music.isPlaying) _program.At = _music.time; // the piece itself knows best how far it is
            _program.Step(seconds, Mood);
            var piece = _program.Piece;
            _stopped = piece == null || _music.isPlaying ? 0f : _stopped + seconds;
            if (piece != before)
            {
                _music.Stop();
                _music.clip = piece;
                if (piece != null) _music.Play();
            }
            else if (_stopped > 0.5f && piece.length - _program.At > 1f)
            {
                // Other speakers or headphones: Unity stops everything that is playing then.
                _music.time = _program.At;
                _music.Play();
                _stopped = 0f;
            }

            _room = Mathf.MoveTowards(_room, now < _tuneUntil ? Aside : 1f, seconds * (1f - Aside) / (now < _tuneUntil ? AsideSeconds : BackSeconds));
            _music.volume = Gain(MusicVolume) * _program.Level * _room;
        }
    }
}
