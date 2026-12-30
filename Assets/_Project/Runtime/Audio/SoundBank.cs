using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ChairliftCo.Runtime.Audio
{
    /// <summary>
    /// The files of the music and the sounds. The editor's setup puts them in from their folders; a cue finds its takes by their names, so that
    /// nothing here has to change when the list of cues does.
    /// </summary>
    public sealed class SoundBank : ScriptableObject
    {
        [SerializeField] AudioClip[] title = Array.Empty<AudioClip>();
        [SerializeField] AudioClip[] planning = Array.Empty<AudioClip>();
        [SerializeField] AudioClip[] day = Array.Empty<AudioClip>();
        [SerializeField] AudioClip[] night = Array.Empty<AudioClip>();
        [SerializeField] AudioClip[] effects = Array.Empty<AudioClip>();

        [NonSerialized] Dictionary<Cue, AudioClip[]> _takes;

        /// <summary>The pieces for a mood.</summary>
        public IReadOnlyList<AudioClip> Of(Mood mood) => mood switch
        {
            Mood.Title => title,
            Mood.Planning => planning,
            Mood.Day => day,
            _ => night,
        };

        /// <summary>The takes of a cue; none for one without a file.</summary>
        public IReadOnlyList<AudioClip> Of(Cue cue)
        {
            _takes ??= effects.Where(e => e != null && Cues.Of(e.name).HasValue).GroupBy(e => Cues.Of(e.name).Value).ToDictionary(g => g.Key, g => g.ToArray());
            return _takes.TryGetValue(cue, out var takes) ? takes : Array.Empty<AudioClip>();
        }

        /// <summary>Puts other files in; false when these are the ones it has.</summary>
        public bool Fill(Func<Mood, AudioClip[]> music, AudioClip[] sounds)
        {
            var now = new[] { title, planning, day, night, effects };
            var next = new[] { music(Mood.Title), music(Mood.Planning), music(Mood.Day), music(Mood.Night), sounds };
            if (now.Zip(next, (a, b) => a.SequenceEqual(b)).All(same => same)) return false;
            (title, planning, day, night, effects) = (next[0], next[1], next[2], next[3], next[4]);
            _takes = null;
            return true;
        }
    }
}
