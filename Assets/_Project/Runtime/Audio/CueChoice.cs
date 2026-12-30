using System;

namespace ChairliftCo.Runtime.Audio
{
    /// <summary>
    /// What is heard of everything that is asked for: one cue at a time, the weightiest of its moment, and none so soon after itself that it
    /// would rattle. It counts time and plays nothing.
    /// </summary>
    public sealed class CueChoice
    {
        /// <summary>Seconds in which one press of the player's does all it does. What weighs less than the cue just heard belongs to that.</summary>
        public const double Moment = 0.07;

        readonly bool[] _asked = new bool[Cues.Count];
        readonly double[] _heard = new double[Cues.Count];
        Cue _last;
        double _lastAt = double.NegativeInfinity, _tuneUntil = double.NegativeInfinity;
        int _step;
        bool _any;

        public CueChoice() => Array.Fill(_heard, double.NegativeInfinity);

        /// <param name="step">Which note of a row it is, see <see cref="Cues.Pitch"/>; 0 for the cue as it is.</param>
        public void Ask(Cue cue, int step = 0)
        {
            _any = _asked[(int)cue] = true;
            _step = step;
        }

        /// <summary>The cue to be heard at a time (seconds, never going back), or null. What was asked for until now is settled with this.</summary>
        public Cue? Next(double now, out int step)
        {
            step = _step;
            if (!_any) return null;
            Cue? next = null;
            for (int i = _asked.Length - 1; i >= 0; i--)
            {
                if (_asked[i] && next == null && MayBeHeard((Cue)i, now)) next = (Cue)i;
                _asked[i] = false;
            }

            _any = false;
            if (next is Cue cue) (_heard[(int)cue], _last, _lastAt) = (now, cue, now);
            return next;
        }

        /// <summary>A tune is being played for so long: news wait outside.</summary>
        public void Hush(double until) => _tuneUntil = until;

        bool MayBeHeard(Cue cue, double now) =>
            now - _heard[(int)cue] >= Cues.Rest(cue) && !(now - _lastAt < Moment && cue <= _last) && !(Cues.IsNews(cue) && now < _tuneUntil);
    }
}
