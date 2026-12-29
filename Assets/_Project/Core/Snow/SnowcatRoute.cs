using System;
using System.Collections.Generic;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Snow
{
    /// <summary>
    /// Where snowcats can drive: along every trail, up or down, along the walks between stations, and across the open ground by the base. A resort whose trails
    /// hang together lets them reach every one from the garage; to a trail that is cut off they take the straight line.
    /// </summary>
    sealed class SnowcatWays
    {
        const double StepMeters = 10.0, GroundMeters = 300.0;

        readonly ResortGraph _graph;
        readonly TrailNetwork _trails;

        public SnowcatWays(ResortGraph graph, TrailNetwork trails)
        {
            _graph = graph;
            _trails = trails;
        }

        /// <summary>A place on a trail, or anywhere (trail 0).</summary>
        public readonly struct Place
        {
            public Place(MapPoint point, int trailId = 0, double meters = 0.0)
            {
                Point = point;
                TrailId = trailId;
                Meters = meters;
            }

            public readonly MapPoint Point;
            public readonly int TrailId;
            public readonly double Meters;
        }

        public Place On(BuiltTrail trail, double meters) => new Place(ResortGraph.PointAlong(trail.Centerline, meters), trail.Id, meters);

        /// <summary>The centerline of a trail between two places on it, in the direction driven, shifted to the left of the way down.</summary>
        public static List<MapPoint> Along(BuiltTrail trail, double from, double to, double shift = 0.0)
        {
            var line = trail.Centerline;
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Abs(to - from) / StepMeters));
            var points = new List<MapPoint>(steps + 1);
            for (int i = 0; i <= steps; i++)
            {
                double at = from + (to - from) * i / steps;
                var p = ResortGraph.PointAlong(line, at);
                if (shift != 0.0)
                {
                    MapPoint a = ResortGraph.PointAlong(line, at - 6.0), b = ResortGraph.PointAlong(line, at + 6.0);
                    double length = Math.Max(1e-6, ResortGraph.Distance(a, b));
                    p = new MapPoint(p.East - shift * (b.North - a.North) / length, p.North + shift * (b.East - a.East) / length);
                }

                points.Add(p);
            }

            return points;
        }

        /// <summary>The way from one place to another.</summary>
        public List<MapPoint> Between(Place from, Place to)
        {
            if (from.TrailId != 0 && from.TrailId == to.TrailId) return Along(_trails.Find(from.TrailId), from.Meters, to.Meters);
            int n = _graph.Nodes.Count;
            var cost = new double[n];
            var via = new (int Node, ResortEdge Edge)[n];
            var done = new bool[n];
            for (int i = 0; i < n; i++)
            {
                cost[i] = Entry(from, _graph.Nodes[i]);
                via[i] = (-1, null);
            }

            while (true)
            {
                int at = -1;
                for (int i = 0; i < n; i++) if (!done[i] && !double.IsInfinity(cost[i]) && (at < 0 || cost[i] < cost[at])) at = i;
                if (at < 0) break;
                done[at] = true;
                foreach (var edge in _graph.OutOf(_graph.Nodes[at])) Reach(at, edge.To.Index, edge);
                foreach (var edge in _graph.Into(_graph.Nodes[at])) Reach(at, edge.From.Index, edge);
            }

            int end = -1;
            double best = double.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                double total = cost[i] + Entry(to, _graph.Nodes[i]);
                if (!(total < best)) continue;
                best = total;
                end = i;
            }

            if (end < 0) return new List<MapPoint> { from.Point, to.Point };
            var legs = new List<List<MapPoint>> { Step(to, _graph.Nodes[end], true) };
            int node = end;
            while (via[node].Node >= 0)
            {
                var (before, edge) = via[node];
                bool down = edge.From.Index == before;
                legs.Add(edge.Kind == ResortEdgeKind.Trail ? Along(_trails.Find(edge.TrailId), down ? edge.FromMeters : edge.ToMeters, down ? edge.ToMeters : edge.FromMeters)
                    : new List<MapPoint> { _graph.Nodes[before].Point, _graph.Nodes[node].Point });
                node = before;
            }

            legs.Add(Step(from, _graph.Nodes[node], false));
            legs.Reverse();
            var way = new List<MapPoint>();
            foreach (var leg in legs)
                foreach (var point in leg)
                    if (way.Count == 0 || ResortGraph.Distance(way[way.Count - 1], point) > 0.01) way.Add(point);
            return way;

            void Reach(int a, int b, ResortEdge edge)
            {
                if (edge.Kind == ResortEdgeKind.Lift || done[b] || cost[a] + edge.LengthMeters >= cost[b]) return;
                cost[b] = cost[a] + edge.LengthMeters;
                via[b] = (a, edge);
            }
        }

        /// <summary>How far a place is from a node it touches; infinite for others.</summary>
        double Entry(Place place, ResortNode node)
        {
            if (place.TrailId == 0)
            {
                double meters = ResortGraph.Distance(place.Point, node.Point);
                return meters <= GroundMeters ? meters : double.PositiveInfinity;
            }

            double on = On(place.TrailId, node, place.Meters);
            return double.IsNaN(on) ? double.PositiveInfinity : Math.Abs(on - place.Meters);
        }

        /// <summary>Where along a trail a node lies, for the piece that has the given place on it; not a number when it is not one of its ends.</summary>
        double On(int trailId, ResortNode node, double meters)
        {
            foreach (var piece in _graph.PiecesOf(trailId))
            {
                if (meters < piece.FromMeters - 0.01 || meters > piece.ToMeters + 0.01) continue;
                if (piece.From == node) return piece.FromMeters;
                if (piece.To == node) return piece.ToMeters;
            }

            return double.NaN;
        }

        List<MapPoint> Step(Place place, ResortNode node, bool arrive)
        {
            var step = place.TrailId == 0 ? new List<MapPoint> { place.Point, node.Point } : Along(_trails.Find(place.TrailId), place.Meters, On(place.TrailId, node, place.Meters));
            if (arrive) step.Reverse();
            return step;
        }
    }

    /// <summary>One snowcat's way through a night: where it is at any moment and when each stretch is done. It follows from its jobs alone and is never stored.</summary>
    sealed class SnowcatRoute
    {
        readonly struct Leg
        {
            public Leg(double from, double to, List<MapPoint> line, bool grooms, int trailId, int pass, double topMeters, double bottomMeters, bool down)
            {
                From = from;
                To = to;
                Line = line;
                Length = ResortGraph.Length(line);
                Grooms = grooms;
                TrailId = trailId;
                Pass = pass;
                TopMeters = topMeters;
                BottomMeters = bottomMeters;
                Down = down;
            }

            public readonly double From, To, Length, TopMeters, BottomMeters;
            public readonly List<MapPoint> Line;
            public readonly bool Grooms, Down;
            public readonly int TrailId, Pass;

            /// <summary>The hour at which this pass has gone over a stretch.</summary>
            public double Over(in SnowSegment segment)
            {
                double share = Down ? (segment.ToMeters - TopMeters) / (BottomMeters - TopMeters) : (BottomMeters - segment.FromMeters) / (BottomMeters - TopMeters);
                return From + Math.Clamp(share, 0.0, 1.0) * (To - From);
            }
        }

        readonly Snowcat _cat;
        readonly MapPoint _parking;
        readonly List<Leg> _legs = new List<Leg>();
        readonly List<(int TrailId, int Segment, double At)> _done = new List<(int, int, double)>();
        readonly Dictionary<(int, int), List<double>> _passes = new Dictionary<(int, int), List<double>>();
        double _worked;

        SnowcatRoute(Snowcat cat, MapPoint parking, double startsAt)
        {
            _cat = cat;
            _parking = parking;
            StartsAt = EndsAt = startsAt;
        }

        public double StartsAt { get; }
        public double EndsAt { get; private set; }

        /// <summary>When each stretch is finished, in order of time.</summary>
        public IReadOnlyList<(int TrailId, int Segment, double At)> Done => _done;

        public static SnowcatRoute Of(Snowcat cat, GroomingSettings s, MountainSnow snow, SnowcatWays ways, MapPoint parking, double startsAt)
        {
            var route = new SnowcatRoute(cat, parking, startsAt);
            double perHour = s.Of(cat.Kind).SquareMetersPerNight / s.HoursANight;
            var at = new SnowcatWays.Place(parking);
            foreach (var job in cat.Jobs)
            {
                var trail = snow.Of(job.TrailId);
                if (trail == null || job.To >= trail.Segments.Count) continue;
                double top = trail.Segments[job.From].FromMeters, bottom = trail.Segments[job.To].ToMeters, area = 0.0;
                for (int i = job.From; i <= job.To; i++) area += trail.Segments[i].AreaSquareMeters;

                // It begins at whichever end is nearer, and goes up and down in lanes from one edge to the other.
                var toTop = ways.Between(at, ways.On(trail.Trail, top));
                var toBottom = ways.Between(at, ways.On(trail.Trail, bottom));
                bool down = ResortGraph.Length(toTop) <= ResortGraph.Length(toBottom);
                route.Drive(down ? toTop : toBottom, s, job.TrailId);
                double width = trail.Trail.WidthMeters;
                int passes = Math.Max(1, (int)Math.Ceiling(width / s.PassMeters - 1e-9));
                for (int pass = 0; pass < passes; pass++, down = !down)
                {
                    double shift = width * ((pass + 0.5) / passes - 0.5);
                    route.Groom(SnowcatWays.Along(trail.Trail, down ? top : bottom, down ? bottom : top, shift), area / passes / perHour, job.TrailId, pass, top, bottom, down);
                    for (int i = job.From; i <= job.To; i++)
                    {
                        double over = route._legs[route._legs.Count - 1].Over(trail.Segments[i]);
                        if (!route._passes.TryGetValue((job.TrailId, i), out var times)) route._passes[(job.TrailId, i)] = times = new List<double>();
                        times.Add(over);
                        if (pass == passes - 1) route._done.Add((job.TrailId, i, over));
                    }
                }

                at = ways.On(trail.Trail, down ? top : bottom); // the direction of the pass that would come next
            }

            route.Drive(ways.Between(at, new SnowcatWays.Place(parking)), s, 0);
            route._done.Sort((a, b) => a.At != b.At ? a.At.CompareTo(b.At) : a.Segment.CompareTo(b.Segment));
            return route;
        }

        void Drive(List<MapPoint> way, GroomingSettings s, int trailId) => Add(new Leg(EndsAt, EndsAt + ResortGraph.Length(way) / s.DrivesMetersPerSecond / 3600.0, way, false, trailId, 0, 0.0, 0.0, false));

        void Groom(List<MapPoint> lane, double hours, int trailId, int pass, double top, double bottom, bool down)
        {
            _worked += hours;
            Add(new Leg(EndsAt, EndsAt + hours, lane, true, trailId, pass, top, bottom, down));
        }

        void Add(Leg leg)
        {
            _legs.Add(leg);
            EndsAt = leg.To;
        }

        /// <summary>The part of the passes over a stretch that are done.</summary>
        public double ShareOf(int trailId, int segment, double hours)
        {
            if (!_passes.TryGetValue((trailId, segment), out var times)) return 0.0;
            int done = 0;
            foreach (double at in times) if (at <= hours) done++;
            return done / (double)times.Count;
        }

        public GroomerView At(double hours)
        {
            double worked = 0.0;
            foreach (var leg in _legs)
            {
                if (hours >= leg.To)
                {
                    if (leg.Grooms) worked += leg.To - leg.From;
                    continue;
                }

                double share = leg.To > leg.From ? Math.Clamp((hours - leg.From) / (leg.To - leg.From), 0.0, 1.0) : 1.0, meters = share * leg.Length;
                if (leg.Grooms) worked += hours - leg.From;
                MapPoint at = ResortGraph.PointAlong(leg.Line, meters), before = ResortGraph.PointAlong(leg.Line, meters - 2.0), after = ResortGraph.PointAlong(leg.Line, meters + 2.0);
                double heading = (Math.Atan2(after.East - before.East, after.North - before.North) * 180.0 / Math.PI + 360.0) % 360.0;
                return new GroomerView(_cat.Id, _cat.Kind, leg.Grooms ? GroomerActivity.Grooming : GroomerActivity.Driving, at, heading, leg.TrailId, _worked > 0.0 ? worked / _worked : 0.0);
            }

            return new GroomerView(_cat.Id, _cat.Kind, GroomerActivity.Parked, _parking, 90.0, 0, 1.0);
        }
    }
}
