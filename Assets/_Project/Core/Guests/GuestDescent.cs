using System;
using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Guests
{
    /// <summary>One trail of a descent, skied from <see cref="FromMeters"/> to <see cref="ToMeters"/> along its centerline.</summary>
    public readonly struct DescentLeg
    {
        public DescentLeg(BuiltTrail trail, double fromMeters, double toMeters)
        {
            Trail = trail;
            FromMeters = fromMeters;
            ToMeters = toMeters;
        }

        public BuiltTrail Trail { get; }
        public double FromMeters { get; }
        public double ToMeters { get; }
    }

    /// <summary>
    /// The way down a guest takes after unloading a lift (Step 5.9; chosen by skill and preference since 6.4):
    /// from the unload point past the exit to a trail starting at the lift's top station, along the trails of
    /// the chosen option through its merges and forks, to the lift's bottom station where it ends (the guest
    /// walks on to that lift's queue entry), or to the base. <see cref="Route"/> is one polyline over all
    /// of it, with the ground elevation, for <see cref="GuestMovement"/>.
    /// </summary>
    public sealed partial class GuestDescent
    {
        internal GuestDescent(BuiltLift fromLift, IReadOnlyList<DescentLeg> legs, BuiltLift toLift, GuestRoute route)
        {
            FromLift = fromLift;
            Legs = legs;
            ToLift = toLift;
            Route = route;
        }

        /// <summary>The lift the guest got off.</summary>
        public BuiltLift FromLift { get; }

        public IReadOnlyList<DescentLeg> Legs { get; }

        /// <summary>The lift whose queue the descent ends at, or null when it ends away from any lift.</summary>
        public BuiltLift ToLift { get; }

        public GuestRoute Route { get; }

        public bool Uses(int trailId)
        {
            foreach (var leg in Legs)
                if (leg.Trail.Id == trailId) return true;
            return false;
        }
    }

    /// <summary>Turns chosen ways down into descents over the built trails (Steps 5.9, 6.4).</summary>
    public static class GuestDescents
    {
        /// <summary>Trails that start at <paramref name="lift"/>'s top station, by id.</summary>
        public static List<BuiltTrail> RunsFrom(BuiltLift lift, TrailNetwork trails)
        {
            var runs = new List<BuiltTrail>();
            if (lift == null || trails == null) return runs;
            foreach (var t in trails.Trails)
                if (t.Start.Kind == TrailEndKind.Lift && t.Start.IsUpperStation && t.Start.LiftId == lift.Id) runs.Add(t);
            runs.Sort((a, b) => a.Id.CompareTo(b.Id));
            return runs;
        }

        /// <summary>
        /// The descent for a chosen way down (Step 6.4) from <paramref name="lift"/>'s top: the option's trail pieces
        /// joined into one leg per stretch of a trail, ending at the queue of the lift at its destination (null at
        /// the base). Null when the option has no pieces or names a trail that is gone.
        /// </summary>
        public static GuestDescent FromOption(BuiltLift lift, RunOption option, TrailNetwork trails, LiftNetwork lifts, TerrainQuery terrain)
        {
            if (lift == null) throw new ArgumentNullException(nameof(lift));
            if (option == null || option.Pieces.Count == 0 || trails == null) return null;
            var legs = LegsOf(option.Pieces, trails);
            if (legs == null) return null;
            var toLift = option.Destination.Kind == ResortNodeKind.LiftBottom ? lifts?.Find(option.Destination.LiftId) : null;
            var head = new List<MapPoint>();
            var upper = lift.Report.UpperStation;
            if (upper.HasValue)
            {
                var unload = upper.Value.Find(StationAnchorKind.Unload);
                var exit = upper.Value.Find(StationAnchorKind.Exit);
                if (unload.HasValue) head.Add(unload.Value.Point);
                if (exit.HasValue) head.Add(exit.Value.Point);
            }

            return new GuestDescent(lift, legs, toLift, RouteThrough(head, legs, EntryOf(toLift), terrain));
        }

        /// <summary>
        /// Trail pieces joined into legs, one per stretch of a trail skied without a break (Steps 6.4, 6.5a); null when
        /// there are no pieces or a piece's trail is gone.
        /// </summary>
        public static List<DescentLeg> LegsOf(IReadOnlyList<ResortEdge> pieces, TrailNetwork trails)
        {
            if (pieces == null || pieces.Count == 0 || trails == null) return null;
            var legs = new List<DescentLeg>();
            int i = 0;
            while (i < pieces.Count)
            {
                var first = pieces[i];
                var trail = trails.Find(first.TrailId);
                if (trail == null) return null;
                double to = first.ToMeters;
                int j = i + 1;
                while (j < pieces.Count && pieces[j].TrailId == first.TrailId && Math.Abs(pieces[j].FromMeters - to) < 1e-6)
                {
                    to = pieces[j].ToMeters;
                    j++;
                }

                legs.Add(new DescentLeg(trail, first.FromMeters, to));
                i = j;
            }

            return legs;
        }

        /// <summary>A lift's queue entry anchor (its lower station's center without one), or null without a lift.</summary>
        public static MapPoint? EntryOf(BuiltLift lift)
        {
            if (lift == null) return null;
            var entry = lift.Report.LowerStation?.Find(StationAnchorKind.Entry);
            return entry.HasValue ? entry.Value.Point : lift.Lower.Center;
        }

        /// <summary>
        /// One polyline from <paramref name="head"/> through each leg's stretch of centerline to <paramref name="tail"/>,
        /// with the ground elevation at every point (with <paramref name="terrain"/>); turns are bounded by the narrowest
        /// trail. Null when it has fewer than two distinct points.
        /// </summary>
        public static GuestRoute RouteThrough(IReadOnlyList<MapPoint> head, IReadOnlyList<DescentLeg> legs, MapPoint? tail, TerrainQuery terrain)
        {
            var points = new List<MapPoint>();
            if (head != null) points.AddRange(head);
            double width = double.PositiveInfinity;
            if (legs != null)
            {
                foreach (var leg in legs)
                {
                    AppendPiece(leg.Trail.Centerline, leg.FromMeters, leg.ToMeters, points);
                    width = Math.Min(width, leg.Trail.WidthMeters);
                }
            }

            if (tail.HasValue) points.Add(tail.Value);
            int distinct = 0;
            for (int i = 0; i < points.Count && distinct < 2; i++)
                if (i == 0 || Math.Abs(points[i].East - points[0].East) + Math.Abs(points[i].North - points[0].North) > 1e-9) distinct++;
            if (distinct < 2) return null;
            double[] heights = null;
            if (terrain != null)
            {
                heights = new double[points.Count];
                for (int i = 0; i < heights.Length; i++) heights[i] = terrain.HeightAt(points[i]);
            }

            return new GuestRoute(points, legs != null && legs.Count > 0 ? legs[0].Trail.Id : 0, double.IsInfinity(width) ? 0.0 : width, heights);
        }

        /// <summary>The part of <paramref name="line"/> between two distances along it, with interpolated ends.</summary>
        static void AppendPiece(IReadOnlyList<MapPoint> line, double from, double to, List<MapPoint> into)
        {
            double total = CenterlineLength(line);
            from = Math.Max(0.0, Math.Min(total, from));
            to = Math.Max(from, Math.Min(total, to));
            double walked = 0.0;
            bool started = false;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                var a = line[i];
                var b = line[i + 1];
                double len = Math.Sqrt((b.East - a.East) * (b.East - a.East) + (b.North - a.North) * (b.North - a.North));
                double next = walked + len;
                if (!started && from <= next + 1e-9)
                {
                    into.Add(Lerp(a, b, len > 0 ? (from - walked) / len : 0.0));
                    started = true;
                }

                if (started)
                {
                    if (to <= next + 1e-9)
                    {
                        into.Add(Lerp(a, b, len > 0 ? (to - walked) / len : 1.0));
                        return;
                    }

                    into.Add(b);
                }

                walked = next;
            }
        }

        static MapPoint Lerp(MapPoint a, MapPoint b, double t)
        {
            t = Math.Max(0.0, Math.Min(1.0, t));
            return new MapPoint(a.East + (b.East - a.East) * t, a.North + (b.North - a.North) * t);
        }

        static double CenterlineLength(IReadOnlyList<MapPoint> line)
        {
            double total = 0.0;
            for (int i = 0; i + 1 < line.Count; i++)
                total += Math.Sqrt((line[i + 1].East - line[i].East) * (line[i + 1].East - line[i].East) + (line[i + 1].North - line[i].North) * (line[i + 1].North - line[i].North));
            return total;
        }
    }
}
