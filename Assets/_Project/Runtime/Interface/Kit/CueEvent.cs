using ChairliftCo.Runtime.Audio;
using UnityEngine.UIElements;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// A part of the interface asks for a sound. It goes to the root of the panel, where whoever plays sounds listens: a button needs to know
    /// nobody for it, and may be gone from the screen by the time it is heard.
    /// </summary>
    public sealed class CueEvent : EventBase<CueEvent>
    {
        public Cue Cue { get; private set; }

        /// <summary>Which note of a row it is; 0 for the cue as it is.</summary>
        public int Step { get; private set; }

        public static CueEvent GetPooled(Cue cue, int step)
        {
            var e = GetPooled();
            e.Cue = cue;
            e.Step = step;
            return e;
        }
    }
}
