using System;
using System.Linq;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Routing
{
    /// <summary>
    /// What a guest decided last (Step 12.5): the way it took and what it says of it. The alternatives it turned down were for the developer's
    /// eyes and stay behind; only their numbers are kept.
    /// </summary>
    [Serializable]
    public sealed class RunChoiceState
    {
        public WayState Way;
        public double Preference, Novelty, Score;
        public bool Forced;
        public int Suitable, Rejected;
    }

    [Serializable]
    public sealed class LiftChoiceState
    {
        public PlaceState? From;
        public OptionState? Chosen;

        /// <summary>The lift it stood at, when it chose another.</summary>
        public OptionState? Here;

        public int Suitable;

        [Serializable]
        public struct OptionState
        {
            public int LiftId, Queued, Heading, SeatsPerChair;
            public string Name, Note, Rejected;
            public bool Open, TooLong, BeginnerLift;
            public double WalkMeters, SkiSeconds, DispatchSeconds, RideSeconds, Appeal, CycleSeconds, Rate, Score, LiftNovelty;
            public WayState WayDown;
        }
    }

    /// <summary>A way down: the pieces of trails it follows, and where it ends.</summary>
    [Serializable]
    public sealed class WayState
    {
        public PieceState[] Pieces;
        public PlaceState To;

        public static WayState Of(RunOption option) => option == null ? null : new WayState { Pieces = PieceState.Of(option.Pieces), To = PlaceState.Of(option.Destination) };
        public RunOption ToOption(TrailNetwork trails) => new RunOption(PieceState.ToEdges(Pieces), To.ToNode(), trails);
    }

    [Serializable]
    public struct PieceState
    {
        public int TrailId;
        public double FromMeters, ToMeters, LengthMeters;

        public static PieceState[] Of(System.Collections.Generic.IReadOnlyList<ResortEdge> edges) =>
            edges?.Select(e => new PieceState { TrailId = e.TrailId, FromMeters = e.FromMeters, ToMeters = e.ToMeters, LengthMeters = e.LengthMeters }).ToArray();

        /// <summary>Pieces that stand on their own, in no graph: enough to ski them and to name them.</summary>
        public static ResortEdge[] ToEdges(PieceState[] pieces) =>
            pieces?.Select(p => new ResortEdge(-1, ResortEdgeKind.Trail, null, null, p.LengthMeters, 0, p.TrailId, p.FromMeters, p.ToMeters)).ToArray();
    }

    /// <summary>A place in the resort's graph.</summary>
    [Serializable]
    public struct PlaceState
    {
        public ResortNodeKind Kind;
        public int Index, LiftId, TrailId;
        public double DistanceMeters, East, North;
        public string Name;

        public static PlaceState Of(ResortNode n) => new PlaceState { Kind = n.Kind, Index = n.Index, LiftId = n.LiftId, TrailId = n.TrailId, DistanceMeters = n.DistanceMeters, East = n.Point.East, North = n.Point.North, Name = n.Name };

        /// <summary>The place itself where the graph still has it, else one that is like it.</summary>
        public ResortNode ToNode(ResortGraph graph = null)
        {
            var now = graph != null && Index >= 0 && Index < graph.Nodes.Count ? graph.Nodes[Index] : null;
            return now != null && now.Kind == Kind && now.LiftId == LiftId && now.TrailId == TrailId ? now : new ResortNode(Index, Kind, new MapPoint(East, North), Name, LiftId, TrailId, DistanceMeters);
        }
    }

    public sealed partial class RunChoice
    {
        internal RunChoiceState Capture() => new RunChoiceState
        {
            Way = WayState.Of(Chosen.Option), Preference = Chosen.Preference, Novelty = Chosen.Novelty, Score = Chosen.Score, Forced = Forced, Suitable = SuitableCount, Rejected = RejectedCount,
        };

        internal static RunChoice Of(RunChoiceState s, int guestId, TrailNetwork trails)
        {
            if (s == null) return null;
            var chosen = new RunOptionScore(s.Way.ToOption(trails), null, s.Preference, s.Novelty, s.Score);
            return new RunChoice(guestId, null, new[] { chosen }, chosen, s.Forced) { SuitableCount = s.Suitable, RejectedCount = s.Rejected };
        }
    }

    public sealed partial class LiftChoice
    {
        internal LiftChoiceState Capture() => new LiftChoiceState
        {
            From = From != null ? PlaceState.Of(From) : (PlaceState?)null, Chosen = Of(Chosen), Here = ReferenceEquals(Here, Chosen) ? null : Of(Here), Suitable = SuitableCount,
        };

        static LiftChoiceState.OptionState? Of(LiftOptionScore o)
        {
            if (o == null) return null;
            var c = o.Candidate;
            return new LiftChoiceState.OptionState
            {
                LiftId = c.LiftId, Name = c.Name, WalkMeters = c.WalkMeters, Open = c.Open, Queued = c.Queued, Heading = c.Heading, SeatsPerChair = c.SeatsPerChair, DispatchSeconds = c.DispatchSeconds,
                RideSeconds = c.RideSeconds, SkiSeconds = c.SkiSeconds, Note = c.ApproachNote, Rejected = o.Rejected, TooLong = o.TooLong, WayDown = WayState.Of(o.BestWayDown), Appeal = o.Appeal,
                CycleSeconds = o.CycleSeconds, Rate = o.Rate, Score = o.Score, LiftNovelty = o.LiftNovelty, BeginnerLift = o.BeginnerLift,
            };
        }

        internal static LiftChoice Of(LiftChoiceState s, int guestId, TrailNetwork trails)
        {
            if (s == null) return null;
            LiftOptionScore Option(LiftChoiceState.OptionState o) => new LiftOptionScore(
                new LiftCandidate(o.LiftId, o.Name, o.WalkMeters, o.Open, o.Queued, o.Heading, o.SeatsPerChair, o.DispatchSeconds, o.RideSeconds, null, null, o.SkiSeconds, o.Note),
                o.Rejected, o.TooLong, o.WayDown?.ToOption(trails), o.Appeal, o.CycleSeconds, o.Rate, o.Score, o.LiftNovelty, o.BeginnerLift);

            var chosen = s.Chosen.HasValue ? Option(s.Chosen.Value) : null;
            var here = s.Here.HasValue ? Option(s.Here.Value) : null;
            return new LiftChoice(guestId, s.From?.ToNode(), new[] { chosen, here }.Where(o => o != null).ToArray(), chosen) { SuitableCount = s.Suitable };
        }
    }
}
