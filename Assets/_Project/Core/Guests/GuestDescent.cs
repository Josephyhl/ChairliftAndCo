using System;
using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Randomness;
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
    /// The way down a guest takes after unloading a lift (Step 5.9): from the unload point past the exit to a
    /// trail starting at the lift's top station, along that trail, onto the trail it merges into and down any
    /// fork it chooses, until a trail ends at a lift's bottom station (the guest walks on to that lift's queue
    /// entry) or ends anywhere else (the guest leaves the trails). <see cref="Route"/> is one polyline over all
    /// of it, with the ground elevation, for <see cref="GuestMovement"/>.
    /// </summary>
    public sealed class GuestDescent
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

    /// <summary>Plans descents over the built trails (Step 5.9).</summary>
    public static class GuestDescents
    {
        /// <summary>Share of guests who take a fork they pass (development choice until M6 picks runs by skill and preference).</summary>
        public const double ForkShare = 0.5;

        /// <summary>At most this many trails in one descent (protects against junction cycles).</summary>
        public const int MaxLegs = 32;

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
        /// The descent guest <paramref name="guestId"/> takes on its <paramref name="rideNumber"/>-th unloading of
        /// <paramref name="lift"/>, drawn from the seed: a run from the top station chosen evenly, then each fork
        /// passed taken with <see cref="ForkShare"/>. Null when no trail starts at the top station.
        /// </summary>
        public static GuestDescent Plan(BuiltLift lift, TrailNetwork trails, LiftNetwork lifts, TerrainQuery terrain, int seed, int guestId, int rideNumber)
        {
            if (lift == null) throw new ArgumentNullException(nameof(lift));
            var runs = RunsFrom(lift, trails);
            if (runs.Count == 0) return null;
            ulong item = ((ulong)(uint)guestId << 32) | (uint)rideNumber;
            var random = DeterministicRandom.ForItem(seed, RandomStreams.GuestRoutes, item);

            var legs = new List<DescentLeg>();
            var trail = runs[Math.Min(runs.Count - 1, (int)(random.NextDouble() * runs.Count))];
            double from = 0.0;
            BuiltLift toLift = null;
            // How far down each trail the descent has been: coming back onto a trail below that (a shortcut that
            // rejoins it) is fine; coming back above it would ski the same snow again (a junction cycle).
            var reached = new Dictionary<int, double>();
            while (trail != null && legs.Count < MaxLegs)
            {
                if (reached.TryGetValue(trail.Id, out double below) && from < below - 1e-6) break;
                double length = CenterlineLength(trail.Centerline);

                // Forks passed downhill of where the guest came in, nearest first; each taken with ForkShare.
                BuiltTrail fork = null;
                double forkAt = 0.0;
                foreach (var (candidate, at) in ForksOf(trail, trails, from))
                {
                    if (random.NextDouble() >= ForkShare) continue;
                    fork = candidate;
                    forkAt = at;
                    break;
                }

                if (fork != null)
                {
                    legs.Add(new DescentLeg(trail, from, Math.Min(forkAt, length)));
                    reached[trail.Id] = Math.Min(forkAt, length);
                    trail = fork;
                    from = 0.0;
                    continue;
                }

                legs.Add(new DescentLeg(trail, from, length));
                reached[trail.Id] = length;
                var end = trail.End;
                if (end.Kind == TrailEndKind.Trail)
                {
                    var next = trails.Find(end.TrailId);
                    if (next == null) break;
                    trail = next;
                    from = end.DistanceMeters;
                    continue;
                }

                if (end.Kind == TrailEndKind.Lift && !end.IsUpperStation) toLift = lifts?.Find(end.LiftId);
                break;
            }

            return new GuestDescent(lift, legs, toLift, BuildRoute(lift, legs, toLift, terrain));
        }

        /// <summary>Trails forking from <paramref name="trail"/> beyond <paramref name="fromMeters"/>, nearest first (ties by id).</summary>
        static List<(BuiltTrail trail, double at)> ForksOf(BuiltTrail trail, TrailNetwork trails, double fromMeters)
        {
            var forks = new List<(BuiltTrail, double)>();
            foreach (var t in trails.Trails)
                if (t.Start.Kind == TrailEndKind.Trail && t.Start.TrailId == trail.Id && t.Start.DistanceMeters > fromMeters + 1e-6)
                    forks.Add((t, t.Start.DistanceMeters));
            forks.Sort((a, b) => a.Item2 != b.Item2 ? a.Item2.CompareTo(b.Item2) : a.Item1.Id.CompareTo(b.Item1.Id));
            return forks;
        }

        static GuestRoute BuildRoute(BuiltLift lift, List<DescentLeg> legs, BuiltLift toLift, TerrainQuery terrain)
        {
            var points = new List<MapPoint>();
            var upper = lift.Report.UpperStation;
            if (upper.HasValue)
            {
                var unload = upper.Value.Find(StationAnchorKind.Unload);
                var exit = upper.Value.Find(StationAnchorKind.Exit);
                if (unload.HasValue) points.Add(unload.Value.Point);
                if (exit.HasValue) points.Add(exit.Value.Point);
            }

            double width = double.PositiveInfinity;
            foreach (var leg in legs)
            {
                AppendPiece(leg.Trail.Centerline, leg.FromMeters, leg.ToMeters, points);
                width = Math.Min(width, leg.Trail.WidthMeters);
            }

            var lower = toLift?.Report.LowerStation;
            if (lower.HasValue)
            {
                var entry = lower.Value.Find(StationAnchorKind.Entry);
                if (entry.HasValue) points.Add(entry.Value.Point);
            }

            double[] heights = null;
            if (terrain != null)
            {
                heights = new double[points.Count];
                for (int i = 0; i < heights.Length; i++) heights[i] = terrain.HeightAt(points[i]);
            }

            return new GuestRoute(points, legs.Count > 0 ? legs[0].Trail.Id : 0, double.IsInfinity(width) ? 0.0 : width, heights);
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
