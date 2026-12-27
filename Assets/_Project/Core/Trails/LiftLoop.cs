using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ChairliftCo.Core.Lifts;

namespace ChairliftCo.Core.Trails
{
    /// <summary>
    /// A ski loop (M4 gate): ride a built lift from its bottom station to its top station, then ski back
    /// down marked runs to the same bottom station. The runs are a chain of built trails: the first starts
    /// at the lift's top station, each next one is entered where the one before joins it (a merge) or forks
    /// from it (a fork downhill of where the skier came in), and the last ends at the lift's bottom station.
    /// </summary>
    public sealed class LiftLoop
    {
        internal LiftLoop(BuiltLift lift, IReadOnlyList<BuiltTrail> runs, double skiMeters)
        {
            Lift = lift;
            Runs = runs;
            SkiMeters = skiMeters;
        }

        public BuiltLift Lift { get; }

        /// <summary>The trails skied from the top station back to the bottom station, in order.</summary>
        public IReadOnlyList<BuiltTrail> Runs { get; }

        /// <summary>Horizontal length skied along the chain (each trail from where it is entered to where it is left), meters.</summary>
        public double SkiMeters { get; }

        /// <summary>Whether the loop can be used now: the lift is open and its rope runs.</summary>
        public bool Working => Lift.Operation.State == LiftState.Open;
    }

    /// <summary>Finds the loops the built lifts and trails make.</summary>
    public static class LiftLoops
    {
        /// <summary>
        /// The loop on <paramref name="lift"/> with the fewest trails (ties: the shorter ski), or null when no
        /// chain of trails leads from its top station back to its bottom station.
        /// </summary>
        public static LiftLoop Find(BuiltLift lift, TrailNetwork trails)
        {
            if (lift == null) throw new ArgumentNullException(nameof(lift));
            if (trails == null) return null;

            // Breadth-first over (trail, distance where it is entered); the earliest entry into a trail
            // dominates later ones (every fork and the end reachable from a later entry are reachable from it).
            var entry = new Dictionary<int, double>();
            var parent = new Dictionary<int, int>();
            var skied = new Dictionary<int, double>();
            var frontier = new List<BuiltTrail>();
            foreach (var t in trails.Trails)
            {
                if (t.Start.Kind != TrailEndKind.Lift || t.Start.LiftId != lift.Id || !t.Start.IsUpperStation) continue;
                entry[t.Id] = 0.0;
                parent[t.Id] = 0;
                skied[t.Id] = 0.0;
                frontier.Add(t);
            }

            while (frontier.Count > 0)
            {
                BuiltTrail best = null;
                double bestMeters = double.MaxValue;
                foreach (var t in frontier)
                {
                    if (t.End.Kind != TrailEndKind.Lift || t.End.LiftId != lift.Id || t.End.IsUpperStation) continue;
                    double meters = skied[t.Id] + Math.Max(0.0, Length(t) - entry[t.Id]);
                    if (meters < bestMeters) { best = t; bestMeters = meters; }
                }

                if (best != null) return new LiftLoop(lift, Chain(best, parent, trails), bestMeters);

                var next = new List<BuiltTrail>();
                foreach (var t in frontier)
                {
                    double at = entry[t.Id], before = skied[t.Id];
                    if (t.End.Kind == TrailEndKind.Trail)
                    {
                        var joined = trails.Find(t.End.TrailId);
                        if (joined != null) Visit(joined, t.End.DistanceMeters, t, before + Math.Max(0.0, Length(t) - at), entry, parent, skied, next);
                    }

                    foreach (var fork in trails.Trails)
                    {
                        if (fork.Start.Kind != TrailEndKind.Trail || fork.Start.TrailId != t.Id || fork.Start.DistanceMeters < at - 1e-6) continue;
                        Visit(fork, 0.0, t, before + (fork.Start.DistanceMeters - at), entry, parent, skied, next);
                    }
                }

                frontier = next;
            }

            return null;
        }

        static void Visit(BuiltTrail trail, double at, BuiltTrail from, double meters, Dictionary<int, double> entry, Dictionary<int, int> parent,
            Dictionary<int, double> skied, List<BuiltTrail> next)
        {
            if (entry.TryGetValue(trail.Id, out double known) && known <= at + 1e-6) return;
            entry[trail.Id] = at;
            parent[trail.Id] = from.Id;
            skied[trail.Id] = meters;
            if (!next.Contains(trail)) next.Add(trail);
        }

        /// <summary>Horizontal length of the centerline (the measure junction distances use).</summary>
        static double Length(BuiltTrail t)
        {
            double sum = 0.0;
            for (int i = 1; i < t.Centerline.Count; i++)
            {
                double de = t.Centerline[i].East - t.Centerline[i - 1].East, dn = t.Centerline[i].North - t.Centerline[i - 1].North;
                sum += Math.Sqrt(de * de + dn * dn);
            }

            return sum;
        }

        static List<BuiltTrail> Chain(BuiltTrail last, Dictionary<int, int> parent, TrailNetwork trails)
        {
            var chain = new List<BuiltTrail>();
            for (var t = last; t != null; t = parent.TryGetValue(t.Id, out int p) && p != 0 ? trails.Find(p) : null)
            {
                chain.Insert(0, t);
                if (chain.Count > trails.Count) break; // defensive: a cycle of junctions cannot be built, but never loop forever
            }

            return chain;
        }

        /// <summary>
        /// How lifts serve a trail, for its panel line: "on Lift 1's loop" when it is part of a lift's loop,
        /// "served by Lift 1 (no way back to a lift yet)" when it starts at a lift's top station but leads to
        /// no loop, or null when no lift serves it. Skiers arrive in M5–M6; until then a trail stays closed.
        /// </summary>
        public static string ServiceOf(BuiltTrail trail, LiftNetwork lifts, TrailNetwork trails)
        {
            if (trail == null || lifts == null) return null;
            foreach (var lift in lifts.Lifts)
            {
                var loop = Find(lift, trails);
                if (loop != null && loop.Runs.Contains(trail)) return "on " + lift.Name + "'s loop";
            }

            if (trail.Start.Kind == TrailEndKind.Lift && trail.Start.IsUpperStation)
            {
                var lift = lifts.Find(trail.Start.LiftId);
                if (lift != null) return "served by " + lift.Name + " (no way back to a lift yet)";
            }

            return null;
        }

        /// <summary>
        /// "Loop      Lift 1 up, ski Fox Run → Long Way back down (1,240 m) · running" or what is still missing.
        /// </summary>
        public static string Describe(BuiltLift lift, TrailNetwork trails)
        {
            var loop = Find(lift, trails);
            if (loop == null)
            {
                bool fromTop = false;
                if (trails != null)
                    foreach (var t in trails.Trails)
                        if (t.Start.Kind == TrailEndKind.Lift && t.Start.LiftId == lift.Id && t.Start.IsUpperStation) fromTop = true;
                return "Loop      none yet: " + (fromTop
                    ? "no run leads back to the " + LiftStationReach.StationName(lift, false)
                    : "draw a run from the " + LiftStationReach.StationName(lift, true));
            }

            var names = new List<string>();
            foreach (var r in loop.Runs) names.Add(r.Name);
            string state = loop.Working ? "working" : "lift " + lift.Operation.State.ToString().ToLowerInvariant();
            return string.Format(CultureInfo.InvariantCulture, "Loop      {0} up, ski {1} back down ({2:#,0} m) · {3}",
                lift.Name, string.Join(" → ", names), loop.SkiMeters, state);
        }
    }
}
