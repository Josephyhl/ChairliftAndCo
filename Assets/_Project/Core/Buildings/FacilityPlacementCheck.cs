using System;
using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>Limits for facility placement (Step 7.2; provisional defaults in meters and grades).</summary>
    public sealed class FacilityPlacementSettings
    {
        /// <summary>Ground under the body varying by more than this needs grading (a warning).</summary>
        public double GroundWarningMeters { get; set; } = 2.0;

        /// <summary>Ground under the body varying by more than this refuses the placement (no grading yet).</summary>
        public double GroundErrorMeters { get; set; } = 4.0;

        /// <summary>An approach steeper than this is uncomfortable (a warning).</summary>
        public double ApproachWarningGrade { get; set; } = 0.08;

        /// <summary>An approach steeper than this blocks the entrance.</summary>
        public double ApproachErrorGrade { get; set; } = 0.15;

        /// <summary>A body this close to a built lift's line stands under it (half the lift-line clearing, as for terminals).</summary>
        public double LiftLineReachMeters { get; set; } = 8.0;

        /// <summary>Ground and lines are sampled at most this far apart.</summary>
        public double SampleSpacingMeters { get; set; } = 2.0;

        /// <summary>An approach this close to the base pad gets a walking path to the base (Step 7.3; as for lifts, D66).</summary>
        public double BaseWalkMeters { get; set; } = 100.0;

        /// <summary>An approach this close to a lift station gets a walking path to it (Step 7.3).</summary>
        public double StationWalkMeters { get; set; } = 80.0;
    }

    public enum FacilityIssueSeverity
    {
        /// <summary>Context only (on the base pad).</summary>
        Info,

        /// <summary>Allowed, but worth a look.</summary>
        Warning,

        /// <summary>The facility cannot be placed like this.</summary>
        Error,
    }

    /// <summary>One finding about a facility footprint (Step 7.2).</summary>
    public readonly struct FacilityIssue
    {
        public FacilityIssue(FacilityIssueSeverity severity, string code, string message)
        {
            Severity = severity;
            Code = code;
            Message = message;
        }

        public FacilityIssueSeverity Severity { get; }

        /// <summary>Stable identifier for tests and later UI ("uneven", "overlap", "entrance-blocked", …).</summary>
        public string Code { get; }

        public string Message { get; }

        /// <summary>"✗ …" for errors, "! …" for warnings, "· …" for context.</summary>
        public string Line => (Severity == FacilityIssueSeverity.Error ? "✗ " : Severity == FacilityIssueSeverity.Warning ? "! " : "· ") + Message;

        public override string ToString() => Severity + " " + Code + ": " + Message;
    }

    /// <summary>What <see cref="FacilityPlacementCheck.Check"/> found for one footprint: the ground under it, its access and every issue, errors first.</summary>
    public sealed class FacilityPlacementReport
    {
        readonly List<FacilityIssue> _issues = new List<FacilityIssue>();

        internal FacilityPlacementReport(FacilityFootprint footprint) => Footprint = footprint;

        public FacilityFootprint Footprint { get; }

        /// <summary>The way in from the base (Step 7.1).</summary>
        public FacilityAccessReport Access { get; internal set; }

        /// <summary>Lowest and highest ground under the body.</summary>
        public double GroundMinMeters { get; internal set; }
        public double GroundMaxMeters { get; internal set; }
        public double GroundRangeMeters => GroundMaxMeters - GroundMinMeters;

        /// <summary>Whether the body stands on the base pad.</summary>
        public bool OnBasePad { get; internal set; }

        /// <summary>The walking paths that would reach it (Step 7.3); empty when the base is unknown.</summary>
        public IReadOnlyList<FacilityPath> Paths { get; internal set; } = Array.Empty<FacilityPath>();

        public IReadOnlyList<FacilityIssue> Issues => _issues;

        public bool HasErrors
        {
            get
            {
                foreach (var i in _issues)
                    if (i.Severity == FacilityIssueSeverity.Error)
                        return true;
                return false;
            }
        }

        /// <summary>The first error's message; null when it can be placed.</summary>
        public string FirstError
        {
            get
            {
                foreach (var i in _issues)
                    if (i.Severity == FacilityIssueSeverity.Error)
                        return i.Message;
                return null;
            }
        }

        public bool Has(string code)
        {
            foreach (var i in _issues)
                if (i.Code == code)
                    return true;
            return false;
        }

        internal void Add(FacilityIssueSeverity severity, string code, string message)
        {
            // Keep errors first, then warnings, then context, each in the order found.
            int at = _issues.Count;
            while (at > 0 && _issues[at - 1].Severity < severity) at--;
            _issues.Insert(at, new FacilityIssue(severity, code, message));
        }
    }

    /// <summary>
    /// Step 7.2: whether a facility footprint may be placed — level enough ground, nothing in the way, an entrance guests can
    /// use. Errors: off the map; ground under the body varying by more than 4 m; an approach steeper than 15 %; overlapping a
    /// placed facility, covering its entrance, or an entrance opening straight into one; on a built lift's terminal or under
    /// its line, or an entrance opening into a terminal; on a built trail; on protected land or a protected corridor (the
    /// base pad itself is the buildable base) or the starter lift's reserved lower station. Warnings: ground varying by more
    /// than 2 m (grading), an approach steeper than 8 %, an entrance opening onto a trail.
    /// </summary>
    public static class FacilityPlacementCheck
    {
        public static FacilityPlacementReport Check(FacilityFootprint footprint, TerrainQuery query, MapPoint? baseTarget = null, FacilityPlan plan = null,
            LiftNetwork lifts = null, TrailNetwork trails = null, ExclusionMask mask = null, StarterSites starter = null, FacilityPlacementSettings settings = null)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            settings ??= new FacilityPlacementSettings();
            var report = new FacilityPlacementReport(footprint);
            var frame = query.Field.Frame;
            var body = footprint.Body;
            var approach = footprint.Approach;
            report.Access = FacilityAccess.For(footprint, query, baseTarget);

            if (!footprint.InsideMap(frame)) report.Add(FacilityIssueSeverity.Error, "edge", T("it would leave the map"));

            // Ground under the body.
            Ground(body, query, frame, settings.SampleSpacingMeters, out double min, out double max);
            report.GroundMinMeters = min;
            report.GroundMaxMeters = max;
            double range = max - min;
            if (range > settings.GroundErrorMeters)
                report.Add(FacilityIssueSeverity.Error, "uneven", T("the ground under it varies by {0:0.0} m (at most {1:0.#} m)", range, settings.GroundErrorMeters));
            else if (range > settings.GroundWarningMeters)
                report.Add(FacilityIssueSeverity.Warning, "grading", T("the ground under it varies by {0:0.0} m; it will need grading", range));

            // The entrance's approach.
            double grade = Math.Abs(report.Access.ApproachGrade);
            if (grade > settings.ApproachErrorGrade)
                report.Add(FacilityIssueSeverity.Error, "steep-entrance", T("its entrance is too steep: the approach runs at {0:0} % (at most {1:0} %)", 100 * grade, 100 * settings.ApproachErrorGrade));
            else if (grade > settings.ApproachWarningGrade)
                report.Add(FacilityIssueSeverity.Warning, "sloping-entrance", T("its approach runs at {0:0} % (comfortable up to {1:0} %)", 100 * grade, 100 * settings.ApproachWarningGrade));

            if (plan != null) CheckFacilities(report, body, approach, plan);
            if (lifts != null) CheckLifts(report, body, approach, lifts, settings);
            if (trails != null) CheckTrails(report, body, approach, trails, settings);
            if (mask != null) CheckProtected(report, body, mask, settings);
            if (starter != null && body.Overlaps(starter.Base.LowerStation) && !report.Has("lift"))
                report.Add(FacilityIssueSeverity.Error, "reserved", T("it overlaps the place reserved for the starter lift's lower station"));
            if (starter != null)
            {
                report.Paths = FacilityPaths.For(footprint, starter.Base.Pad, lifts, settings);
                if (report.Paths.Count == 0)
                    report.Add(FacilityIssueSeverity.Warning, "no-path", T("too far to walk: more than {0:0} m from the base and {1:0} m from any lift station",
                        settings.BaseWalkMeters, settings.StationWalkMeters));
            }

            return report;
        }

        static void CheckFacilities(FacilityPlacementReport report, OrientedRect body, OrientedRect approach, FacilityPlan plan)
        {
            foreach (var site in plan.Sites)
            {
                var other = site.Footprint;
                if (body.Overlaps(other.Body))
                {
                    report.Add(FacilityIssueSeverity.Error, "overlap", T("it overlaps {0}", Named(site.Name)));
                    continue;
                }

                if (body.Overlaps(other.Approach)) report.Add(FacilityIssueSeverity.Error, "blocks-entrance", T("it would block {0}'s entrance", Named(site.Name)));
                if (approach.Overlaps(other.Body)) report.Add(FacilityIssueSeverity.Error, "entrance-blocked", T("its entrance would open into {0}", Named(site.Name)));
            }
        }

        static void CheckLifts(FacilityPlacementReport report, OrientedRect body, OrientedRect approach, LiftNetwork lifts, FacilityPlacementSettings s)
        {
            foreach (var lift in lifts.Lifts)
            {
                var lower = Rect(lift.Lower);
                var upper = Rect(lift.Upper);
                if (body.Overlaps(lower) || body.Overlaps(upper))
                {
                    report.Add(FacilityIssueSeverity.Error, "lift", body.Overlaps(lower) ? T("it overlaps {0}'s lower terminal", Named(lift.Name)) : T("it overlaps {0}'s upper terminal", Named(lift.Name)));
                    continue;
                }

                if (approach.Overlaps(lower) || approach.Overlaps(upper))
                    report.Add(FacilityIssueSeverity.Error, "entrance-blocked", approach.Overlaps(lower) ? T("its entrance would open into {0}'s lower terminal", Named(lift.Name)) : T("its entrance would open into {0}'s upper terminal", Named(lift.Name)));

                var a = lift.Lower.Center;
                var b = lift.Upper.Center;
                foreach (var p in Samples(a, b, s.SampleSpacingMeters))
                {
                    if (lift.Lower.Contains(p) || lift.Upper.Contains(p)) continue;
                    if (body.DistanceTo(p) <= s.LiftLineReachMeters)
                    {
                        report.Add(FacilityIssueSeverity.Error, "lift-line", T("it would stand under {0}'s line", Named(lift.Name)));
                        break;
                    }
                }
            }
        }

        static void CheckTrails(FacilityPlacementReport report, OrientedRect body, OrientedRect approach, TrailNetwork trails, FacilityPlacementSettings s)
        {
            foreach (var trail in trails.Trails)
            {
                double reach = trail.WidthMeters / 2;
                bool onBody = false, onApproach = false;
                var line = trail.Centerline;
                for (int i = 0; i + 1 < line.Count && !onBody; i++)
                {
                    foreach (var p in Samples(line[i], line[i + 1], s.SampleSpacingMeters))
                    {
                        if (body.DistanceTo(p) <= reach)
                        {
                            onBody = true;
                            break;
                        }

                        if (approach.DistanceTo(p) <= reach) onApproach = true;
                    }
                }

                if (onBody) report.Add(FacilityIssueSeverity.Error, "trail", T("it would sit on {0} (a built trail)", trail.Name));
                else if (onApproach) report.Add(FacilityIssueSeverity.Warning, "entrance-trail", T("its entrance opens onto {0} (skiers pass there)", trail.Name));
            }
        }

        static void CheckProtected(FacilityPlacementReport report, OrientedRect body, ExclusionMask mask, FacilityPlacementSettings s)
        {
            foreach (var zone in mask.Zones)
            {
                if (zone.Kind != ExclusionKind.Protected) continue;
                if (zone.IsCorridor || zone.IsPath)
                {
                    if (TouchesLine(body, zone, s.SampleSpacingMeters)) report.Add(FacilityIssueSeverity.Error, "protected", T("it would block the {0}", zone.Said));
                    continue;
                }

                if (!body.Overlaps(zone.Bounds)) continue;
                if (zone.Name == StarterSites.BasePadZone)
                {
                    report.OnBasePad = true;
                    report.Add(FacilityIssueSeverity.Info, "base-pad", T("on the base pad (level ground)"));
                }
                else
                {
                    report.Add(FacilityIssueSeverity.Error, "protected", T("it overlaps protected land ({0})", zone.Said));
                }
            }
        }

        static bool TouchesLine(OrientedRect body, ExclusionZone zone, double spacing)
        {
            double half = zone.WidthMeters / 2;
            if (zone.IsCorridor)
            {
                foreach (var p in Samples(zone.Start, zone.End, spacing))
                    if (body.DistanceTo(p) <= half)
                        return true;
                return false;
            }

            var path = zone.PathPoints;
            for (int i = 0; i + 1 < path.Count; i++)
                foreach (var p in Samples(path[i], path[i + 1], spacing))
                    if (body.DistanceTo(p) <= half)
                        return true;
            return false;
        }

        static OrientedRect Rect(TerminalFootprint f) => new OrientedRect(f.Center, f.DirectionEast, f.DirectionNorth, f.LengthMeters, f.WidthMeters);

        /// <summary>Points from a to b at most <paramref name="spacing"/> apart, both ends included.</summary>
        static IEnumerable<MapPoint> Samples(MapPoint a, MapPoint b, double spacing)
        {
            double de = b.East - a.East, dn = b.North - a.North;
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(de * de + dn * dn) / spacing));
            for (int k = 0; k <= steps; k++) yield return new MapPoint(a.East + de * k / steps, a.North + dn * k / steps);
        }

        static void Ground(OrientedRect body, TerrainQuery query, MapFrame frame, double spacing, out double min, out double max)
        {
            min = double.MaxValue;
            max = double.MinValue;
            int along = Math.Max(1, (int)Math.Ceiling(body.LengthMeters / spacing));
            int across = Math.Max(1, (int)Math.Ceiling(body.WidthMeters / spacing));
            for (int i = 0; i <= along; i++)
            for (int j = 0; j <= across; j++)
            {
                var p = body.At(body.LengthMeters * (i / (double)along - 0.5), body.WidthMeters * (j / (double)across - 0.5));
                var q = new MapPoint(Math.Max(0.0, Math.Min(frame.SizeMeters, p.East)), Math.Max(0.0, Math.Min(frame.SizeMeters, p.North)));
                double h = query.HeightAt(q);
                if (h < min) min = h;
                if (h > max) max = h;
            }
        }
    }
}
