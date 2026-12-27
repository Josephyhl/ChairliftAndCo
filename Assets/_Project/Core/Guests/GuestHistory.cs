using System.Collections.Generic;
using ChairliftCo.Core.Routing;

namespace ChairliftCo.Core.Guests
{
    /// <summary>
    /// What a guest has done today (Step 6.4): how often each trail was skied and the last run choice, so novelty
    /// can favour trails not yet skied and the inspector (6.9) can show the last decision. Satisfaction (6.7) and
    /// spending (6.6) add to it later. Not saved yet.
    /// </summary>
    public sealed class GuestHistory
    {
        readonly Dictionary<int, int> _runs = new Dictionary<int, int>();

        /// <summary>Descents chosen so far.</summary>
        public int Descents { get; private set; }

        /// <summary>Descents taken although nothing suitable was offered.</summary>
        public int ForcedDescents { get; private set; }

        /// <summary>Different trails skied so far.</summary>
        public int DistinctTrails => _runs.Count;

        /// <summary>The last run choice, or null before the first.</summary>
        public RunChoice LastChoice { get; private set; }

        /// <summary>How many chosen descents used the trail.</summary>
        public int RunsOn(int trailId) => _runs.TryGetValue(trailId, out int n) ? n : 0;

        /// <summary>Records a descent: each trail it uses counts once.</summary>
        public void Record(RunChoice choice)
        {
            if (choice == null) return;
            LastChoice = choice;
            Descents++;
            if (choice.Forced) ForcedDescents++;
            var counted = new HashSet<int>();
            foreach (int id in choice.Chosen.Option.TrailIds)
                if (counted.Add(id)) _runs[id] = RunsOn(id) + 1;
        }

        public void Clear()
        {
            _runs.Clear();
            Descents = 0;
            ForcedDescents = 0;
            LastChoice = null;
        }
    }
}
