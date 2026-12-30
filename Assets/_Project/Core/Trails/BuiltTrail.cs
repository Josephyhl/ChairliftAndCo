using System;
using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;

namespace ChairliftCo.Core.Trails
{
    /// <summary>What one end of a trail touches.</summary>
    public enum TrailEndKind
    {
        /// <summary>Open terrain: the end connects to nothing.</summary>
        Open,

        /// <summary>A junction on another built trail's centerline (a fork at the start, a merge at the end).</summary>
        Trail,

        /// <summary>A protected station site (the base pad, a top station).</summary>
        Station,

        /// <summary>A built lift's station: the top (unload) station at a start, the bottom (load) station at an end (M4 gate).</summary>
        Lift,
    }

    /// <summary>One end of a trail and what it connects to.</summary>
    public readonly partial struct TrailEnd
    {
        TrailEnd(TrailEndKind kind, int trailId, double distanceMeters, string stationName, MapPoint point, int liftId = 0, bool upperStation = false)
        {
            LiftId = liftId;
            IsUpperStation = upperStation;
            Kind = kind;
            TrailId = trailId;
            DistanceMeters = distanceMeters;
            StationName = stationName;
            Point = point;
        }

        public TrailEndKind Kind { get; }

        /// <summary>The trail joined (0 unless <see cref="Kind"/> is <see cref="TrailEndKind.Trail"/>).</summary>
        public int TrailId { get; }

        /// <summary>Horizontal distance of the junction along the joined trail's centerline from its start.</summary>
        public double DistanceMeters { get; }

        /// <summary>
        /// The station site's zone name for <see cref="TrailEndKind.Station"/>, or the lift station's name
        /// ("Lift 1 top station") for <see cref="TrailEndKind.Lift"/>; null otherwise.
        /// </summary>
        public string StationName { get; }

        /// <summary>The built lift whose station this end is at (0 unless <see cref="Kind"/> is <see cref="TrailEndKind.Lift"/>).</summary>
        public int LiftId { get; }

        /// <summary>For a lift end: the top (unload) station rather than the bottom (load) station.</summary>
        public bool IsUpperStation { get; }

        public MapPoint Point { get; }

        public bool IsJunction => Kind == TrailEndKind.Trail;

        /// <summary>Joined to nothing yet: a lift whose station comes to stand near may have it (D121). The base is something, whatever lifts stand on it.</summary>
        public bool IsFree => Kind == TrailEndKind.Open || Kind == TrailEndKind.Station && StationName != StarterSites.BasePadZone;

        /// <summary>Whether both ends are at the same station of the same lift.</summary>
        public bool IsSameStation(TrailEnd other) =>
            Kind == TrailEndKind.Lift && other.Kind == TrailEndKind.Lift && LiftId == other.LiftId && IsUpperStation == other.IsUpperStation;

        public static TrailEnd Open(MapPoint point) => new TrailEnd(TrailEndKind.Open, 0, 0.0, null, point);
        public static TrailEnd OnTrail(int trailId, double distanceMeters, MapPoint point) => new TrailEnd(TrailEndKind.Trail, trailId, distanceMeters, null, point);
        public static TrailEnd AtStation(string stationName, MapPoint point) => new TrailEnd(TrailEndKind.Station, 0, 0.0, stationName, point);

        /// <summary>An end at built lift <paramref name="liftId"/>'s top or bottom station, named for the panel.</summary>
        public static TrailEnd AtLift(int liftId, bool upperStation, string stationName, MapPoint point) =>
            new TrailEnd(TrailEndKind.Lift, 0, 0.0, stationName, point, liftId, upperStation);
    }

    /// <summary>
    /// A trail the player confirmed (Step 3.6): its control points, smoothed centerline and width, frozen
    /// at confirmation, the clearing that removed its trees, its profile (3.7), difficulty (3.8), and its
    /// name, price and end connections (3.9). Graph edges join it in M6.
    /// </summary>
    public sealed partial class BuiltTrail
    {
        public BuiltTrail(int id, IReadOnlyList<MapPoint> controlPoints, IReadOnlyList<MapPoint> centerline, double widthMeters, ExclusionZone clearing, int treesCleared,
            TrailProfile profile = default, DifficultyRating difficulty = default, string name = null, TrailQuote quote = default, TrailEnd? start = null, TrailEnd? end = null, int inheritedSnowGuns = 0)
        {
            if (controlPoints == null) throw new ArgumentNullException(nameof(controlPoints));
            if (centerline == null) throw new ArgumentNullException(nameof(centerline));
            if (centerline.Count < 2) throw new ArgumentException("A built trail needs a centerline of at least two points.", nameof(centerline));
            Id = id;
            ControlPoints = Copy(controlPoints);
            Centerline = Copy(centerline);
            WidthMeters = widthMeters;
            Clearing = clearing;
            TreesCleared = treesCleared;
            Profile = profile;
            Difficulty = difficulty;
            Name = string.IsNullOrWhiteSpace(name) ? ClearingName(id) : TrailNames.Normalize(name);
            Quote = quote;
            InheritedSnowGuns = inheritedSnowGuns;
            Start = start ?? TrailEnd.Open(Centerline[0]);
            End = end ?? TrailEnd.Open(Centerline[Centerline.Count - 1]);
            IsConnector = Start.Kind == TrailEndKind.Lift && !Start.IsUpperStation;
        }

        public int Id { get; }

        /// <summary>The player's name for the trail (shown on its sign); change it through <see cref="TrailNetwork.Rename"/>.</summary>
        public string Name { get; internal set; }

        public IReadOnlyList<MapPoint> ControlPoints { get; }
        public IReadOnlyList<MapPoint> Centerline { get; }
        public double WidthMeters { get; }

        /// <summary>The hard-edged path clearing (kind <see cref="ExclusionKind.Clearing"/>) along the centerline, named <see cref="ClearingName"/>.</summary>
        public ExclusionZone Clearing { get; }

        public int TreesCleared { get; }

        /// <summary>Length, drop and pitch at confirmation.</summary>
        public TrailProfile Profile { get; }

        /// <summary>Difficulty at confirmation, with its deciding factor.</summary>
        public DifficultyRating Difficulty { get; }

        /// <summary>What it cost to build and costs per day to keep.</summary>
        public TrailQuote Quote { get; }

        /// <summary>The level of the snow guns it was taken over with from top to bottom, 0 for none (Step 10.5); what the player adds is the snow's business.</summary>
        public int InheritedSnowGuns { get; }

        /// <summary>What the top and bottom connect to: a lift built near them later too (<see cref="TrailNetwork.JoinLifts"/>), until it is taken down (<see cref="TrailNetwork.LiftRemoved"/>).</summary>
        public TrailEnd Start { get; private set; }
        public TrailEnd End { get; private set; }

        /// <summary>
        /// Leaves the ends at the stations of a lift in the open, or at the station site they lie in (its name, or null); false when the trail has
        /// none there.
        /// </summary>
        internal bool LeaveLift(int liftId, string startSite = null, string endSite = null)
        {
            bool At(TrailEnd end) => end.Kind == TrailEndKind.Lift && end.LiftId == liftId;
            TrailEnd Left(TrailEnd end, string site) => site != null ? TrailEnd.AtStation(site, end.Point) : TrailEnd.Open(end.Point);
            bool start = At(Start), end = At(End);
            if (start) Start = Left(Start, startSite);
            if (end) End = Left(End, endSite);
            return start || end;
        }

        /// <summary>
        /// Joins the ends that lie near a lift's station and are not joined to anything yet (D121). A start that only has a bottom station moves on to
        /// a top one: riders arrive there. False when nothing changed.
        /// </summary>
        internal bool JoinLifts(LiftNetwork lifts)
        {
            bool joined = false;
            bool connector = Start.Kind == TrailEndKind.Lift && !Start.IsUpperStation;
            if (End.IsFree && LiftStationReach.EndAt(lifts, End.Point, false, End.Point) is TrailEnd end && !end.IsSameStation(Start))
            {
                End = end;
                joined = true;
            }

            if ((Start.IsFree || connector) && LiftStationReach.EndAt(lifts, Start.Point, true, Start.Point) is TrailEnd start && (start.IsUpperStation || !connector) && !start.IsSameStation(End))
            {
                Start = start;
                IsConnector = !start.IsUpperStation;
                joined = true;
            }

            return joined;
        }

        /// <summary>
        /// A connector (Step 6.5a): it starts at a lift's bottom station and glides over to another lift (or joins a
        /// trail) instead of coming down from a top station. Guests ski it to reach another lift, not as a run. It stays one when
        /// that lift is taken down.
        /// </summary>
        public bool IsConnector { get; private set; }

        /// <summary>Whether the trail is open to skiers: always false until lifts serve trails (M4–M6).</summary>
        public bool IsOpen => false;

        /// <summary>Name of a trail's clearing (and its default name): "Trail 7". Stays fixed when the trail is renamed.</summary>
        public static string ClearingName(int id) => "Trail " + id;

        static MapPoint[] Copy(IReadOnlyList<MapPoint> points)
        {
            var copy = new MapPoint[points.Count];
            for (int i = 0; i < copy.Length; i++) copy[i] = points[i];
            return copy;
        }
    }
}
