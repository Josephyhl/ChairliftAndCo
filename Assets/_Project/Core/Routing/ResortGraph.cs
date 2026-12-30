using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Routing
{
    /// <summary>What a place in the resort graph is.</summary>
    public enum ResortNodeKind
    {
        /// <summary>The base area: where guests arrive and leave.</summary>
        Base,

        /// <summary>A lift's bottom (load) station.</summary>
        LiftBottom,

        /// <summary>A lift's top (unload) station.</summary>
        LiftTop,

        /// <summary>A point on a trail where another trail forks off or merges in (or a trail's start or end there).</summary>
        Junction,

        /// <summary>A protected station site with no lift yet (trails may start or end there).</summary>
        Station,

        /// <summary>A trail end on open terrain: leads nowhere.</summary>
        Open,
    }

    /// <summary>How a guest moves along an edge.</summary>
    public enum ResortEdgeKind
    {
        /// <summary>Riding a lift from its bottom station to its top station.</summary>
        Lift,

        /// <summary>Skiing a piece of one trail downhill, from one place on it to the next.</summary>
        Trail,

        /// <summary>Walking between the base and a station, or between two nearby stations.</summary>
        Walk,
    }

    /// <summary>A place guests can be: the base, a lift station, a junction on a trail, a station site or an open trail end.</summary>
    public sealed class ResortNode
    {
        internal ResortNode(int index, ResortNodeKind kind, MapPoint point, string name, int liftId = 0, int trailId = 0, double distanceMeters = 0.0)
        {
            Index = index;
            Kind = kind;
            Point = point;
            Name = name;
            LiftId = liftId;
            TrailId = trailId;
            DistanceMeters = distanceMeters;
        }

        /// <summary>Position in <see cref="ResortGraph.Nodes"/>.</summary>
        public int Index { get; }

        public ResortNodeKind Kind { get; }
        public MapPoint Point { get; }

        /// <summary>"Base", "Lift 2 bottom station", "Main Street at 312 m", "Starter top station", "Trail 7 end".</summary>
        public string Name { get; }

        /// <summary>The lift of a lift station node, else 0.</summary>
        public int LiftId { get; }

        /// <summary>The trail a junction lies on (or whose open end this is), else 0.</summary>
        public int TrailId { get; }

        /// <summary>For a junction: horizontal distance along <see cref="TrailId"/>'s centerline from its start.</summary>
        public double DistanceMeters { get; }

        public override string ToString() => Name;
    }

    /// <summary>One directed connection: a lift ride up, a trail piece down, or a walk.</summary>
    public sealed class ResortEdge
    {
        internal ResortEdge(int index, ResortEdgeKind kind, ResortNode from, ResortNode to, double lengthMeters, int liftId = 0, int trailId = 0,
            double fromMeters = 0.0, double toMeters = 0.0)
        {
            Index = index;
            Kind = kind;
            From = from;
            To = to;
            LengthMeters = lengthMeters;
            LiftId = liftId;
            TrailId = trailId;
            FromMeters = fromMeters;
            ToMeters = toMeters;
        }

        public int Index { get; }
        public ResortEdgeKind Kind { get; }
        public ResortNode From { get; }
        public ResortNode To { get; }

        /// <summary>Horizontal length: along the trail, along the lift line, or straight for a walk.</summary>
        public double LengthMeters { get; }

        /// <summary>The lift ridden (lift edges), else 0.</summary>
        public int LiftId { get; }

        /// <summary>The trail skied (trail edges), else 0.</summary>
        public int TrailId { get; }

        /// <summary>For a trail edge: where on the trail it starts and ends, horizontal meters from the trail's start.</summary>
        public double FromMeters { get; }

        public double ToMeters { get; }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0}: {1} → {2} ({3:0} m)", Kind, From.Name, To.Name, LengthMeters);
    }

    /// <summary>Rules for the walking links.</summary>
    public sealed class ResortGraphSettings
    {
        /// <summary>
        /// A lift bottom station whose center lies within this distance of the base pad is reached on foot from the
        /// base (and back): only lifts right beside it (owner, Step 6.5a, D66; 400 m in D62). Lifts further away are
        /// linked by connector trails the player builds.
        /// </summary>
        public double BaseWalkMeters { get; set; } = 100.0;

        /// <summary>Two lift stations (not via the base) whose centers lie within this distance are joined on foot both ways.</summary>
        public double StationWalkMeters { get; set; } = 60.0;

        internal void Validate()
        {
            if (!(BaseWalkMeters >= 0.0 && BaseWalkMeters <= 1_000.0)) throw new ArgumentOutOfRangeException(nameof(BaseWalkMeters), BaseWalkMeters, "Must be 0–1,000 m.");
            if (!(StationWalkMeters >= 0.0 && StationWalkMeters <= 1_000.0)) throw new ArgumentOutOfRangeException(nameof(StationWalkMeters), StationWalkMeters, "Must be 0–1,000 m.");
        }
    }

    /// <summary>
    /// The resort as directed edges (Step 6.2, D62): lifts go up from their bottom to their top station,
    /// trails go down in pieces between the places where other trails fork off or merge in (connectors, from a
    /// lift's bottom station, included: Step 6.5a), and walks join
    /// the base with the lift bottoms beside it and nearby stations with each other. Trails meet only where
    /// one starts or ends on another (a junction the player made); two trails that merely cross share no node,
    /// so no route turns from one to the other. A trail end near several lifts is joined to each of them (D121). Built in a stable order (base, lifts by id, trails by id and
    /// distance), so equal resorts give equal graphs. Rebuilt when the network changes, never per frame.
    /// </summary>
    public sealed class ResortGraph
    {
        /// <summary>Junction positions closer than this along one trail are the same place.</summary>
        public const double SamePlaceMeters = 1e-6;

        readonly List<ResortNode> _nodes = new List<ResortNode>();
        readonly List<ResortEdge> _edges = new List<ResortEdge>();
        readonly List<List<ResortEdge>> _out = new List<List<ResortEdge>>();
        readonly List<List<ResortEdge>> _in = new List<List<ResortEdge>>();
        readonly Dictionary<int, ResortNode> _liftBottom = new Dictionary<int, ResortNode>();
        readonly Dictionary<int, ResortNode> _liftTop = new Dictionary<int, ResortNode>();
        readonly Dictionary<string, ResortNode> _stations = new Dictionary<string, ResortNode>();
        readonly Dictionary<int, List<ResortEdge>> _trailEdges = new Dictionary<int, List<ResortEdge>>();

        ResortGraph() { }

        public IReadOnlyList<ResortNode> Nodes => _nodes;
        public IReadOnlyList<ResortEdge> Edges => _edges;

        /// <summary>The base area: always node 0.</summary>
        public ResortNode Base => _nodes[0];

        public IReadOnlyList<ResortEdge> OutOf(ResortNode node) => _out[node.Index];
        public IReadOnlyList<ResortEdge> Into(ResortNode node) => _in[node.Index];

        public ResortNode LiftBottom(int liftId) => _liftBottom.TryGetValue(liftId, out var n) ? n : null;
        public ResortNode LiftTop(int liftId) => _liftTop.TryGetValue(liftId, out var n) ? n : null;

        /// <summary>The pieces of a trail from top to bottom (empty for an unknown trail).</summary>
        public IReadOnlyList<ResortEdge> PiecesOf(int trailId) => _trailEdges.TryGetValue(trailId, out var list) ? list : (IReadOnlyList<ResortEdge>)Array.Empty<ResortEdge>();

        public int CountOf(ResortEdgeKind kind)
        {
            int n = 0;
            foreach (var e in _edges) if (e.Kind == kind) n++;
            return n;
        }

        public int CountOf(ResortNodeKind kind)
        {
            int n = 0;
            foreach (var v in _nodes) if (v.Kind == kind) n++;
            return n;
        }

        /// <summary>Builds the graph of the built trails and lifts. <paramref name="basePad"/> is the base area (its center stands for the base).</summary>
        public static ResortGraph Build(TrailNetwork trails, LiftNetwork lifts, MapRect? basePad = null, ResortGraphSettings settings = null)
        {
            settings ??= new ResortGraphSettings();
            settings.Validate();
            var g = new ResortGraph();
            g.AddNode(ResortNodeKind.Base, basePad?.Center ?? default, "Base");

            // Lifts: one ride up each, by id.
            var liftList = new List<BuiltLift>();
            if (lifts != null) liftList.AddRange(lifts.Lifts);
            liftList.Sort((a, b) => a.Id.CompareTo(b.Id));
            foreach (var lift in liftList)
            {
                var bottom = g.AddNode(ResortNodeKind.LiftBottom, lift.Lower.Center, LiftStationReach.StationName(lift, false), liftId: lift.Id);
                var top = g.AddNode(ResortNodeKind.LiftTop, lift.Upper.Center, LiftStationReach.StationName(lift, true), liftId: lift.Id);
                g._liftBottom[lift.Id] = bottom;
                g._liftTop[lift.Id] = top;
                g.AddEdge(ResortEdgeKind.Lift, bottom, top, Distance(bottom.Point, top.Point), liftId: lift.Id);
            }

            // Walks: the base and the lift bottoms beside it; nearby stations with each other.
            foreach (var lift in liftList)
            {
                var bottom = g._liftBottom[lift.Id];
                bool atBase = lift.Report.UsesStarterLowerSite || basePad.HasValue && basePad.Value.DistanceTo(bottom.Point) <= settings.BaseWalkMeters;
                if (!atBase) continue;
                double meters = basePad.HasValue ? Distance(g.Base.Point, bottom.Point) : 0.0;
                g.AddEdge(ResortEdgeKind.Walk, g.Base, bottom, meters);
                g.AddEdge(ResortEdgeKind.Walk, bottom, g.Base, meters);
            }

            var stations = new List<ResortNode>();
            foreach (var lift in liftList)
            {
                stations.Add(g._liftBottom[lift.Id]);
                stations.Add(g._liftTop[lift.Id]);
            }

            for (int i = 0; i < stations.Count; i++)
            for (int j = i + 1; j < stations.Count; j++)
            {
                var a = stations[i];
                var b = stations[j];
                if (a.LiftId == b.LiftId) continue;
                double meters = Distance(a.Point, b.Point);
                if (meters > settings.StationWalkMeters) continue;
                if (g.Walks(a, g.Base) && g.Walks(b, g.Base)) continue; // already joined through the base
                g.AddEdge(ResortEdgeKind.Walk, a, b, meters);
                g.AddEdge(ResortEdgeKind.Walk, b, a, meters);
            }

            if (trails != null)
            {
                g.AddTrails(trails);
                foreach (var lift in liftList) g.AddSteps(lift, trails);
            }

            return g;
        }

        /// <summary>
        /// One trail end can serve several lifts (D121): where a trail starts or ends within reach of a station but is recorded at another lift's
        /// station or on another trail, guests step across. A start is reached from the station, an end reaches the bottom station, and two
        /// stations are joined both ways, like those that stand side by side.
        /// </summary>
        void AddSteps(BuiltLift lift, TrailNetwork trails)
        {
            var bottom = _liftBottom[lift.Id];
            var top = _liftTop[lift.Id];
            foreach (var t in trails.Trails)
            {
                if (PiecesOf(t.Id) is not { Count: > 0 } pieces) continue;
                var from = pieces[0].From;
                var to = pieces[pieces.Count - 1].To;
                // A fork from a run that begins at this station, or a merge into one that ends there, is joined to it already.
                if (Joined(from) && !(t.Start.IsJunction && Ends(t.Start.TrailId, true) == top) && Near(lift.Upper, t.Start.Point)) Step(top, from);
                if (from.Kind == ResortNodeKind.LiftTop && Near(lift.Lower, t.Start.Point)) Step(bottom, from);
                if (Joined(to) && !(t.End.IsJunction && Ends(t.End.TrailId, false) == bottom) && Near(lift.Lower, t.End.Point)) Step(to, bottom);
            }

            static bool Near(TerminalFootprint station, MapPoint end) => station.DistanceTo(end) <= LiftStationReach.ReachMeters;
            static bool Joined(ResortNode n) => n.Kind == ResortNodeKind.Junction || n.Kind == ResortNodeKind.LiftBottom || n.Kind == ResortNodeKind.LiftTop;

            ResortNode Ends(int trailId, bool start) => PiecesOf(trailId) is { Count: > 0 } p ? start ? p[0].From : p[p.Count - 1].To : null;

            void Step(ResortNode a, ResortNode b)
            {
                if (a == b) return;
                bool stations = a.Kind != ResortNodeKind.Junction && b.Kind != ResortNodeKind.Junction;
                double meters = Distance(a.Point, b.Point);
                if (!Walks(a, b)) AddEdge(ResortEdgeKind.Walk, a, b, meters);
                if (stations && !Walks(b, a)) AddEdge(ResortEdgeKind.Walk, b, a, meters);
            }
        }

        /// <summary>
        /// The same resort without the trails that are closed (Step 10.9). It shares places and pieces with this one, so a guest standing at a place of the
        /// one stands at the same place in the other.
        /// </summary>
        public ResortGraph Without(Func<int, bool> isClosed)
        {
            var g = new ResortGraph();
            foreach (var node in _nodes)
            {
                g._nodes.Add(node);
                g._out.Add(new List<ResortEdge>());
                g._in.Add(new List<ResortEdge>());
            }

            foreach (var edge in _edges)
            {
                if (edge.Kind == ResortEdgeKind.Trail && isClosed(edge.TrailId)) continue;
                g._edges.Add(edge);
                g._out[edge.From.Index].Add(edge);
                g._in[edge.To.Index].Add(edge);
            }

            foreach (var pair in _liftBottom) g._liftBottom.Add(pair.Key, pair.Value);
            foreach (var pair in _liftTop) g._liftTop.Add(pair.Key, pair.Value);
            foreach (var pair in _stations) g._stations.Add(pair.Key, pair.Value);
            foreach (var pair in _trailEdges) if (!isClosed(pair.Key)) g._trailEdges.Add(pair.Key, pair.Value);
            return g;
        }

        // Trail building state (only during Build).
        Dictionary<int, BuiltTrail> _trailById;
        Dictionary<int, double> _length;
        Dictionary<int, List<ResortNode>> _junctions;
        Dictionary<int, ResortNode> _startNode, _endNode;
        HashSet<int> _resolving;

        void AddTrails(TrailNetwork trails)
        {
            var list = new List<BuiltTrail>(trails.Trails);
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            _trailById = new Dictionary<int, BuiltTrail>();
            _length = new Dictionary<int, double>();
            foreach (var t in list)
            {
                _trailById[t.Id] = t;
                _length[t.Id] = Length(t.Centerline);
            }

            // Every place along each trail where another trail starts (a fork) or ends (a merge).
            var marks = new Dictionary<int, List<double>>();
            foreach (var t in list) marks[t.Id] = new List<double>();
            foreach (var t in list)
            foreach (var end in new[] { t.Start, t.End })
                if (end.IsJunction && _length.TryGetValue(end.TrailId, out double onLength))
                    marks[end.TrailId].Add(Math.Clamp(end.DistanceMeters, 0.0, onLength));

            // A junction node for each place inside a trail, trail by trail from the top; places at a trail's
            // very start or end are that end's own node (resolved below).
            _junctions = new Dictionary<int, List<ResortNode>>();
            foreach (var t in list)
            {
                var at = marks[t.Id];
                at.Sort();
                var nodes = new List<ResortNode>();
                double total = _length[t.Id];
                foreach (double d in at)
                {
                    if (d <= SamePlaceMeters || d >= total - SamePlaceMeters) continue;
                    if (nodes.Count > 0 && d - nodes[nodes.Count - 1].DistanceMeters <= SamePlaceMeters) continue;
                    nodes.Add(AddNode(ResortNodeKind.Junction, PointAlong(t.Centerline, d),
                        string.Format(CultureInfo.InvariantCulture, "{0} at {1:0} m", t.Name, d), trailId: t.Id, distanceMeters: d));
                }

                _junctions[t.Id] = nodes;
            }

            // Pieces: from the start's node through the junctions on the trail to the end's node.
            _startNode = new Dictionary<int, ResortNode>();
            _endNode = new Dictionary<int, ResortNode>();
            _resolving = new HashSet<int>();
            foreach (var t in list)
            {
                var path = new List<(ResortNode node, double at)> { (StartOf(t), 0.0) };
                foreach (var j in _junctions[t.Id]) path.Add((j, j.DistanceMeters));
                path.Add((EndOf(t), _length[t.Id]));

                var pieces = new List<ResortEdge>();
                for (int i = 0; i + 1 < path.Count; i++)
                {
                    var (a, from) = path[i];
                    var (b, to) = path[i + 1];
                    if (a == b) continue;
                    pieces.Add(AddEdge(ResortEdgeKind.Trail, a, b, to - from, trailId: t.Id, fromMeters: from, toMeters: to));
                }

                _trailEdges[t.Id] = pieces;
            }

            _trailById = null;
            _length = null;
            _junctions = null;
            _startNode = _endNode = null;
            _resolving = null;
        }

        ResortNode StartOf(BuiltTrail t) => EndOf(t, true);
        ResortNode EndOf(BuiltTrail t) => EndOf(t, false);

        /// <summary>The node a trail end touches: a lift station, a place on another trail, the base, a station site, or its own open end.</summary>
        ResortNode EndOf(BuiltTrail t, bool start)
        {
            var known = start ? _startNode : _endNode;
            if (known.TryGetValue(t.Id, out var node)) return node;
            var end = start ? t.Start : t.End;
            int key = start ? t.Id : -t.Id;
            node = null;
            switch (end.Kind)
            {
                case TrailEndKind.Lift:
                    node = end.IsUpperStation ? LiftTop(end.LiftId) : LiftBottom(end.LiftId); // null if the lift is gone
                    break;
                case TrailEndKind.Trail:
                    if (_trailById.TryGetValue(end.TrailId, out var on) && _resolving.Add(key))
                    {
                        node = PlaceOn(on, Math.Clamp(end.DistanceMeters, 0.0, _length[on.Id]));
                        _resolving.Remove(key);
                    }

                    break;
                case TrailEndKind.Station:
                    if (end.StationName == Terrain.StarterSites.BasePadZone)
                    {
                        node = Base;
                        break;
                    }

                    string name = end.StationName ?? "Station";
                    if (!_stations.TryGetValue(name, out node))
                    {
                        node = AddNode(ResortNodeKind.Station, end.Point, name);
                        _stations[name] = node;
                    }

                    break;
            }

            node ??= AddNode(ResortNodeKind.Open, end.Point, t.Name + (start ? " start" : " end"), trailId: t.Id, distanceMeters: start ? 0.0 : _length[t.Id]);
            known[t.Id] = node;
            return node;
        }

        /// <summary>The node at <paramref name="meters"/> along a trail: its start, its end, or the junction there.</summary>
        ResortNode PlaceOn(BuiltTrail trail, double meters)
        {
            if (meters <= SamePlaceMeters) return StartOf(trail);
            if (meters >= _length[trail.Id] - SamePlaceMeters) return EndOf(trail);
            ResortNode best = null;
            double bestGap = double.MaxValue;
            foreach (var j in _junctions[trail.Id])
            {
                double gap = Math.Abs(j.DistanceMeters - meters);
                if (gap < bestGap) { best = j; bestGap = gap; }
            }

            return best;
        }

        /// <summary>Whether guests walk straight from one place to the other.</summary>
        public bool Walks(ResortNode from, ResortNode to)
        {
            foreach (var e in _out[from.Index])
                if (e.Kind == ResortEdgeKind.Walk && e.To == to) return true;
            return false;
        }

        ResortNode AddNode(ResortNodeKind kind, MapPoint point, string name, int liftId = 0, int trailId = 0, double distanceMeters = 0.0)
        {
            var node = new ResortNode(_nodes.Count, kind, point, name, liftId, trailId, distanceMeters);
            _nodes.Add(node);
            _out.Add(new List<ResortEdge>());
            _in.Add(new List<ResortEdge>());
            return node;
        }

        ResortEdge AddEdge(ResortEdgeKind kind, ResortNode from, ResortNode to, double meters, int liftId = 0, int trailId = 0, double fromMeters = 0.0, double toMeters = 0.0)
        {
            var edge = new ResortEdge(_edges.Count, kind, from, to, meters, liftId, trailId, fromMeters, toMeters);
            _edges.Add(edge);
            _out[from.Index].Add(edge);
            _in[to.Index].Add(edge);
            return edge;
        }

        /// <summary>"Network   34 places · 5 lifts up · 52 trail pieces · 8 walks · 0 open ends".</summary>
        public string SummaryLine()
        {
            int open = CountOf(ResortNodeKind.Open);
            return string.Format(CultureInfo.InvariantCulture, "Network   {0} places · {1} lift{2} up · {3} trail piece{4} · {5} walk{6} · {7} open end{8}",
                _nodes.Count, CountOf(ResortEdgeKind.Lift), CountOf(ResortEdgeKind.Lift) == 1 ? "" : "s",
                CountOf(ResortEdgeKind.Trail), CountOf(ResortEdgeKind.Trail) == 1 ? "" : "s",
                CountOf(ResortEdgeKind.Walk), CountOf(ResortEdgeKind.Walk) == 1 ? "" : "s", open, open == 1 ? "" : "s");
        }

        internal static double Distance(MapPoint a, MapPoint b)
        {
            double de = b.East - a.East, dn = b.North - a.North;
            return Math.Sqrt(de * de + dn * dn);
        }

        /// <summary>Horizontal length of a polyline (the measure junction distances use).</summary>
        public static double Length(IReadOnlyList<MapPoint> line)
        {
            double sum = 0.0;
            for (int i = 1; i < line.Count; i++) sum += Distance(line[i - 1], line[i]);
            return sum;
        }

        /// <summary>The point <paramref name="meters"/> along a polyline (horizontal), clamped to its ends.</summary>
        public static MapPoint PointAlong(IReadOnlyList<MapPoint> line, double meters)
        {
            if (line.Count == 0) return default;
            if (meters <= 0.0) return line[0];
            double walked = 0.0;
            for (int i = 1; i < line.Count; i++)
            {
                double len = Distance(line[i - 1], line[i]);
                if (walked + len >= meters && len > 0.0)
                {
                    double t = (meters - walked) / len;
                    return new MapPoint(line[i - 1].East + t * (line[i].East - line[i - 1].East), line[i - 1].North + t * (line[i].North - line[i - 1].North));
                }

                walked += len;
            }

            return line[line.Count - 1];
        }
    }
}
