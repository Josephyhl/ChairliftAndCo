using System;
using System.Collections.Generic;
using System.Linq;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Trails
{
    /// <summary>
    /// The trails of a resort as the player drew them (Step 12.3): the points, the width and the name. The line between the points, its
    /// slope and its difficulty follow from the ground. What it cost and how many trees it took are kept, and never charged or felled again.
    /// </summary>
    [Serializable]
    public sealed class TrailsState
    {
        public int NextId;

        /// <summary>Oldest first: a trail joins only those before it.</summary>
        public TrailState[] Trails;

        [Serializable]
        public struct TrailState
        {
            public int Id, TreesCleared, InheritedSnowGuns;
            public string Name;

            /// <summary>East and north of the points the player set.</summary>
            public (double, double)[] Points;

            public double WidthMeters;
            public QuoteState Quote;
            public EndState Start, End;
            public bool IsConnector;
        }

        [Serializable]
        public struct QuoteState
        {
            public long Base, Grading, Clearing, DailyMaintenance, NightlyGrooming;
            public double AreaSquareMeters;
            public int Trees;
        }

        [Serializable]
        public struct EndState
        {
            public TrailEndKind Kind;
            public int TrailId, LiftId;
            public bool UpperStation;
            public double DistanceMeters, East, North;
            public string Station;
        }
    }

    public readonly partial struct TrailEnd
    {
        internal TrailsState.EndState Capture() => new TrailsState.EndState
        {
            Kind = Kind, TrailId = TrailId, LiftId = LiftId, UpperStation = IsUpperStation, DistanceMeters = DistanceMeters, East = Point.East, North = Point.North, Station = StationName,
        };

        internal static TrailEnd Of(TrailsState.EndState s) => new TrailEnd(s.Kind, s.TrailId, s.DistanceMeters, s.Station, new MapPoint(s.East, s.North), s.LiftId, s.UpperStation);
    }

    public sealed partial class BuiltTrail
    {
        internal TrailsState.TrailState Capture() => new TrailsState.TrailState
        {
            Id = Id, TreesCleared = TreesCleared, InheritedSnowGuns = InheritedSnowGuns, Name = Name, Points = ControlPoints.Select(p => (p.East, p.North)).ToArray(), WidthMeters = WidthMeters,
            Start = Start.Capture(), End = End.Capture(), IsConnector = IsConnector,
            Quote = new TrailsState.QuoteState
            {
                Base = Quote.BaseCost, Grading = Quote.Grading, Clearing = Quote.Clearing, DailyMaintenance = Quote.DailyMaintenance, NightlyGrooming = Quote.NightlyGrooming,
                AreaSquareMeters = Quote.AreaSquareMeters, Trees = Quote.Trees,
            },
        };

        /// <summary>A saved trail on the line its points give on this ground.</summary>
        public static BuiltTrail Of(TrailsState.TrailState s, IReadOnlyList<MapPoint> centerline, TrailProfile profile, DifficultyRating difficulty)
        {
            var q = s.Quote;
            return new BuiltTrail(s.Id, s.Points.Select(p => new MapPoint(p.Item1, p.Item2)).ToArray(), centerline, s.WidthMeters,
                ExclusionZone.Path(ClearingName(s.Id), ExclusionKind.Clearing, centerline, s.WidthMeters, 0.0), s.TreesCleared, profile, difficulty, s.Name,
                new TrailQuote(q.Base, q.Grading, q.Clearing, q.DailyMaintenance, q.NightlyGrooming, q.AreaSquareMeters, q.Trees), TrailEnd.Of(s.Start), TrailEnd.Of(s.End), s.InheritedSnowGuns)
            {
                IsConnector = s.IsConnector, // the lift it began at may be gone
            };
        }
    }

    public sealed partial class TrailNetwork
    {
        public TrailsState Capture() => new TrailsState { NextId = NextId, Trails = _trails.Select(t => t.Capture()).ToArray() };

        /// <summary>Ids are never given twice, not even those of trails that are gone.</summary>
        public void ContinueFrom(int nextId) => NextId = nextId >= NextId ? nextId : throw new ArgumentException("Trail " + nextId + " is built already.");
    }
}
