using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Routing
{
    /// <summary>A route through the resort graph: its edges in order and their total cost.</summary>
    public sealed class ResortPath
    {
        internal ResortPath(ResortNode from, ResortNode to, IReadOnlyList<ResortEdge> edges, double cost)
        {
            From = from;
            To = to;
            Edges = edges;
            Cost = cost;
            foreach (var e in edges) Meters += e.LengthMeters;
        }

        public ResortNode From { get; }
        public ResortNode To { get; }
        public IReadOnlyList<ResortEdge> Edges { get; }

        /// <summary>Sum of the edge costs the path was found with (meters unless another cost was given).</summary>
        public double Cost { get; }

        /// <summary>Horizontal meters along the path.</summary>
        public double Meters { get; }

        /// <summary>"walk to Lift 1 bottom station → ride Lift 1 → ski Birch Run → walk to Base".</summary>
        public string Describe(TrailNetwork trails = null)
        {
            var parts = new List<string>();
            foreach (var e in Edges)
            {
                string part = e.Kind switch
                {
                    ResortEdgeKind.Lift => "ride Lift " + e.LiftId,
                    ResortEdgeKind.Trail => "ski " + (trails?.Find(e.TrailId)?.Name ?? BuiltTrail.ClearingName(e.TrailId)),
                    _ => "walk to " + e.To.Name,
                };
                if (parts.Count > 0 && parts[parts.Count - 1] == part) continue; // pieces of one trail read as one
                parts.Add(part);
            }

            return parts.Count == 0 ? "stay" : string.Join(" → ", parts);
        }
    }

    /// <summary>Why a lift or trail is cut off from the base.</summary>
    public enum RouteIssueKind
    {
        /// <summary>Guests starting at the base cannot get to it.</summary>
        Unreachable,

        /// <summary>Guests can get to it, but from its end there is no way back to the base.</summary>
        NoWayBack,
    }

    /// <summary>One lift or trail cut off from the base, with the reason for the panel.</summary>
    public sealed class RouteIssue
    {
        internal RouteIssue(RouteIssueKind kind, string subject, string reason, int liftId = 0, int trailId = 0, ResortNode place = null)
        {
            Kind = kind;
            Subject = subject;
            Reason = reason;
            LiftId = liftId;
            TrailId = trailId;
            Place = place;
        }

        public RouteIssueKind Kind { get; }

        /// <summary>The lift's or trail's name.</summary>
        public string Subject { get; }

        /// <summary>"ends on open terrain", "no run from its top station", "not reachable from the base".</summary>
        public string Reason { get; }

        public int LiftId { get; }
        public int TrailId { get; }

        /// <summary>The disconnected exit: where a guest would be stranded (null for an unreachable one).</summary>
        public ResortNode Place { get; }

        /// <summary>"Meadow ends on open terrain".</summary>
        public override string ToString() => Subject + " " + Reason;
    }

    /// <summary>
    /// Which places guests can get to from a start and which lead back to a goal (Step 6.3, D63), over the edges
    /// an optional filter allows (open lifts, trails a skill group may ski). The base is both start and goal
    /// for a visit: <see cref="FromBase"/>. Lifts and trails that cannot be reached, or whose end leads nowhere
    /// back, are reported as <see cref="RouteIssue"/>s naming the disconnected exit.
    /// </summary>
    public sealed class ResortReach
    {
        readonly bool[] _reaches;
        readonly bool[] _returns;
        readonly Func<ResortEdge, bool> _allowed;

        ResortReach(ResortGraph graph, ResortNode start, ResortNode goal, Func<ResortEdge, bool> allowed)
        {
            Graph = graph ?? throw new ArgumentNullException(nameof(graph));
            Start = start ?? throw new ArgumentNullException(nameof(start));
            Goal = goal ?? throw new ArgumentNullException(nameof(goal));
            _allowed = allowed;
            _reaches = Spread(graph, start, allowed, forward: true);
            _returns = Spread(graph, goal, allowed, forward: false);
        }

        public ResortGraph Graph { get; }
        public ResortNode Start { get; }
        public ResortNode Goal { get; }

        /// <summary>From <paramref name="start"/> and back to <paramref name="goal"/> (both the base when omitted).</summary>
        public static ResortReach Of(ResortGraph graph, ResortNode start = null, ResortNode goal = null, Func<ResortEdge, bool> allowed = null) =>
            new ResortReach(graph, start ?? graph?.Base, goal ?? graph?.Base, allowed);

        /// <summary>A visit: from the base and back to it.</summary>
        public static ResortReach FromBase(ResortGraph graph, Func<ResortEdge, bool> allowed = null) => Of(graph, null, null, allowed);

        public bool Allows(ResortEdge edge) => _allowed == null || _allowed(edge);

        /// <summary>Whether guests can get from the start to <paramref name="node"/>.</summary>
        public bool Reaches(ResortNode node) => _reaches[node.Index];

        /// <summary>Whether guests at <paramref name="node"/> can get to the goal.</summary>
        public bool Returns(ResortNode node) => _returns[node.Index];

        /// <summary>Places guests can get to but not back from: where they would be stranded.</summary>
        public List<ResortNode> Stranded()
        {
            var list = new List<ResortNode>();
            foreach (var n in Graph.Nodes)
                if (_reaches[n.Index] && !_returns[n.Index]) list.Add(n);
            return list;
        }

        /// <summary>
        /// Lifts (by id) and trails (by id) cut off from the base: unreachable ones, and reachable ones whose end has
        /// no way back. Lifts and trails the filter leaves out (a closed lift, a run too hard for the group) are
        /// not reported themselves, only what they cut off.
        /// </summary>
        public List<RouteIssue> Issues(TrailNetwork trails, LiftNetwork lifts)
        {
            var issues = new List<RouteIssue>();
            var liftIds = new List<int>();
            if (lifts != null) foreach (var l in lifts.Lifts) liftIds.Add(l.Id);
            liftIds.Sort();
            foreach (int id in liftIds)
            {
                var lift = lifts.Find(id);
                var bottom = Graph.LiftBottom(id);
                var top = Graph.LiftTop(id);
                if (bottom == null || top == null) continue;
                ResortEdge ride = null;
                foreach (var e in Graph.OutOf(bottom))
                    if (e.Kind == ResortEdgeKind.Lift) ride = e;
                if (ride == null || !Allows(ride)) continue;
                if (!Reaches(bottom))
                    issues.Add(new RouteIssue(RouteIssueKind.Unreachable, lift.Name, "is not reachable from the base", liftId: id));
                else if (!Returns(top))
                    issues.Add(new RouteIssue(RouteIssueKind.NoWayBack, lift.Name, HasAllowedExit(top) ? "has no way back to the base from its top" : "has no run from its top station", liftId: id, place: top));
            }

            var trailList = new List<BuiltTrail>();
            if (trails != null) trailList.AddRange(trails.Trails);
            trailList.Sort((a, b) => a.Id.CompareTo(b.Id));
            foreach (var t in trailList)
            {
                var pieces = Graph.PiecesOf(t.Id);
                if (pieces.Count == 0) continue;
                bool allowed = true;
                foreach (var p in pieces) allowed &= Allows(p);
                if (!allowed) continue;
                var start = pieces[0].From;
                var end = pieces[pieces.Count - 1].To;
                if (!Reaches(start))
                    issues.Add(new RouteIssue(RouteIssueKind.Unreachable, t.Name, "is not reachable from the base", trailId: t.Id));
                else if (!Returns(end))
                    issues.Add(new RouteIssue(RouteIssueKind.NoWayBack, t.Name, EndReason(end, trails), trailId: t.Id, place: end));
            }

            return issues;
        }

        bool HasAllowedExit(ResortNode node)
        {
            foreach (var e in Graph.OutOf(node))
                if (Allows(e)) return true;
            return false;
        }

        string EndReason(ResortNode end, TrailNetwork trails)
        {
            switch (end.Kind)
            {
                case ResortNodeKind.Open: return "ends on open terrain";
                case ResortNodeKind.Station: return "ends at the " + end.Name + ", which has no lift";
                case ResortNodeKind.LiftBottom: return "ends at the " + end.Name + ", which leads nowhere back";
                case ResortNodeKind.Junction:
                    string joined = trails?.Find(end.TrailId)?.Name ?? BuiltTrail.ClearingName(end.TrailId);
                    return "joins " + joined + ", which leads nowhere back";
                default: return "has no way back to the base";
            }
        }

        /// <summary>
        /// "Routes    from the base: 5 lifts and 21 trails, all lead back" or "Routes    2 cut off: Meadow ends on
        /// open terrain · Lift 5 has no run from its top station".
        /// </summary>
        public string SummaryLine(TrailNetwork trails, LiftNetwork lifts, int shown = 2)
        {
            var issues = Issues(trails, lifts);
            if (issues.Count == 0)
            {
                int liftCount = 0, trailCount = 0;
                if (lifts != null)
                    foreach (var l in lifts.Lifts)
                        if (Graph.LiftBottom(l.Id) != null && Reaches(Graph.LiftBottom(l.Id))) liftCount++;
                if (trails != null)
                    foreach (var t in trails.Trails)
                    {
                        var pieces = Graph.PiecesOf(t.Id);
                        if (pieces.Count > 0 && Reaches(pieces[0].From) && Allows(pieces[0])) trailCount++;
                    }

                return string.Format(CultureInfo.InvariantCulture, "Routes    from the base: {0} lift{1} and {2} trail{3}, all lead back",
                    liftCount, liftCount == 1 ? "" : "s", trailCount, trailCount == 1 ? "" : "s");
            }

            var parts = new List<string>();
            for (int i = 0; i < issues.Count && i < shown; i++) parts.Add(issues[i].ToString());
            string more = issues.Count > shown ? string.Format(CultureInfo.InvariantCulture, " · {0} more", issues.Count - shown) : "";
            return string.Format(CultureInfo.InvariantCulture, "Routes    {0} cut off: {1}{2}", issues.Count, string.Join(" · ", parts), more);
        }

        static bool[] Spread(ResortGraph graph, ResortNode from, Func<ResortEdge, bool> allowed, bool forward)
        {
            var seen = new bool[graph.Nodes.Count];
            var todo = new Queue<ResortNode>();
            seen[from.Index] = true;
            todo.Enqueue(from);
            while (todo.Count > 0)
            {
                var node = todo.Dequeue();
                foreach (var e in forward ? graph.OutOf(node) : graph.Into(node))
                {
                    if (allowed != null && !allowed(e)) continue;
                    var next = forward ? e.To : e.From;
                    if (seen[next.Index]) continue;
                    seen[next.Index] = true;
                    todo.Enqueue(next);
                }
            }

            return seen;
        }
    }

    /// <summary>Shortest routes and the usual edge filters (Step 6.3).</summary>
    public static class ResortPaths
    {
        /// <summary>
        /// The cheapest route from <paramref name="from"/> to <paramref name="to"/> over allowed edges (cost: meters
        /// unless given), or null when there is none. Ties go to the route found through lower node and edge
        /// indices, so the same graph always gives the same route.
        /// </summary>
        public static ResortPath Shortest(ResortGraph graph, ResortNode from, ResortNode to, Func<ResortEdge, bool> allowed = null, Func<ResortEdge, double> cost = null)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            if (from == null) throw new ArgumentNullException(nameof(from));
            if (to == null) throw new ArgumentNullException(nameof(to));
            cost ??= e => e.LengthMeters;
            int n = graph.Nodes.Count;
            var best = new double[n];
            var via = new ResortEdge[n];
            var done = new bool[n];
            for (int i = 0; i < n; i++) best[i] = double.PositiveInfinity;
            best[from.Index] = 0.0;
            var open = new SortedSet<(double cost, int node)> { (0.0, from.Index) };
            while (open.Count > 0)
            {
                var (c, at) = open.Min;
                open.Remove(open.Min);
                if (done[at]) continue;
                done[at] = true;
                if (at == to.Index) break;
                foreach (var e in graph.OutOf(graph.Nodes[at]))
                {
                    if (allowed != null && !allowed(e)) continue;
                    double step = cost(e);
                    if (double.IsNaN(step) || step < 0.0) throw new ArgumentException("Edge costs must not be negative: " + e + ".", nameof(cost));
                    double next = c + step;
                    int j = e.To.Index;
                    if (done[j] || next >= best[j]) continue;
                    if (!double.IsPositiveInfinity(best[j])) open.Remove((best[j], j));
                    best[j] = next;
                    via[j] = e;
                    open.Add((next, j));
                }
            }

            if (double.IsPositiveInfinity(best[to.Index])) return null;
            var edges = new List<ResortEdge>();
            for (int at = to.Index; at != from.Index; at = via[at].From.Index) edges.Insert(0, via[at]);
            return new ResortPath(from, to, edges, best[to.Index]);
        }

        /// <summary>Lift edges only for lifts that are open (boarding); trail and walk edges always.</summary>
        public static Func<ResortEdge, bool> OpenLifts(LiftNetwork lifts) => e =>
            e.Kind != ResortEdgeKind.Lift || lifts?.Find(e.LiftId)?.Operation.State == LiftState.Open;

        /// <summary>Trail edges only for trails rated <paramref name="hardest"/> or easier; lift and walk edges always.</summary>
        public static Func<ResortEdge, bool> TrailsUpTo(TrailNetwork trails, DifficultyLevel hardest) => e =>
            e.Kind != ResortEdgeKind.Trail || trails?.Find(e.TrailId) is BuiltTrail t && t.Difficulty.Level <= hardest;

        /// <summary>Edges both filters allow (a null filter allows everything).</summary>
        public static Func<ResortEdge, bool> Both(Func<ResortEdge, bool> a, Func<ResortEdge, bool> b) =>
            a == null ? b : b == null ? a : e => a(e) && b(e);
    }
}
