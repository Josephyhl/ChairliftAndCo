using System;
using System.Collections.Generic;
using UnityEngine;

namespace ChairliftCo.Runtime.Audio
{
    /// <summary>What the music goes with.</summary>
    public enum Mood
    {
        Title,

        /// <summary>The resort is closed: there is time to build and to look at the figures.</summary>
        Planning,

        /// <summary>Guests are on the mountain.</summary>
        Day,

        /// <summary>It is dark, and only the snowcats are out.</summary>
        Night,
    }

    /// <summary>
    /// Which piece of music is played when. A piece is heard to its end, then there is a little quiet, then comes another that has not been heard
    /// for longest. When the mood of the game changes for good the piece fades and one for the new mood follows, but not so soon that a quick day
    /// would tear the music apart. It counts time and plays nothing.
    /// </summary>
    public sealed class MusicProgram
    {
        /// <summary>Seconds a piece is left alone after it has begun, and seconds a new mood has to last before the music goes with it.</summary>
        public const float Least = 90f, Settled = 2f;

        /// <summary>Seconds a piece takes to go when the mood changes, and when there is to be no music at all.</summary>
        public const float FadeSeconds = 2.5f, QuickFadeSeconds = 0.9f;

        /// <summary>Seconds of quiet before the first piece, between the pieces of two moods, and after a piece that was heard out.</summary>
        public const float FirstRest = 1f, ShortRest = 1.2f, LeastRest = 5f, MostRest = 11f;

        readonly Func<Mood, IReadOnlyList<AudioClip>> _pieces;
        readonly System.Random _chance;
        readonly Dictionary<AudioClip, int> _heard = new Dictionary<AudioClip, int>();
        Mood? _asked;
        Mood _of;
        float _since, _rest = FirstRest;
        bool _going, _turned;
        int _count;

        /// <param name="chance">For the order of the pieces only; nothing in the simulation may share it.</param>
        public MusicProgram(Func<Mood, IReadOnlyList<AudioClip>> pieces, System.Random chance)
        {
            _pieces = pieces;
            _chance = chance;
        }

        /// <summary>The piece that is played now; null while it is quiet.</summary>
        public AudioClip Piece { get; private set; }

        /// <summary>Seconds into the piece; whoever plays it knows better and may say so.</summary>
        public float At { get; set; }

        /// <summary>0–1: how much of the piece is left while it fades.</summary>
        public float Level { get; private set; }

        /// <summary>The player has begun something new: the music goes with the next mood even if the piece has only just begun.</summary>
        public void Turn() => _turned = true;

        /// <param name="mood">What the game is like now; null when there is to be no music.</param>
        public void Step(float seconds, Mood? mood)
        {
            _since = mood == _asked ? _since + seconds : 0f;
            _asked = mood;
            if (Piece == null)
            {
                if (mood == null) _rest = Mathf.Max(_rest, FirstRest);
                else if ((_rest -= seconds) <= 0f) Begin(mood.Value);
                return;
            }

            At += seconds;
            _going |= mood == null || mood != _of && _since >= Settled && (_turned || At >= Least);
            if (_going) Level = Mathf.MoveTowards(Level, 0f, seconds / (mood == null ? QuickFadeSeconds : FadeSeconds));
            if (Level > 0f && At < Piece.length) return;
            _rest = _going ? ShortRest : Mathf.Lerp(LeastRest, MostRest, (float)_chance.NextDouble());
            Piece = null;
        }

        void Begin(Mood mood)
        {
            // One of the half that was heard longest ago: never the same twice, and not always the same order either.
            var pieces = new List<AudioClip>(_pieces(mood));
            if (mood == Mood.Day && _of == Mood.Day) pieces.AddRange(_pieces(Mood.Planning)); // a day is long: once it has begun with a piece of its own, the quieter ones are heard in it too
            _rest = LeastRest;
            if (pieces.Count == 0) return;
            for (int i = pieces.Count - 1; i > 0; i--)
            {
                int j = _chance.Next(i + 1);
                (pieces[i], pieces[j]) = (pieces[j], pieces[i]);
            }

            int LastTime(AudioClip piece) => _heard.TryGetValue(piece, out int time) ? time : 0;
            pieces.Sort((a, b) => LastTime(a).CompareTo(LastTime(b)));
            Piece = pieces[_chance.Next(Math.Max(1, pieces.Count / 2))];
            _heard[Piece] = ++_count;
            (_of, At, Level, _going, _turned) = (mood, 0f, 1f, false, false);
        }
    }
}
