using System;
using System.Collections.Generic;
using System.Linq;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>
    /// The lifts of a resort (Steps 12.3 and 12.5). A line is kept as what the player placed, its two ends and the kind of lift; towers, rope
    /// and stations follow from the ground. What it cost and how many trees it took are kept, and never charged or felled again.
    /// </summary>
    [Serializable]
    public sealed class LiftsState
    {
        public int NextId;
        public LineState[] Lines;

        [Serializable]
        public struct LineState
        {
            public int Id, TreesCleared;
            public string Name, Preset;
            public double LowerEast, LowerNorth, UpperEast, UpperNorth, BuiltAtSeconds;
            public QuoteState Quote;
            public OperationState Operation;
        }

        [Serializable]
        public struct QuoteState
        {
            public long Terminals, Towers, Rope, Chairs, Clearing, DailyUpkeep;
            public double HourlyRunning, RopeMeters;
            public int TowerCount, ChairCount, Trees;
        }

        /// <summary>The rope where it was, everybody on their seat and in their place in the line.</summary>
        [Serializable]
        public sealed class OperationState
        {
            public LiftState State, ResumeTo;
            public LiftWindState Wind;
            public double CalmFrom, ReducedSpeed, Occupancy, Seconds, RunningSeconds, TravelMeters, HeldSeconds, SlowSeconds;

            /// <summary>By chair, then seat: 0 empty, −1 somebody, else a guest.</summary>
            public int[] Seats;

            public int TotalBoarded, TotalUnloaded;

            /// <summary>When a chair took riders, and how many.</summary>
            public (double, int)[] Boardings;

            /// <summary>Guest, joined at; the front first.</summary>
            public (int, double)[] Queue;

            public int QueueJoined, QueueBoarded;
            public double QueueWaitSeconds, QueueLongestWaitSeconds;
        }
    }

    public sealed partial class BuiltLift
    {
        BuiltLift(int id, string name)
        {
            Id = id;
            Name = name;
        }

        /// <summary>A lift that was taken down while guests were on their way to it: they still know what it was called.</summary>
        public static BuiltLift Former(int id, string name) => new BuiltLift(id, name);
    }

    public sealed partial class LiftNetwork
    {
        public LiftsState Capture() => new LiftsState
        {
            NextId = _nextId,
            Lines = _lifts.Select(l => new LiftsState.LineState
            {
                Id = l.Id, TreesCleared = l.TreesCleared, Name = l.Name, Preset = l.Preset.Id, LowerEast = l.Lower.Center.East, LowerNorth = l.Lower.Center.North,
                UpperEast = l.Upper.Center.East, UpperNorth = l.Upper.Center.North, BuiltAtSeconds = l.BuiltAtSeconds, Quote = l.Quote.Capture(), Operation = l.Operation.Capture(),
            }).ToArray(),
        };

        public int NextId
        {
            get => _nextId;
            set => _nextId = _lifts.All(l => l.Id < value) ? value : throw new ArgumentException("Lift " + value + " is built already.");
        }
    }

    public readonly partial struct LiftQuote
    {
        public LiftsState.QuoteState Capture() => new LiftsState.QuoteState
        {
            Terminals = Terminals, Towers = Towers, Rope = Rope, Chairs = Chairs, Clearing = Clearing, DailyUpkeep = DailyUpkeep, HourlyRunning = HourlyRunning, RopeMeters = RopeMeters, TowerCount = TowerCount,
            ChairCount = ChairCount, Trees = Trees,
        };

        public static LiftQuote Of(LiftsState.QuoteState s) =>
            new LiftQuote(s.Terminals, s.Towers, s.Rope, s.Chairs, s.Clearing, s.DailyUpkeep, s.TowerCount, s.RopeMeters, s.ChairCount, s.Trees, s.HourlyRunning);
    }

    public sealed partial class LiftOperation
    {
        public LiftsState.OperationState Capture()
        {
            var state = new LiftsState.OperationState
            {
                State = _state, ResumeTo = _resumeTo, ReducedSpeed = _reducedSpeed, Occupancy = _occupancy, Seconds = Seconds, RunningSeconds = RunningSeconds, TravelMeters = TravelMeters,
                HeldSeconds = HeldSeconds, SlowSeconds = SlowSeconds, Seats = (int[])_seats.Clone(), TotalBoarded = TotalBoarded, TotalUnloaded = TotalUnloaded, Boardings = Boardings.Capture(),
            };
            _wind.Capture(state);
            Queue.Capture(state);
            return state;
        }

        /// <summary>Refuses riders the lift has no seats for.</summary>
        public void Restore(LiftsState.OperationState s)
        {
            if (s.Seats.Length != _seats.Length) throw new ArgumentException("The lift has " + _seats.Length + " seats, not " + s.Seats.Length + ".");
            if (!(s.TravelMeters >= 0.0) || double.IsInfinity(s.TravelMeters) || double.IsNaN(s.Seconds)) throw new ArgumentException("The rope cannot be there.");
            s.Seats.CopyTo(_seats, 0);
            Array.Clear(_riders, 0, _riders.Length);
            RidersAboard = 0;
            for (int k = 0; k < _seats.Length; k++)
            {
                if (_seats[k] == 0) continue;
                _riders[k / SeatsPerChair]++;
                RidersAboard++;
            }

            (_state, _resumeTo, _reducedSpeed, _occupancy) = (s.State, s.ResumeTo, s.ReducedSpeed, s.Occupancy);
            (Seconds, RunningSeconds, TravelMeters, HeldSeconds, SlowSeconds) = (s.Seconds, s.RunningSeconds, s.TravelMeters, s.HeldSeconds, s.SlowSeconds);
            (TotalBoarded, TotalUnloaded) = (s.TotalBoarded, s.TotalUnloaded);
            Boardings.Restore(s.Boardings);
            _wind.Restore(s);
            Queue.Restore(s);
        }
    }

    public sealed partial class LiftWindWatch
    {
        internal void Capture(LiftsState.OperationState s) => (s.Wind, s.CalmFrom) = (State, _calmFrom);
        internal void Restore(LiftsState.OperationState s) => (State, _calmFrom) = (s.Wind, s.CalmFrom);
    }

    public sealed partial class LiftQueue
    {
        internal void Capture(LiftsState.OperationState s)
        {
            s.Queue = _line.Skip(_head).Select(q => (q.GuestId, q.JoinedSeconds)).ToArray();
            (s.QueueJoined, s.QueueBoarded, s.QueueWaitSeconds, s.QueueLongestWaitSeconds) = (TotalJoined, TotalBoarded, TotalWaitSeconds, LongestWaitSeconds);
        }

        internal void Restore(LiftsState.OperationState s)
        {
            Clear();
            foreach (var (guest, joined) in s.Queue)
                if (!Join(guest, joined)) throw new ArgumentException("Guest " + guest + " is in the line twice.");
            (TotalJoined, TotalBoarded, TotalWaitSeconds, LongestWaitSeconds) = (s.QueueJoined, s.QueueBoarded, s.QueueWaitSeconds, s.QueueLongestWaitSeconds);
        }
    }

    public sealed partial class ThroughputMeter
    {
        internal (double, int)[] Capture() => _boardings.ToArray();

        internal void Restore((double, int)[] boardings)
        {
            Clear();
            foreach (var (time, riders) in boardings) Record(time, riders);
        }
    }
}
