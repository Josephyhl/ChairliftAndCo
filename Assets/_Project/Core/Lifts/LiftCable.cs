using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>How the cable loop is drawn as points (proposed defaults).</summary>
    public sealed class LiftCableSettings
    {
        /// <summary>Largest horizontal step between points along a strand.</summary>
        public double StepMeters { get; set; } = 2.0;

        /// <summary>Straight pieces per 180° turnaround.</summary>
        public int TurnSegments { get; set; } = 24;
    }

    /// <summary>Which part of the loop a point belongs to.</summary>
    public enum CablePart
    {
        /// <summary>Lower to upper terminal, on the right of the line looking uphill.</summary>
        UpStrand,

        /// <summary>Half turn around the upper terminal's bullwheel.</summary>
        UpperTurn,

        /// <summary>Upper to lower terminal, on the left looking uphill.</summary>
        DownStrand,

        /// <summary>Half turn around the lower terminal's bullwheel, back to the start.</summary>
        LowerTurn,
    }

    /// <summary>One point of the loop: map position, elevation and the part it belongs to.</summary>
    public readonly struct CablePoint
    {
        public CablePoint(MapPoint point, double elevationMeters, CablePart part, double distanceMeters)
        {
            Point = point;
            ElevationMeters = elevationMeters;
            Part = part;
            DistanceMeters = distanceMeters;
        }

        public MapPoint Point { get; }
        public double ElevationMeters { get; }
        public CablePart Part { get; }

        /// <summary>Distance along the loop from its start (bottom of the up strand), 3D.</summary>
        public double DistanceMeters { get; }
    }

    /// <summary>A place on the loop between its points: position, elevation and direction of travel.</summary>
    public readonly struct CableSample
    {
        public CableSample(double distanceMeters, MapPoint point, double elevationMeters, double headingEast, double headingNorth, CablePart part)
        {
            DistanceMeters = distanceMeters;
            Point = point;
            ElevationMeters = elevationMeters;
            HeadingEast = headingEast;
            HeadingNorth = headingNorth;
            Part = part;
        }

        /// <summary>Distance along the loop from its start, within one lap.</summary>
        public double DistanceMeters { get; }
        public MapPoint Point { get; }
        public double ElevationMeters { get; }

        /// <summary>Unit direction of travel in plan view.</summary>
        public double HeadingEast { get; }
        public double HeadingNorth { get; }
        public CablePart Part { get; }
    }

    /// <summary>
    /// The haul rope as one closed loop (Step 4.4): the up strand on the right of the line and the down
    /// strand on the left, each half the gauge from the center, hanging with each span's sag between the
    /// tower cross-arm ends; at each terminal a horizontal half circle around the bullwheel (radius = half
    /// the gauge, at the terminal line height) joins them. The turns meet the strands at the same point
    /// and heading, and the last point is the first, so the loop is continuous all the way round. Built
    /// only from a complete tower plan. Plain data.
    /// </summary>
    public sealed class LiftCableLoop
    {
        readonly List<CablePoint> _points;

        LiftCableLoop(LiftTowerPlan plan, List<CablePoint> points, double radius, double[] partLengths)
        {
            Towers = plan;
            _points = points;
            BullwheelRadiusMeters = radius;
            UpStrandMeters = partLengths[(int)CablePart.UpStrand];
            UpperTurnMeters = partLengths[(int)CablePart.UpperTurn];
            DownStrandMeters = partLengths[(int)CablePart.DownStrand];
            LowerTurnMeters = partLengths[(int)CablePart.LowerTurn];
        }

        public LiftTowerPlan Towers { get; }

        /// <summary>Points in order around the loop; the last equals the first.</summary>
        public IReadOnlyList<CablePoint> Points => _points;

        public double BullwheelRadiusMeters { get; }
        public double UpStrandMeters { get; }
        public double UpperTurnMeters { get; }
        public double DownStrandMeters { get; }
        public double LowerTurnMeters { get; }
        public double LengthMeters => UpStrandMeters + UpperTurnMeters + DownStrandMeters + LowerTurnMeters;

        /// <summary>Largest sag of any span.</summary>
        public double MaxSagMeters
        {
            get
            {
                double m = 0;
                foreach (var s in Towers.Spans) m = Math.Max(m, s.SagMeters);
                return m;
            }
        }

        /// <summary>Largest 3D gap between consecutive points.</summary>
        public double MaxGapMeters
        {
            get
            {
                double m = 0;
                for (int i = 1; i < _points.Count; i++) m = Math.Max(m, Gap(_points[i - 1], _points[i]));
                return m;
            }
        }

        /// <summary>
        /// The place at a distance along the loop, wrapped into one lap (negative distances count back from
        /// the start): interpolated between the two points around it, heading along that piece.
        /// </summary>
        public CableSample Sample(double distanceMeters)
        {
            double lap = _points[_points.Count - 1].DistanceMeters;
            double s = lap > 0 ? distanceMeters % lap : 0.0;
            if (s < 0) s += lap;
            // First point beyond s: the piece ending there has positive length, so zero-length joins are skipped.
            int lo = 1, hi = _points.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (_points[mid].DistanceMeters > s) hi = mid;
                else lo = mid + 1;
            }

            var a = _points[lo - 1];
            var b = _points[lo];
            double span = b.DistanceMeters - a.DistanceMeters;
            double t = span > 0 ? Math.Max(0.0, Math.Min(1.0, (s - a.DistanceMeters) / span)) : 0.0;
            var p = new MapPoint(a.Point.East + (b.Point.East - a.Point.East) * t, a.Point.North + (b.Point.North - a.Point.North) * t);
            double z = a.ElevationMeters + (b.ElevationMeters - a.ElevationMeters) * t;
            double he = b.Point.East - a.Point.East, hn = b.Point.North - a.Point.North;
            double h = Math.Sqrt(he * he + hn * hn);
            if (h > 0) { he /= h; hn /= h; }
            else { he = 0; hn = 1; }
            return new CableSample(s, p, z, he, hn, b.Part);
        }

        /// <summary>
        /// Distance along the loop of the place on one part nearest (in plan) to a map point, e.g. where a
        /// station's load anchor lies under the up strand. -1 if the loop has no such part.
        /// </summary>
        public double NearestDistance(MapPoint point, CablePart part)
        {
            double best = double.MaxValue, at = -1;
            for (int i = 1; i < _points.Count; i++)
            {
                var b = _points[i];
                if (b.Part != part) continue;
                var a = _points[i - 1];
                double ex = b.Point.East - a.Point.East, nx = b.Point.North - a.Point.North;
                double len2 = ex * ex + nx * nx;
                double t = len2 > 0 ? ((point.East - a.Point.East) * ex + (point.North - a.Point.North) * nx) / len2 : 0.0;
                t = Math.Max(0.0, Math.Min(1.0, t));
                double de = a.Point.East + ex * t - point.East, dn = a.Point.North + nx * t - point.North;
                double d2 = de * de + dn * dn;
                if (d2 < best)
                {
                    best = d2;
                    at = a.DistanceMeters + (b.DistanceMeters - a.DistanceMeters) * t;
                }
            }

            return at;
        }

        /// <summary>Index of the first point of each part (where it joins the part before).</summary>
        public int StartOf(CablePart part)
        {
            for (int i = 0; i < _points.Count; i++)
                if (_points[i].Part == part) return i;
            return -1;
        }

        public static double Gap(CablePoint a, CablePoint b)
        {
            double de = b.Point.East - a.Point.East, dn = b.Point.North - a.Point.North, dz = b.ElevationMeters - a.ElevationMeters;
            return Math.Sqrt(de * de + dn * dn + dz * dz);
        }

        /// <summary>Builds the loop over a complete tower plan; null for an incomplete one.</summary>
        public static LiftCableLoop Build(LiftTowerPlan plan, LiftCableSettings settings = null)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (!plan.IsComplete) return null;
            settings ??= new LiftCableSettings();
            if (!(settings.StepMeters > 0.0) || settings.TurnSegments < 2) throw new ArgumentOutOfRangeException(nameof(settings));

            var profile = plan.Profile;
            var samples = profile.Samples;
            var lower = samples[0].Point;
            var upper = samples[samples.Count - 1].Point;
            double length = profile.LengthMeters;
            double ue = (upper.East - lower.East) / length, un = (upper.North - lower.North) / length; // up the line
            double re = un, rn = -ue; // to the right, looking uphill
            double radius = Math.Max(0.5, profile.Settings.GaugeMeters / 2);
            double lowerZ = samples[0].LineMeters, upperZ = samples[samples.Count - 1].LineMeters;

            // Distances along the line where strand points go: every support, and steps within each span.
            var stations = new List<double> { 0.0 };
            foreach (var span in plan.Spans)
            {
                int steps = Math.Max(1, (int)Math.Ceiling(span.HorizontalMeters / settings.StepMeters));
                for (int k = 1; k <= steps; k++) stations.Add(k == steps ? span.ToMeters : span.FromMeters + span.HorizontalMeters * k / steps);
            }

            var points = new List<CablePoint>();
            var lengths = new double[4];

            void Add(MapPoint p, double z, CablePart part)
            {
                var point = new CablePoint(p, z, part, 0.0);
                double distance = 0.0;
                if (points.Count > 0)
                {
                    var previous = points[points.Count - 1];
                    double gap = Gap(previous, point);
                    distance = previous.DistanceMeters + gap;
                    lengths[(int)part] += gap;
                }

                points.Add(new CablePoint(p, z, part, distance));
            }

            MapPoint At(double d, double side) => new MapPoint(lower.East + ue * d + re * side, lower.North + un * d + rn * side);

            // Up strand: right side, lower to upper.
            foreach (double d in stations) Add(At(d, radius), plan.LineAt(d), CablePart.UpStrand);

            // Upper turn: around the far side of the upper bullwheel, from right to left.
            for (int k = 1; k <= settings.TurnSegments; k++)
            {
                double a = Math.PI * k / settings.TurnSegments;
                double side = radius * Math.Cos(a), ahead = radius * Math.Sin(a);
                Add(new MapPoint(upper.East + re * side + ue * ahead, upper.North + rn * side + un * ahead), upperZ, CablePart.UpperTurn);
            }

            // Down strand: left side, upper to lower (the turn's last point is the strand's first).
            for (int i = stations.Count - 2; i >= 0; i--) Add(At(stations[i], -radius), plan.LineAt(stations[i]), CablePart.DownStrand);

            // Lower turn: around the back of the lower bullwheel, from left to right, ending on the first point.
            for (int k = 1; k <= settings.TurnSegments; k++)
            {
                double a = Math.PI * k / settings.TurnSegments;
                double side = -radius * Math.Cos(a), behind = radius * Math.Sin(a);
                var p = k == settings.TurnSegments ? points[0].Point : new MapPoint(lower.East + re * side - ue * behind, lower.North + rn * side - un * behind);
                Add(p, lowerZ, CablePart.LowerTurn);
            }

            return new LiftCableLoop(plan, points, radius, lengths);
        }
    }
}
