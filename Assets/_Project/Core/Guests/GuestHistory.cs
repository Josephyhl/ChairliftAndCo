using System.Collections.Generic;
using ChairliftCo.Core.Routing;

namespace ChairliftCo.Core.Guests
{
    /// <summary>
    /// What a guest has done today (Step 6.4): how often each trail was skied and the last run choice, so novelty
    /// can favour trails not yet skied and the inspector (6.9) can show the last decision; since 6.5 also its lift
    /// choices, how often each lift was chosen (6.5b) and how far it walked between lifts. Satisfaction (6.7) and spending (6.6) add to it later. Not saved yet.
    /// </summary>
    public sealed partial class GuestHistory
    {
        readonly Dictionary<int, int> _runs = new Dictionary<int, int>();
        readonly Dictionary<int, int> _lifts = new Dictionary<int, int>();

        /// <summary>Descents chosen so far.</summary>
        public int Descents { get; private set; }

        /// <summary>Descents taken although nothing suitable was offered.</summary>
        public int ForcedDescents { get; private set; }

        /// <summary>Different trails skied so far.</summary>
        public int DistinctTrails => _runs.Count;

        /// <summary>Which decision came last: a lift choice or a run choice (Step 6.9).</summary>
        public GuestDecision LastDecision { get; private set; }

        /// <summary>The last run choice, or null before the first.</summary>
        public RunChoice LastChoice { get; private set; }

        /// <summary>Lifts chosen so far (Step 6.5).</summary>
        public int LiftChoices { get; private set; }

        /// <summary>Lift choices that left the lift the guest stood at for another.</summary>
        public int LeftForAnotherLift { get; private set; }

        /// <summary>Lift choices where every line the guest could ski from was beyond its patience.</summary>
        public int ImpatientChoices { get; private set; }

        /// <summary>Meters walked to the chosen lifts.</summary>
        public double WalkedMeters { get; private set; }

        /// <summary>Seconds spent in lift queues so far (Step 6.8: part of the departure record).</summary>
        public double WaitedSeconds { get; private set; }

        /// <summary>Adds a queue wait.</summary>
        public void RecordWait(double seconds)
        {
            if (seconds > 0.0) WaitedSeconds += seconds;
        }

        /// <summary>The last lift choice with a lift chosen, or null before the first.
        public LiftChoice LastLiftChoice { get; private set; }

        /// <summary>How many times the lift was chosen today (Step 6.5b).</summary>
        public int ChoicesOf(int liftId) => _lifts.TryGetValue(liftId, out int n) ? n : 0;

        /// <summary>How many chosen descents used the trail.</summary>
        public int RunsOn(int trailId) => _runs.TryGetValue(trailId, out int n) ? n : 0;

        /// <summary>Records a descent: each trail it uses counts once.</summary>
        public void Record(RunChoice choice)
        {
            if (choice == null) return;
            LastChoice = choice;
            LastDecision = GuestDecision.Run;
            Descents++;
            if (choice.Forced) ForcedDescents++;
            var counted = new HashSet<int>();
            foreach (int id in choice.Chosen.Option.TrailIds)
                if (counted.Add(id)) _runs[id] = RunsOn(id) + 1;
        }

        /// <summary>Records a lift choice that chose a lift (others change nothing).</summary>
        public void Record(LiftChoice choice)
        {
            if (choice?.Chosen == null) return;
            LastLiftChoice = choice;
            LastDecision = GuestDecision.Lift;
            LiftChoices++;
            int liftId = choice.Chosen.Candidate.LiftId;
            _lifts[liftId] = ChoicesOf(liftId) + 1;
            if (choice.LeftTheLiftHere) LeftForAnotherLift++;
            if (choice.Impatient) ImpatientChoices++;
            WalkedMeters += choice.Chosen.Candidate.WalkMeters;
        }

        public void Clear()
        {
            _runs.Clear();
            _lifts.Clear();
            LiftChoices = 0;
            LeftForAnotherLift = 0;
            ImpatientChoices = 0;
            WalkedMeters = 0.0;
            WaitedSeconds = 0.0;
            LastLiftChoice = null;
            Descents = 0;
            ForcedDescents = 0;
            LastChoice = null;
            LastDecision = GuestDecision.None;
        }
    }
}
