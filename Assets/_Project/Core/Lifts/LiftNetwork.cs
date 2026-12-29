using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>
    /// A lift that was built (Step 4.9): the checked line it was built on (terminals, stations, towers and
    /// cable), its chairs and capacity, what it cost and the lift-line clearing, and how it runs (Step 4.10).
    /// </summary>
    public sealed partial class BuiltLift
    {
        public BuiltLift(int id, string name, LiftPlacementReport report, LiftChairSet chairs, LiftCapacity capacity, LiftQuote quote,
            ExclusionZone clearing, int treesCleared, double builtAtSeconds = 0.0)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            if (!report.Lower.HasValue || !report.Upper.HasValue || report.Cable == null) throw new ArgumentException("A lift is built only on a complete line.", nameof(report));
            Id = id;
            Name = name;
            Report = report;
            Chairs = chairs ?? throw new ArgumentNullException(nameof(chairs));
            Capacity = capacity ?? throw new ArgumentNullException(nameof(capacity));
            Quote = quote;
            Clearing = clearing;
            TreesCleared = treesCleared;
            BuiltAtSeconds = builtAtSeconds;
            Operation = new LiftOperation(capacity, builtAtSeconds);
        }

        public int Id { get; }
        public string Name { get; }
        public LiftPlacementReport Report { get; }
        public LiftPreset Preset => Chairs.Preset;
        public LiftChairSet Chairs { get; }
        public LiftCapacity Capacity { get; }
        public LiftQuote Quote { get; }
        public ExclusionZone Clearing { get; }
        public int TreesCleared { get; }

        /// <summary>Simulation time it was built (its operation starts there, chairs where the preview showed them).</summary>
        public double BuiltAtSeconds { get; }

        /// <summary>How it is running: state, riders, boardings (Step 4.10).</summary>
        public LiftOperation Operation { get; }

        public TerminalFootprint Lower => Report.Lower.Value;
        public TerminalFootprint Upper => Report.Upper.Value;

        public static string ClearingName(int id) => "lift line " + id;
    }

    /// <summary>The lifts built so far, in build order, with ids that are never reused.</summary>
    public sealed partial class LiftNetwork
    {
        readonly List<BuiltLift> _lifts = new List<BuiltLift>();
        int _nextId = 1;

        public IReadOnlyList<BuiltLift> Lifts => _lifts;
        public int Count => _lifts.Count;

        /// <summary>The id the next lift gets.</summary>
        public int PeekId() => _nextId;

        public int TakeId() => _nextId++;

        /// <summary>"Lift 1", "Lift 2", … from the id.</summary>
        public static string DefaultName(int id) => "Lift " + id;

        public void Add(BuiltLift lift)
        {
            if (lift == null) throw new ArgumentNullException(nameof(lift));
            if (Find(lift.Id) != null) throw new ArgumentException("A lift with id " + lift.Id + " is already built.", nameof(lift));
            _lifts.Add(lift);
            if (lift.Id >= _nextId) _nextId = lift.Id + 1;
        }

        public BuiltLift Find(int id)
        {
            foreach (var l in _lifts) if (l.Id == id) return l;
            return null;
        }

        public bool Remove(int id)
        {
            for (int i = 0; i < _lifts.Count; i++)
            {
                if (_lifts[i].Id != id) continue;
                _lifts.RemoveAt(i);
                return true;
            }

            return false;
        }
    }
}
