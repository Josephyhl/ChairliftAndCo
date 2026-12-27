using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>Tower and span limits (proposed, editable game rules in meters).</summary>
    public sealed class LiftTowerSettings
    {
        /// <summary>Longest span between two supports (terminals or towers), measured along the straight line between their tops.</summary>
        public double MaxSpanMeters { get; set; } = 100.0;

        /// <summary>Shortest horizontal distance between supports, which also keeps towers off the terminal footprints.</summary>
        public double MinSpanMeters { get; set; } = 20.0;

        /// <summary>Tower height range: line height above the ground at the tower center.</summary>
        public double MinTowerHeightMeters { get; set; } = 8.0;
        public double MaxTowerHeightMeters { get; set; } = 20.0;

        /// <summary>
        /// Height a tower gets when a lower one would also work (Step 4.4): covers mid-span sag on an even
        /// slope so neighbouring towers come out alike instead of alternating short and tall.
        /// </summary>
        public double StandardTowerHeightMeters { get; set; } = 10.0;

        /// <summary>
        /// Cable sag at mid-span as a share of the span's horizontal length (Step 4.4). The cable hangs as a
        /// parabola below the straight line between support tops; placement keeps clearance under the sagged
        /// cable. 0 = straight spans.
        /// </summary>
        public double SagRatio { get; set; } = 0.02;

        /// <summary>Side of the square tower footing; its lowest corner sets how deep the foundation goes.</summary>
        public double FootingMeters { get; set; } = 3.0;
    }

    /// <summary>One tower: where it stands, its foundation and how high it holds the line.</summary>
    public readonly struct LiftTower
    {
        public LiftTower(int number, double distanceMeters, MapPoint point, double baseMeters, double footingLowMeters, double heightMeters)
        {
            Number = number;
            DistanceMeters = distanceMeters;
            Point = point;
            BaseMeters = baseMeters;
            FootingLowMeters = footingLowMeters;
            HeightMeters = heightMeters;
        }

        /// <summary>1 for the tower nearest the lower terminal.</summary>
        public int Number { get; }

        /// <summary>Horizontal distance from the lower terminal center.</summary>
        public double DistanceMeters { get; }
        public MapPoint Point { get; }

        /// <summary>Ground elevation at the tower center: where the tower meets the terrain.</summary>
        public double BaseMeters { get; }

        /// <summary>Lowest ground under the footing: the foundation reaches down to here so no corner floats.</summary>
        public double FootingLowMeters { get; }

        /// <summary>Line height above <see cref="BaseMeters"/>.</summary>
        public double HeightMeters { get; }
        public double TopMeters => BaseMeters + HeightMeters;
    }

    /// <summary>The line between two neighbouring supports.</summary>
    public readonly struct LiftSpan
    {
        public LiftSpan(double fromMeters, double fromTopMeters, double toMeters, double toTopMeters, double lowestClearanceMeters, double sagMeters = 0.0)
        {
            SagMeters = sagMeters;
            FromMeters = fromMeters;
            FromTopMeters = fromTopMeters;
            ToMeters = toMeters;
            ToTopMeters = toTopMeters;
            LowestClearanceMeters = lowestClearanceMeters;
        }

        public double FromMeters { get; }
        public double FromTopMeters { get; }
        public double ToMeters { get; }
        public double ToTopMeters { get; }
        public double HorizontalMeters => ToMeters - FromMeters;

        /// <summary>Straight length between the support tops (the span the limit applies to).</summary>
        public double LengthMeters => Math.Sqrt(HorizontalMeters * HorizontalMeters + (ToTopMeters - FromTopMeters) * (ToTopMeters - FromTopMeters));

        /// <summary>Smallest cable height above the ground within the span (sag included).</summary>
        public double LowestClearanceMeters { get; }

        /// <summary>How far the cable hangs below the straight line at mid-span.</summary>
        public double SagMeters { get; }

        /// <summary>Cable height at horizontal distance <paramref name="d"/> within the span: straight line minus a parabolic sag.</summary>
        public double CableAt(double d)
        {
            double t = HorizontalMeters > 0 ? Math.Max(0.0, Math.Min(1.0, (d - FromMeters) / HorizontalMeters)) : 0.0;
            return FromTopMeters + (ToTopMeters - FromTopMeters) * t - 4.0 * SagMeters * t * (1.0 - t);
        }
    }

    /// <summary>
    /// Towers for a proposed line (Step 4.3). Supports are the two terminals (at the profile's terminal line
    /// height) and the towers between them; the line runs straight from support to support (sag comes with
    /// the cable in 4.4). Every span keeps the profile's required clearance and stays within
    /// <see cref="LiftTowerSettings.MaxSpanMeters"/>; every tower stands on the ground at its center, within
    /// the height range. Placement is greedy: from each support, the farthest position a tower within the
    /// height range can reach with a clear span, at the standard height or the lowest that works if taller; when stuck, the previous
    /// tower is raised to its maximum once. If that still fails the plan is incomplete and says where.
    /// Plain data, deterministic.
    /// </summary>
    public sealed class LiftTowerPlan
    {
        readonly List<LiftTower> _towers;
        readonly List<LiftSpan> _spans;

        LiftTowerPlan(LiftProfile profile, LiftTowerSettings settings, List<LiftTower> towers, List<LiftSpan> spans, double? failure, string reason)
        {
            Profile = profile;
            Settings = settings;
            _towers = towers;
            _spans = spans;
            FailureMeters = failure;
            FailureReason = reason;
        }

        public LiftProfile Profile { get; }
        public LiftTowerSettings Settings { get; }
        public IReadOnlyList<LiftTower> Towers => _towers;

        /// <summary>Spans from the lower terminal up to the last support placed (to the upper terminal when complete).</summary>
        public IReadOnlyList<LiftSpan> Spans => _spans;

        /// <summary>The line reaches the upper terminal with every span clear and within limits.</summary>
        public bool IsComplete => !FailureMeters.HasValue;

        /// <summary>Where placement got stuck (horizontal distance of the last support), or null.</summary>
        public double? FailureMeters { get; }
        public string FailureReason { get; }

        public double LongestSpanMeters
        {
            get
            {
                double m = 0;
                foreach (var s in _spans) m = Math.Max(m, s.LengthMeters);
                return m;
            }
        }

        public double TallestTowerMeters
        {
            get
            {
                double m = 0;
                foreach (var t in _towers) m = Math.Max(m, t.HeightMeters);
                return m;
            }
        }

        /// <summary>
        /// Height of the cable at horizontal distance <paramref name="d"/>: straight between support tops minus
        /// the span's sag; beyond a failure, straight to the upper terminal (no sag).
        /// </summary>
        public double LineAt(double d)
        {
            foreach (var span in _spans)
                if (d <= span.ToMeters + 1e-9) return span.CableAt(d);
            var samples = Profile.Samples;
            var last = samples[samples.Count - 1];
            double prevD = _spans.Count > 0 ? _spans[_spans.Count - 1].ToMeters : 0.0;
            double prevZ = _spans.Count > 0 ? _spans[_spans.Count - 1].ToTopMeters : samples[0].LineMeters;
            return Lerp(prevD, prevZ, last.DistanceMeters, last.LineMeters, d);
        }

        /// <summary>The four corners of a tower's square footing, turned to the line.</summary>
        public MapPoint[] FootingCorners(LiftTower tower) => Corners(tower.Point, Direction(Profile), Settings.FootingMeters / 2);

        static (double East, double North) Direction(LiftProfile profile)
        {
            var s = profile.Samples;
            var a = s[0].Point;
            var b = s[s.Count - 1].Point;
            double length = profile.LengthMeters;
            return length > 0 ? ((b.East - a.East) / length, (b.North - a.North) / length) : (0.0, 1.0);
        }

        static MapPoint[] Corners(MapPoint p, (double East, double North) d, double half)
        {
            var corners = new MapPoint[4];
            int k = 0;
            foreach (var (a, b) in new[] { (half, half), (half, -half), (-half, -half), (-half, half) })
                corners[k++] = new MapPoint(p.East + d.East * a + d.North * b, p.North + d.North * a - d.East * b);
            return corners;
        }

        static double Lerp(double d0, double z0, double d1, double z1, double d) => d1 > d0 ? z0 + (z1 - z0) * (d - d0) / (d1 - d0) : z1;

        /// <summary>Places towers under a sampled line.</summary>
        public static LiftTowerPlan Place(LiftProfile profile, TerrainQuery query, LiftTowerSettings settings = null)
        {
            if (profile == null) throw new ArgumentNullException(nameof(profile));
            if (query == null) throw new ArgumentNullException(nameof(query));
            settings ??= new LiftTowerSettings();
            var c = CultureInfo.InvariantCulture;
            const double tolerance = 0.01; // same as the profile: heights are stored as floats
            var s = profile.Samples;
            int last = s.Count - 1;
            double length = s[last].DistanceMeters;
            double endZ = s[last].LineMeters;

            // Supports as (sample index, line height); index 0 = lower terminal.
            var supports = new List<(int Index, double Top, bool Raised)> { (0, s[0].LineMeters, true) };
            double? failure = null;
            string reason = null;
            while (true)
            {
                var (i0, z0, _) = supports[supports.Count - 1];
                double d0 = s[i0].DistanceMeters;
                if (SpanLength(length - d0, endZ - z0) <= settings.MaxSpanMeters && MinimumTop(s, i0, z0, last, settings.SagRatio) <= endZ + tolerance)
                    break; // the upper terminal is reachable

                int best = -1;
                double bestTop = 0;
                for (int i1 = last - 1; i1 > i0; i1--)
                {
                    double d1 = s[i1].DistanceMeters;
                    if (d1 - d0 > settings.MaxSpanMeters || length - d1 < settings.MinSpanMeters) continue;
                    if (d1 - d0 < settings.MinSpanMeters) break;
                    // At least the minimum height, and clearance at the tower itself over the strands' ground.
                    double low = Math.Max(s[i1].CenterGroundMeters + settings.MinTowerHeightMeters, s[i1].GroundMeters + s[i1].RequiredMeters);
                    double high = s[i1].CenterGroundMeters + settings.MaxTowerHeightMeters;
                    double top = Math.Max(low, MinimumTop(s, i0, z0, i1, settings.SagRatio) - tolerance);
                    if (top > high + tolerance || SpanLength(d1 - d0, top - z0) > settings.MaxSpanMeters) continue;
                    double standard = Math.Min(high, s[i1].CenterGroundMeters + settings.StandardTowerHeightMeters);
                    if (standard > top && SpanLength(d1 - d0, standard - z0) <= settings.MaxSpanMeters) top = standard;
                    best = i1;
                    bestTop = Math.Min(top, high);
                    break;
                }

                if (best >= 0)
                {
                    supports.Add((best, bestTop, false));
                    continue;
                }

                // Stuck: raise the previous tower to its maximum once (its incoming span only gets clearer), then retry.
                var prev = supports[supports.Count - 1];
                if (!prev.Raised)
                {
                    double maxTop = s[prev.Index].CenterGroundMeters + settings.MaxTowerHeightMeters;
                    var before = supports[supports.Count - 2];
                    if (maxTop > prev.Top + 1e-9 && SpanLength(s[prev.Index].DistanceMeters - s[before.Index].DistanceMeters, maxTop - before.Top) <= settings.MaxSpanMeters)
                    {
                        supports[supports.Count - 1] = (prev.Index, maxTop, true);
                        continue;
                    }
                }

                failure = d0;
                reason = string.Format(c, "no tower of {0:0}–{1:0} m within {2:0} m after {3:0} m along the line keeps {4:0} m clearance",
                    settings.MinTowerHeightMeters, settings.MaxTowerHeightMeters, settings.MaxSpanMeters, d0, profile.Settings.MinimumClearanceMeters);
                break;
            }

            var towers = new List<LiftTower>();
            var spans = new List<LiftSpan>();
            double half = settings.FootingMeters / 2;
            var direction = Direction(profile);
            for (int k = 1; k < supports.Count; k++)
            {
                var (index, top, _) = supports[k];
                var p = s[index].Point;
                double ground = query.HeightAt(p);
                double low = ground;
                foreach (var corner in Corners(p, direction, half))
                    if (query.TryGetHeight(corner, out double h)) low = Math.Min(low, h);

                towers.Add(new LiftTower(k, s[index].DistanceMeters, p, ground, low, top - ground));
            }

            for (int k = 0; k < supports.Count; k++)
            {
                int i0 = supports[k].Index;
                double z0 = supports[k].Top;
                int i1;
                double z1;
                if (k + 1 < supports.Count) (i1, z1) = (supports[k + 1].Index, supports[k + 1].Top);
                else if (failure == null) (i1, z1) = (last, endZ);
                else break;
                var span = new LiftSpan(s[i0].DistanceMeters, z0, s[i1].DistanceMeters, z1, 0.0, Math.Max(0.0, settings.SagRatio) * (s[i1].DistanceMeters - s[i0].DistanceMeters));
                double lowest = double.MaxValue;
                for (int j = i0; j <= i1; j++) lowest = Math.Min(lowest, span.CableAt(s[j].DistanceMeters) - s[j].GroundMeters);
                spans.Add(new LiftSpan(span.FromMeters, z0, span.ToMeters, z1, lowest, span.SagMeters));
            }

            return new LiftTowerPlan(profile, settings, towers, spans, failure, reason);
        }

        static double SpanLength(double horizontal, double rise) => Math.Sqrt(horizontal * horizontal + rise * rise);

        /// <summary>
        /// Lowest line height at sample <paramref name="i1"/> such that the cable from (i0, z0), sagging
        /// <paramref name="sagRatio"/> × span at mid-span, keeps the required clearance over every sample strictly between them.
        /// </summary>
        static double MinimumTop(IReadOnlyList<LiftProfileSample> s, int i0, double z0, int i1, double sagRatio)
        {
            double d0 = s[i0].DistanceMeters, span = s[i1].DistanceMeters - d0;
            double sag = Math.Max(0.0, sagRatio) * span;
            double top = double.MinValue;
            for (int j = i0 + 1; j < i1; j++)
            {
                double t = (s[j].DistanceMeters - d0) / span;
                double need = s[j].GroundMeters + s[j].RequiredMeters + 4.0 * sag * t * (1.0 - t);
                top = Math.Max(top, z0 + (need - z0) / t);
            }

            return top;
        }
    }
}
