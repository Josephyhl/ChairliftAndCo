using System;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>
    /// Where the rope of a built lift is drawn (art pass 2, owner A8). The checked line meets both terminals 8 m above
    /// the ground, which would leave the chairs hanging five meters over the people boarding them; real lifts bring
    /// the rope down to boarding height at the station. So the drawn rope is level through each station, runs from the
    /// station's mouth straight (with its sag) to the nearest tower, and is the checked line everywhere else. Only the
    /// picture changes: the loop, chair positions in plan, timing, clearance checks and costs keep using the checked line.
    /// </summary>
    public sealed class LiftDisplayLine
    {
        /// <summary>Rope above the ground at a terminal where the ground allows it: seats about 0.8 m over the snow.</summary>
        public const double BoardingRopeMeters = 3.4;

        /// <summary>Ground near the terminals is kept at least this far under the drawn rope (seats clear it by 0.7 m).</summary>
        public const double LowestRopeMeters = 3.3;

        /// <summary>The part between a terminal and its nearest tower.</summary>
        readonly struct EndSpan
        {
            public EndSpan(double level, double length, double terminalMeters, double towerMeters, double sagMeters)
            {
                Level = level;
                Length = length;
                TerminalMeters = terminalMeters;
                TowerMeters = towerMeters;
                SagMeters = sagMeters;
            }

            public readonly double Level, Length, TerminalMeters, TowerMeters, SagMeters;

            public double Share(double x) => x <= Level ? 0.0 : Math.Min(1.0, (x - Level) / (Length - Level));

            /// <summary>Rope elevation at <paramref name="x"/> meters from the terminal toward the tower.</summary>
            public double ElevationAt(double x)
            {
                double t = Share(x);
                return TerminalMeters + (TowerMeters - TerminalMeters) * t - 4.0 * SagMeters * t * (1.0 - t);
            }
        }

        readonly LiftTowerPlan _plan;
        readonly MapPoint _lower;
        readonly double _east, _north, _length;
        readonly EndSpan? _first, _last;

        LiftDisplayLine(LiftTowerPlan plan, TerminalFootprint lower, EndSpan? first, EndSpan? last)
        {
            _plan = plan;
            _lower = lower.Center;
            _east = lower.DirectionEast;
            _north = lower.DirectionNorth;
            _length = plan.Profile.LengthMeters;
            _first = first;
            _last = last;
        }

        /// <summary>Elevation of the drawn rope at each terminal.</summary>
        public double LowerMeters => ElevationAt(0.0);
        public double UpperMeters => ElevationAt(_length);

        /// <summary>Elevation of the drawn rope at a horizontal distance up the line from the lower terminal (level beyond the ends, where it turns).</summary>
        public double ElevationAt(double distanceMeters)
        {
            double d = Math.Max(0.0, Math.Min(_length, distanceMeters));
            if (_first.HasValue && d < _first.Value.Length) return _first.Value.ElevationAt(d);
            if (_last.HasValue && _length - d < _last.Value.Length) return _last.Value.ElevationAt(_length - d);
            return _plan.LineAt(d);
        }

        /// <summary>How far the drawn rope lies below the checked line at a point of the loop.</summary>
        public double DropAt(MapPoint point)
        {
            double d = DistanceOf(point);
            return _plan.LineAt(Math.Max(0.0, Math.Min(_length, d))) - ElevationAt(d);
        }

        /// <summary>Horizontal distance up the line of a point beside it.</summary>
        public double DistanceOf(MapPoint point) => (point.East - _lower.East) * _east + (point.North - _lower.North) * _north;

        /// <summary>
        /// The drawn line of a complete placement, level for <paramref name="levelMeters"/> in front of each terminal;
        /// null if the placement has no cable. A line without towers is drawn as checked. <paramref name="raiseMeters"/>
        /// lifts it at the terminals for carriers that hang deeper than a chair (D73: cabins).
        /// </summary>
        public static LiftDisplayLine For(LiftPlacementReport report, TerrainQuery query, double levelMeters, double raiseMeters = 0.0)
        {
            if (report == null) throw new ArgumentNullException(nameof(report));
            if (query == null) throw new ArgumentNullException(nameof(query));
            if (report.Cable == null || !report.Lower.HasValue || !report.Upper.HasValue) return null;
            var plan = report.Towers;
            var towers = plan.Towers;
            if (towers.Count == 0) return new LiftDisplayLine(plan, report.Lower.Value, null, null);

            double length = plan.Profile.LengthMeters, radius = report.Cable.BullwheelRadiusMeters;
            var a = towers[0];
            var b = towers[towers.Count - 1];
            var first = End(plan, query, report.Lower.Value.Center, radius, levelMeters, a.DistanceMeters, a.TopMeters, plan.Spans[0].SagMeters, raiseMeters, fromLower: true);
            var last = End(plan, query, report.Upper.Value.Center, radius, levelMeters, length - b.DistanceMeters, b.TopMeters, plan.Spans[plan.Spans.Count - 1].SagMeters, raiseMeters, fromLower: false);
            return new LiftDisplayLine(plan, report.Lower.Value, first, last);
        }

        static EndSpan End(LiftTowerPlan plan, TerrainQuery query, MapPoint terminal, double radius, double level, double length, double towerTop, double sag, double raise, bool fromLower)
        {
            level = Math.Max(0.0, Math.Min(level, length * 0.6));
            sag *= (length - level) / length;
            double line = plan.Profile.LengthMeters;
            double rope = query.TryGetHeight(terminal, out double center) ? center + BoardingRopeMeters + raise : double.MinValue;

            // The turn: chairs swing round the bullwheel a little wider than its radius.
            for (int k = 0; k < 16; k++)
            {
                double angle = k * Math.PI / 8.0;
                var p = new MapPoint(terminal.East + (radius + 0.8) * Math.Cos(angle), terminal.North + (radius + 0.8) * Math.Sin(angle));
                if (query.TryGetHeight(p, out double ground)) rope = Math.Max(rope, ground + LowestRopeMeters + raise);
            }

            // The way to the tower: the lower the terminal end, the lower the rope over each point in between.
            var probe = new EndSpan(level, length, 0.0, towerTop, sag);
            foreach (var sample in plan.Profile.Samples)
            {
                double x = fromLower ? sample.DistanceMeters : line - sample.DistanceMeters;
                double t = probe.Share(x);
                if (t > 0.95) continue;
                rope = Math.Max(rope, (sample.GroundMeters + LowestRopeMeters + raise - probe.ElevationAt(x)) / (1.0 - t));
            }

            // Never above the checked line.
            rope = Math.Min(rope, plan.LineAt(fromLower ? 0.0 : line));
            return new EndSpan(level, length, rope, towerTop, sag);
        }
    }
}
