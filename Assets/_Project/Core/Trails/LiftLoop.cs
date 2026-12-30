using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Routing;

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
        /// chain of trails leads from its top station back to its bottom station. It is found on the resort's <paramref name="graph"/>, by the ways guests
        /// really take (D121): a run that begins at the top of a lift close by, or ends at the bottom of one, counts too. Without a graph only the
        /// trails joined to this lift itself do.
        /// </summary>
        public static LiftLoop Find(BuiltLift lift, TrailNetwork trails, ResortGraph graph = null)
        {
            if (lift == null) throw new ArgumentNullException(nameof(lift));
            if (trails == null || trails.Count == 0) return null;
            graph ??= Alone(lift, trails);
            ResortNode top = graph.LiftTop(lift.Id), bottom = graph.LiftBottom(lift.Id);
            if (top == null || bottom == null) return null;

            // Dijkstra over the edges of the graph: fewest trails first, then fewest meters skied.
            int n = graph.Edges.Count;
            var cost = new (int Trails, double Meters)[n];
            var via = new int[n];
            var done = new bool[n];
            for (int i = 0; i < n; i++) (cost[i], via[i]) = ((int.MaxValue, 0.0), -1);
            Start(top);
            foreach (var step in graph.OutOf(top))
                if (RunOptions.IsStepToRuns(step)) Start(step.To);

            while (true)
            {
                int at = -1;
                for (int i = 0; i < n; i++)
                    if (!done[i] && cost[i].Trails < int.MaxValue && (at < 0 || Less(cost[i], cost[at]))) at = i;
                if (at < 0) return null;
                done[at] = true;
                var edge = graph.Edges[at];
                if (edge.To == bottom) return new LiftLoop(lift, Chain(graph, at, via, trails), cost[at].Meters);
                foreach (var next in graph.OutOf(edge.To))
                {
                    bool skis = next.Kind == ResortEdgeKind.Trail;
                    // Down at a lift's line guests walk on to another; up here only from the end of a run to a line beside it.
                    if (!skis && (next.Kind != ResortEdgeKind.Walk || edge.To.Kind != ResortNodeKind.LiftBottom && edge.To.Kind != ResortNodeKind.Base && !RunOptions.IsStepToLift(next))) continue;
                    bool same = skis && edge.Kind == ResortEdgeKind.Trail && edge.TrailId == next.TrailId;
                    Reach(next, at, (cost[at].Trails + (skis && !same ? 1 : 0), cost[at].Meters + (skis ? next.LengthMeters : 0.0)));
                }
            }

            void Start(ResortNode node)
            {
                foreach (var e in graph.OutOf(node))
                    if (e.Kind == ResortEdgeKind.Trail) Reach(e, -1, (1, e.LengthMeters));
            }

            void Reach(ResortEdge e, int from, (int Trails, double Meters) now)
            {
                if (done[e.Index] || !Less(now, cost[e.Index])) return;
                cost[e.Index] = now;
                via[e.Index] = from;
            }

            static bool Less((int Trails, double Meters) a, (int Trails, double Meters) b) => a.Trails != b.Trails ? a.Trails < b.Trails : a.Meters < b.Meters;
        }

        /// <summary>The graph of a resort that has only this lift.</summary>
        static ResortGraph Alone(BuiltLift lift, TrailNetwork trails)
        {
            var lifts = new LiftNetwork();
            lifts.Add(lift);
            return ResortGraph.Build(trails, lifts);
        }

        /// <summary>The trails skied up to the edge <paramref name="last"/>, each once for every time it is entered.</summary>
        static List<BuiltTrail> Chain(ResortGraph graph, int last, int[] via, TrailNetwork trails)
        {
            var chain = new List<BuiltTrail>();
            int after = 0;
            for (int i = last; i >= 0; i = via[i])
            {
                int id = graph.Edges[i].TrailId;
                if (id != 0 && id != after) chain.Insert(0, trails.Find(id));
                after = id;
            }

            return chain;
        }

        /// <summary>
        /// How lifts serve a trail, for its panel line: "on Lift 1's loop" when it is part of a lift's loop,
        /// "served by Lift 1 (no way back to a lift yet)" when it starts at a lift's top station but leads to
        /// no loop, or null when no lift serves it. Skiers arrive in M5–M6; until then a trail stays closed.
        /// </summary>
        public static string ServiceOf(BuiltTrail trail, LiftNetwork lifts, TrailNetwork trails, ResortGraph graph = null)
        {
            if (trail == null || lifts == null) return null;
            graph ??= ResortGraph.Build(trails, lifts);
            foreach (var lift in lifts.Lifts)
            {
                var loop = Find(lift, trails, graph);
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
        public static string Describe(BuiltLift lift, TrailNetwork trails, ResortGraph graph = null)
        {
            var loop = Find(lift, trails, graph);
            if (loop == null)
            {
                bool fromTop = false;
                if (trails != null && trails.Count > 0)
                {
                    graph ??= Alone(lift, trails);
                    var top = graph.LiftTop(lift.Id);
                    if (top != null) fromTop = graph.OutOf(top).Any(e => e.Kind == ResortEdgeKind.Trail || RunOptions.IsStepToRuns(e));
                }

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
