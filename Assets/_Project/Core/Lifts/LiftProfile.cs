using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>How the ground under a proposed line is sampled and how much clearance it needs (proposed, editable defaults).</summary>
    public sealed class LiftProfileSettings
    {
        /// <summary>Largest horizontal step between samples. The terrain grid is 4 m, so 2 m catches every grid ridge.</summary>
        public double SampleSpacingMeters { get; set; } = 2.0;

        /// <summary>
        /// Height of the straight line above the ground at each terminal center. Equal to the minimum
        /// clearance by default, so a line over an even or concave slope is clear and only ground that
        /// bulges toward the line (a ridge, knoll or rollover) is reported.
        /// </summary>
        public double TerminalLineHeightMeters { get; set; } = 8.0;

        /// <summary>
        /// Distance between the two cable strands (up and down), centered on the line (Step 4.4). The
        /// profile's ground is the highest of the ground under the line and under either strand, so
        /// clearance holds for both strands on a side slope. 0 samples the center only.
        /// </summary>
        public double GaugeMeters { get; set; } = 5.0;

        /// <summary>Clearance the open line needs above the ground (snow surface) away from the terminals.</summary>
        public double MinimumClearanceMeters { get; set; } = 8.0;

        /// <summary>
        /// Clearance required right at a terminal, where chairs come down to the loading or unloading area
        /// (Step 4.4: lets the sagging cable leave and reach the terminals).
        /// </summary>
        public double TerminalClearanceMeters { get; set; } = 5.0;

        /// <summary>
        /// Within this horizontal distance of a terminal the required clearance eases from
        /// <see cref="TerminalClearanceMeters"/> to the minimum.
        /// </summary>
        public double ApproachMeters { get; set; } = 40.0;

        /// <summary>
        /// Clearance required at horizontal distance <paramref name="d"/> along a line <paramref name="length"/> long:
        /// the terminal clearance at either end, rising linearly to the minimum over the approach distance.
        /// </summary>
        public double RequiredAt(double d, double length)
        {
            double fromEnd = Math.Max(0.0, Math.Min(d, length - d));
            double minimum = MinimumClearanceMeters;
            double atTerminal = Math.Min(TerminalClearanceMeters, minimum);
            if (ApproachMeters <= 0.0 || fromEnd >= ApproachMeters) return minimum;
            return atTerminal + (minimum - atTerminal) * fromEnd / ApproachMeters;
        }
    }

    /// <summary>One sample of the ground under the straight line.</summary>
    public readonly struct LiftProfileSample
    {
        public LiftProfileSample(double distanceMeters, MapPoint point, double groundMeters, double lineMeters, double requiredMeters, double? centerGroundMeters = null)
        {
            CenterGroundMeters = centerGroundMeters ?? groundMeters;
            DistanceMeters = distanceMeters;
            Point = point;
            GroundMeters = groundMeters;
            LineMeters = lineMeters;
            RequiredMeters = requiredMeters;
        }

        /// <summary>Horizontal distance from the lower terminal center.</summary>
        public double DistanceMeters { get; }
        public MapPoint Point { get; }

        /// <summary>Highest ground under the line and under both strands here.</summary>
        public double GroundMeters { get; }

        /// <summary>Ground on the line itself (where a tower would stand).</summary>
        public double CenterGroundMeters { get; }

        /// <summary>Height of the straight line here (no sag: that comes with the cable in a later step).</summary>
        public double LineMeters { get; }

        /// <summary>Clearance needed here.</summary>
        public double RequiredMeters { get; }

        /// <summary>Line height above the ground; negative where the ground is above the line.</summary>
        public double ClearanceMeters => LineMeters - GroundMeters;

        public bool IsShort => ClearanceMeters < RequiredMeters;
    }

    /// <summary>
    /// A continuous stretch where the ground comes closer to the line than required: a ridge, knoll or
    /// convex rollover the straight line cannot clear by itself.
    /// </summary>
    public readonly struct ClearanceProblem
    {
        public ClearanceProblem(double startMeters, double endMeters, double crestMeters, MapPoint crestPoint, double crestGroundMeters,
            double lowestClearanceMeters, double requiredAtCrestMeters)
        {
            StartMeters = startMeters;
            EndMeters = endMeters;
            CrestMeters = crestMeters;
            CrestPoint = crestPoint;
            CrestGroundMeters = crestGroundMeters;
            LowestClearanceMeters = lowestClearanceMeters;
            RequiredAtCrestMeters = requiredAtCrestMeters;
        }

        /// <summary>Horizontal distances from the lower terminal where the stretch begins and ends.</summary>
        public double StartMeters { get; }
        public double EndMeters { get; }
        public double LengthMeters => EndMeters - StartMeters;

        /// <summary>The worst point (smallest clearance minus requirement) of the stretch.</summary>
        public double CrestMeters { get; }
        public MapPoint CrestPoint { get; }
        public double CrestGroundMeters { get; }

        /// <summary>Clearance at the worst point; negative = the ground rises through the line by that much.</summary>
        public double LowestClearanceMeters { get; }
        public double RequiredAtCrestMeters { get; }

        /// <summary>The ground rises above the straight line (not just too close to it).</summary>
        public bool GroundAboveLine => LowestClearanceMeters < 0.0;

        /// <summary>How much higher the line would have to be at the crest.</summary>
        public double ShortfallMeters => RequiredAtCrestMeters - LowestClearanceMeters;
    }

    /// <summary>
    /// The ground profile under a proposed lift (Step 4.2): the straight line from
    /// <see cref="LiftProfileSettings.TerminalLineHeightMeters"/> above the lower terminal to the same height
    /// above the upper one, sampled every <see cref="LiftProfileSettings.SampleSpacingMeters"/> or less, with
    /// each stretch that lacks clearance reported as a <see cref="ClearanceProblem"/>. Towers (Step 4.3) are
    /// what lift the line over such stretches, so problems here are findings, not refusals. Plain data.
    /// </summary>
    public sealed class LiftProfile
    {
        readonly List<LiftProfileSample> _samples;
        readonly List<ClearanceProblem> _problems;

        LiftProfile(List<LiftProfileSample> samples, List<ClearanceProblem> problems, LiftProfileSettings settings)
        {
            _samples = samples;
            _problems = problems;
            Settings = settings;
            int worst = 0;
            for (int i = 1; i < samples.Count; i++)
                if (samples[i].ClearanceMeters - samples[i].RequiredMeters < samples[worst].ClearanceMeters - samples[worst].RequiredMeters) worst = i;
            Tightest = samples[worst];
            double lowest = double.MaxValue;
            foreach (var s in samples) lowest = Math.Min(lowest, s.ClearanceMeters);
            LowestClearanceMeters = lowest;
        }

        public LiftProfileSettings Settings { get; }
        public IReadOnlyList<LiftProfileSample> Samples => _samples;

        /// <summary>Stretches lacking clearance, lower terminal first.</summary>
        public IReadOnlyList<ClearanceProblem> Problems => _problems;

        public bool IsClear => _problems.Count == 0;

        /// <summary>The sample with the least clearance relative to what it needs.</summary>
        public LiftProfileSample Tightest { get; }

        /// <summary>Smallest line height above the ground anywhere on the line.</summary>
        public double LowestClearanceMeters { get; }

        public double LengthMeters => _samples[_samples.Count - 1].DistanceMeters;

        /// <summary>
        /// Samples the ground between two terminal centers (both on the map, horizontally apart).
        /// Throws for identical points or points off the map.
        /// </summary>
        public static LiftProfile Sample(MapPoint lower, MapPoint upper, TerrainQuery query, LiftProfileSettings settings = null)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            settings ??= new LiftProfileSettings();
            if (!(settings.SampleSpacingMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(settings), "sample spacing must be positive");
            var frame = query.Field.Frame;
            if (!frame.Contains(lower) || !frame.Contains(upper)) throw new ArgumentOutOfRangeException(nameof(lower), "both terminals must be on the map");
            double de = upper.East - lower.East, dn = upper.North - lower.North;
            double length = Math.Sqrt(de * de + dn * dn);
            if (!(length > 0.0)) throw new ArgumentException("the terminals must be apart", nameof(upper));

            double lineLow = query.HeightAt(lower) + settings.TerminalLineHeightMeters;
            double lineHigh = query.HeightAt(upper) + settings.TerminalLineHeightMeters;
            int steps = Math.Max(1, (int)Math.Ceiling(length / settings.SampleSpacingMeters));
            double half = Math.Max(0.0, settings.GaugeMeters) / 2;
            double re = dn / length * half, rn = -de / length * half; // to the right of the line, looking uphill
            var samples = new List<LiftProfileSample>(steps + 1);
            for (int k = 0; k <= steps; k++)
            {
                double t = (double)k / steps;
                var p = k == steps ? upper : new MapPoint(lower.East + de * t, lower.North + dn * t);
                double d = length * t;
                double center = query.HeightAt(p);
                double ground = center;
                if (half > 0.0)
                {
                    if (query.TryGetHeight(new MapPoint(p.East + re, p.North + rn), out double right)) ground = Math.Max(ground, right);
                    if (query.TryGetHeight(new MapPoint(p.East - re, p.North - rn), out double left)) ground = Math.Max(ground, left);
                }

                samples.Add(new LiftProfileSample(d, p, ground, lineLow + (lineHigh - lineLow) * t, settings.RequiredAt(d, length), center));
            }

            return new LiftProfile(samples, FindProblems(samples), settings);
        }

        static List<ClearanceProblem> FindProblems(List<LiftProfileSample> samples)
        {
            const double tolerance = 0.01; // heights are stored as floats; the terminal samples sit exactly at the required height
            var problems = new List<ClearanceProblem>();
            int start = -1, worst = -1;
            for (int i = 0; i <= samples.Count; i++)
            {
                bool shortHere = i < samples.Count && samples[i].ClearanceMeters < samples[i].RequiredMeters - tolerance;
                if (shortHere)
                {
                    if (start < 0) start = worst = i;
                    else if (Margin(samples[i]) < Margin(samples[worst])) worst = i;
                    continue;
                }

                if (start < 0) continue;
                var w = samples[worst];
                problems.Add(new ClearanceProblem(samples[start].DistanceMeters, samples[i - 1].DistanceMeters, w.DistanceMeters, w.Point, w.GroundMeters,
                    w.ClearanceMeters, w.RequiredMeters));
                start = worst = -1;
            }

            return problems;
        }

        static double Margin(LiftProfileSample s) => s.ClearanceMeters - s.RequiredMeters;
    }
}
