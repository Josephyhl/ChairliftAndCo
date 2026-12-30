using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;
using ChairliftCo.Core.Trails;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>Terminal sizes and placement limits (proposed, editable defaults in meters).</summary>
    public sealed class LiftPlacementSettings
    {
        /// <summary>Lower terminal footprint: across and along the lift. Default = the starter lower station reservation.</summary>
        public double LowerWidthMeters { get; set; } = 16.0;
        public double LowerLengthMeters { get; set; } = 12.0;

        /// <summary>Upper terminal footprint. Default = the starter top station footprint.</summary>
        public double UpperWidthMeters { get; set; } = 16.0;
        public double UpperLengthMeters { get; set; } = 12.0;

        /// <summary>Shortest horizontal distance between terminal centers (a hard limit).</summary>
        public double MinimumHorizontalMeters { get; set; } = 100.0;

        /// <summary>Warnings: barely rising, very steep or very long lines, uneven terminal ground.</summary>
        public double LowRiseWarningMeters { get; set; } = 20.0;
        public double SteepWarningDegrees { get; set; } = 30.0;
        public double LongWarningMeters { get; set; } = 2_500.0;
        public double GroundVariationWarningMeters { get; set; } = 4.0;

        /// <summary>Ground sampling under the line and the clearance it needs (Step 4.2).</summary>
        public LiftProfileSettings Profile { get; set; } = new LiftProfileSettings();

        /// <summary>Tower heights and span limits (Step 4.3).</summary>
        public LiftTowerSettings Towers { get; set; } = new LiftTowerSettings();

        /// <summary>How the cable loop is sampled (Step 4.4).</summary>
        public LiftCableSettings Cable { get; set; } = new LiftCableSettings();

        /// <summary>Station anchors and roof (Step 4.5).</summary>
        public LiftStationSettings Stations { get; set; } = new LiftStationSettings();

        /// <summary>Clearance problems listed one per issue; any beyond this are summed up in one more issue.</summary>
        public int MaxClearanceIssues { get; set; } = 3;

        public double WidthOf(TerminalEnd end) => end == TerminalEnd.Lower ? LowerWidthMeters : UpperWidthMeters;
        public double LengthOf(TerminalEnd end) => end == TerminalEnd.Lower ? LowerLengthMeters : UpperLengthMeters;
    }

    public enum LiftIssueSeverity
    {
        /// <summary>Context only (a reservation used, a trail that connects).</summary>
        Info,

        /// <summary>Allowed, but worth a look.</summary>
        Warning,

        /// <summary>The proposal cannot go ahead like this.</summary>
        Error,
    }

    /// <summary>One finding about a proposal, with the terminal it concerns (null for the whole line).</summary>
    public readonly struct LiftIssue
    {
        public LiftIssue(LiftIssueSeverity severity, TerminalEnd? terminal, string code, string message)
        {
            Severity = severity;
            Terminal = terminal;
            Code = code;
            Message = message;
        }

        public LiftIssueSeverity Severity { get; }
        public TerminalEnd? Terminal { get; }

        /// <summary>Stable identifier for tests and later UI ("reversed", "overlap", "off-map", …).</summary>
        public string Code { get; }
        public string Message { get; }

        public override string ToString() => Severity + " " + Code + ": " + Message;
    }

    /// <summary>A trail end that meets a proposed terminal.</summary>
    public readonly struct TerminalTrailLink
    {
        public TerminalTrailLink(int trailId, TerminalEnd terminal, bool trailStart)
        {
            TrailId = trailId;
            Terminal = terminal;
            TrailStart = trailStart;
        }

        public int TrailId { get; }
        public TerminalEnd Terminal { get; }

        /// <summary>True: the trail starts at the terminal; false: it ends there.</summary>
        public bool TrailStart { get; }
    }

    /// <summary>Everything a placement check found, plus the geometry it checked.</summary>
    public sealed class LiftPlacementReport
    {
        readonly List<LiftIssue> _issues = new List<LiftIssue>();
        readonly List<TerminalTrailLink> _links = new List<TerminalTrailLink>();

        internal LiftPlacementReport(TerminalFootprint? lower, TerminalFootprint? upper, LiftAlignment? alignment)
        {
            Lower = lower;
            Upper = upper;
            Alignment = alignment;
        }

        public TerminalFootprint? Lower { get; }
        public TerminalFootprint? Upper { get; }

        /// <summary>The line between the terminals; null until both points are known.</summary>
        public LiftAlignment? Alignment { get; }

        /// <summary>Ground under the line and its clearance problems; null until both terminals are on the map and apart.</summary>
        public LiftProfile Profile { get; internal set; }

        /// <summary>Towers under the line (Step 4.3); null whenever <see cref="Profile"/> is.</summary>
        public LiftTowerPlan Towers { get; internal set; }

        /// <summary>The haul rope loop (Step 4.4); null unless the towers carry the whole line.</summary>
        public LiftCableLoop Cable { get; internal set; }

        /// <summary>Stations turned to the line with their anchors (Step 4.5); null where that terminal is missing or off the map.</summary>
        public LiftStation? LowerStation { get; internal set; }
        public LiftStation? UpperStation { get; internal set; }

        public IReadOnlyList<LiftIssue> Issues => _issues;
        public IReadOnlyList<TerminalTrailLink> TrailLinks => _links;

        /// <summary>The lower terminal sits on the starter lower station reservation (base pad), the upper on the starter top station site.</summary>
        public bool UsesStarterLowerSite { get; internal set; }
        public bool UsesStarterUpperSite { get; internal set; }

        public bool HasErrors => Count(LiftIssueSeverity.Error) > 0;
        public bool HasWarnings => Count(LiftIssueSeverity.Warning) > 0;

        public int Count(LiftIssueSeverity severity)
        {
            int n = 0;
            foreach (var i in _issues) if (i.Severity == severity) n++;
            return n;
        }

        /// <summary>Whether a terminal has an error of its own.</summary>
        public bool HasErrorAt(TerminalEnd end)
        {
            foreach (var i in _issues) if (i.Severity == LiftIssueSeverity.Error && i.Terminal == end) return true;
            return false;
        }

        public bool Has(string code)
        {
            foreach (var i in _issues) if (i.Code == code) return true;
            return false;
        }

        /// <summary>The first error, or null.</summary>
        public LiftIssue? FirstError
        {
            get
            {
                foreach (var i in _issues) if (i.Severity == LiftIssueSeverity.Error) return i;
                return null;
            }
        }

        internal void Add(LiftIssueSeverity s, TerminalEnd? t, string code, string message) => _issues.Add(new LiftIssue(s, t, code, message));
        internal void Link(TerminalTrailLink link) => _links.Add(link);
    }

    /// <summary>
    /// Basic placement checks for a proposed lift (Step 4.1): terminals on the map and clear of each
    /// other, the upper higher than the lower, far enough apart, clear of protected land and of built
    /// trails except where a trail starts or ends at the terminal. Starter reservations may be used for
    /// their purpose: lower terminals on the base pad, an upper terminal on the starter top station site;
    /// a terminal may then also cover the starter lift line. Step 4.2 adds the ground profile under the
    /// straight line; Step 4.3 places towers so every span keeps its clearance within the span and height
    /// limits, and refuses a line they cannot carry. Cost is a later step, so a proposal with no errors is
    /// "OK so far", not buildable.
    /// </summary>
    public static class LiftPlacementCheck
    {
        /// <param name="lower">Lower terminal point (null: none yet).</param>
        /// <param name="upper">Upper terminal point, locked or previewed (null: none yet).</param>
        public static LiftPlacementReport Check(MapPoint? lower, MapPoint? upper, TerrainQuery query, ExclusionMask mask = null,
            StarterSites starter = null, TrailNetwork trails = null, LiftPlacementSettings settings = null, LiftNetwork lifts = null)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            settings ??= new LiftPlacementSettings();
            var frame = query.Field.Frame;

            LiftAlignment? alignment = null;
            double de = 0.0, dn = 1.0;
            if (lower.HasValue && upper.HasValue)
            {
                var a = LiftAlignment.Between(lower.Value, HeightAt(query, frame, lower.Value), upper.Value, HeightAt(query, frame, upper.Value));
                alignment = a;
                de = a.DirectionEast;
                dn = a.DirectionNorth;
            }

            TerminalFootprint? lowerFoot = lower.HasValue ? new TerminalFootprint(lower.Value, de, dn, settings.LowerWidthMeters, settings.LowerLengthMeters) : (TerminalFootprint?)null;
            TerminalFootprint? upperFoot = upper.HasValue ? new TerminalFootprint(upper.Value, de, dn, settings.UpperWidthMeters, settings.UpperLengthMeters) : (TerminalFootprint?)null;
            var report = new LiftPlacementReport(lowerFoot, upperFoot, alignment);

            if (lowerFoot.HasValue) CheckTerminal(report, TerminalEnd.Lower, lowerFoot.Value, query, frame, mask, starter, trails, settings, lifts);
            if (upperFoot.HasValue) CheckTerminal(report, TerminalEnd.Upper, upperFoot.Value, query, frame, mask, starter, trails, settings, lifts);
            if (alignment.HasValue) CheckLine(report, alignment.Value, lowerFoot.Value, upperFoot.Value, mask, settings);
            if (alignment.HasValue && !alignment.Value.IsDegenerate && lifts != null) CheckLiftCrossings(report, alignment.Value, lifts);
            if (lowerFoot.HasValue && frame.Contains(lowerFoot.Value.Center))
                report.LowerStation = LiftStation.For(TerminalEnd.Lower, lowerFoot.Value, query, settings.Profile, settings.Stations);
            if (upperFoot.HasValue && frame.Contains(upperFoot.Value.Center))
                report.UpperStation = LiftStation.For(TerminalEnd.Upper, upperFoot.Value, query, settings.Profile, settings.Stations);
            CheckStations(report, query, settings);
            if (alignment.HasValue && !alignment.Value.IsDegenerate && frame.Contains(lower.Value) && frame.Contains(upper.Value))
            {
                report.Profile = LiftProfile.Sample(lower.Value, upper.Value, query, settings.Profile);
                report.Towers = LiftTowerPlan.Place(report.Profile, query, settings.Towers);
                report.Cable = LiftCableLoop.Build(report.Towers, settings.Cable);
                CheckTowers(report, report.Towers);
                if (report.Cable != null)
                    report.Add(LiftIssueSeverity.Info, null, "cable", string.Format(CultureInfo.InvariantCulture, "cable loop {0:0} m · sag up to {1:0.0} m · bullwheels {2:0.0} m across",
                        report.Cable.LengthMeters, report.Cable.MaxSagMeters, 2 * report.Cable.BullwheelRadiusMeters));
                CheckClearance(report, report.Profile, report.Towers, settings);
            }

            return report;
        }

        static double HeightAt(TerrainQuery query, MapFrame frame, MapPoint p) =>
            query.HeightAt(new MapPoint(Math.Max(0.0, Math.Min(frame.SizeMeters, p.East)), Math.Max(0.0, Math.Min(frame.SizeMeters, p.North))));

        static string Name(TerminalEnd end) => end == TerminalEnd.Lower ? T("lower terminal") : T("upper terminal");

        static string NameOf(StationAnchorKind kind, TerminalEnd end) => kind switch
        {
            StationAnchorKind.Entry => T("{0}'s entry", Name(end)),
            StationAnchorKind.Load => T("{0}'s load", Name(end)),
            StationAnchorKind.Unload => T("{0}'s unload", Name(end)),
            _ => T("{0}'s exit", Name(end)),
        };

        static void CheckTerminal(LiftPlacementReport report, TerminalEnd end, TerminalFootprint foot, TerrainQuery query, MapFrame frame, ExclusionMask mask,
            StarterSites starter, TrailNetwork trails, LiftPlacementSettings settings, LiftNetwork lifts)
        {
            string name = Name(end);
            if (!frame.Contains(foot.Center))
            {
                report.Add(LiftIssueSeverity.Error, end, "off-map", T("the {0} is off the map", name));
                return;
            }

            if (!foot.InsideMap(frame)) report.Add(LiftIssueSeverity.Error, end, "edge", T("the {0}'s footprint runs past the map edge", name));

            // Protected land: starter reservations for their purpose, nothing else.
            bool onDesignated = false;
            if (mask != null)
            {
                foreach (var zone in mask.Zones)
                {
                    if (zone.Kind != ExclusionKind.Protected || zone.IsCorridor || zone.IsPath) continue;
                    if (!foot.Overlaps(zone.Bounds)) continue;
                    if (zone.Name == StarterSites.BasePadZone)
                    {
                        if (end == TerminalEnd.Lower)
                        {
                            onDesignated = true;
                            report.UsesStarterLowerSite = true;
                            report.Add(LiftIssueSeverity.Info, end, "base-pad", "the lower terminal is on the base pad (reserved for lower terminals)");
                        }
                        else
                        {
                            report.Add(LiftIssueSeverity.Error, end, "reserved", T("the base pad is reserved for lower terminals"));
                        }
                    }
                    else if (zone.Name == StarterSites.TopStationZone)
                    {
                        if (end == TerminalEnd.Upper)
                        {
                            onDesignated = true;
                            report.UsesStarterUpperSite = true;
                            report.Add(LiftIssueSeverity.Info, end, "top-site", "the upper terminal uses the starter top station site");
                        }
                        else
                        {
                            report.Add(LiftIssueSeverity.Error, end, "reserved", T("the starter top station site is reserved for an upper terminal"));
                        }
                    }
                    else
                    {
                        report.Add(LiftIssueSeverity.Error, end, "protected", T("the {0} overlaps protected land ({1})", name, zone.Said));
                    }
                }

                foreach (var zone in mask.Zones)
                {
                    if (zone.Kind != ExclusionKind.Protected || !zone.IsCorridor) continue;
                    if (!FootprintTouchesCorridor(foot, zone)) continue;
                    if (onDesignated) continue; // a starter terminal stands at the end of its own lift line
                    report.Add(LiftIssueSeverity.Error, end, "blocks-corridor", T("the {0} would block the {1}", name, zone.Said));
                }
            }

            if (starter != null && end == TerminalEnd.Lower)
            {
                if (foot.Overlaps(starter.Base.Lodge)) report.Add(LiftIssueSeverity.Error, end, "lodge", T("the lower terminal overlaps the base lodge"));
                if (foot.Overlaps(starter.Base.ParkingLot)) report.Add(LiftIssueSeverity.Error, end, "lot", T("the lower terminal overlaps the parking lot"));
            }

            // Uneven ground: allowed now (no grading yet), shown as a warning.
            double min = double.MaxValue, max = double.MinValue;
            foreach (var p in new[] { foot.Center, foot.Corner(0), foot.Corner(1), foot.Corner(2), foot.Corner(3) })
            {
                double h = HeightAt(query, frame, p);
                min = Math.Min(min, h);
                max = Math.Max(max, h);
            }

            if (max - min > settings.GroundVariationWarningMeters)
                report.Add(LiftIssueSeverity.Warning, end, "uneven", T("the ground under the {0} varies by {1:0.0} m (grading comes later)", name, max - min));

            if (trails != null) CheckTrails(report, end, foot, trails);
            if (lifts != null) CheckLifts(report, end, foot, lifts);
        }

        /// <summary>
        /// Step 4.9: a terminal may not overlap a built lift's terminal or stand under its line (within half
        /// the lift-line clearing of it).
        /// </summary>
        static void CheckLifts(LiftPlacementReport report, TerminalEnd end, TerminalFootprint foot, LiftNetwork lifts)
        {
            const double lineReach = 8.0;
            foreach (var lift in lifts.Lifts)
            {
                if (foot.Overlaps(lift.Lower) || foot.Overlaps(lift.Upper))
                {
                    report.Add(LiftIssueSeverity.Error, end, "lift", foot.Overlaps(lift.Lower) ? T("the {0} overlaps {1}'s lower terminal", Name(end), Named(lift.Name)) : T("the {0} overlaps {1}'s upper terminal", Name(end), Named(lift.Name)));
                    continue;
                }

                var a = lift.Lower.Center;
                var b = lift.Upper.Center;
                double de = b.East - a.East, dn = b.North - a.North;
                double length = Math.Sqrt(de * de + dn * dn);
                int steps = Math.Max(2, (int)Math.Ceiling(length / 2.0));
                for (int k = 0; k <= steps; k++)
                {
                    var p = new MapPoint(a.East + de * k / steps, a.North + dn * k / steps);
                    if (lift.Lower.Contains(p) || lift.Upper.Contains(p)) continue;
                    if (foot.DistanceTo(p) <= lineReach)
                    {
                        report.Add(LiftIssueSeverity.Error, end, "lift-line", T("the {0} would stand under {1}'s line", Name(end), Named(lift.Name)));
                        break;
                    }
                }
            }
        }

        /// <summary>Lines may cross a built lift's line (one passes above the other) — worth a warning, not an error.</summary>
        static void CheckLiftCrossings(LiftPlacementReport report, LiftAlignment line, LiftNetwork lifts)
        {
            var p = line.Lower;
            var q = line.Upper;
            foreach (var lift in lifts.Lifts)
            {
                if (Cross(p, q, lift.Lower.Center, lift.Upper.Center))
                    report.Add(LiftIssueSeverity.Warning, null, "crosses-lift", T("the line crosses {0}'s line (one must pass well above the other)", Named(lift.Name)));
            }
        }

        static bool Cross(MapPoint a, MapPoint b, MapPoint c, MapPoint d)
        {
            double Side(MapPoint o, MapPoint e, MapPoint x) => (e.East - o.East) * (x.North - o.North) - (e.North - o.North) * (x.East - o.East);
            double d1 = Side(a, b, c), d2 = Side(a, b, d), d3 = Side(c, d, a), d4 = Side(c, d, b);
            return d1 * d2 < 0 && d3 * d4 < 0;
        }

        /// <summary>
        /// A terminal may cover a trail only at the trail's start or end (the trail begins or finishes at
        /// the lift); covering a trail anywhere else would cut it, so it is an error.
        /// </summary>
        static void CheckTrails(LiftPlacementReport report, TerminalEnd end, TerminalFootprint foot, TrailNetwork trails)
        {
            foreach (var trail in trails.Trails)
            {
                var line = trail.Centerline;
                double reach = trail.WidthMeters / 2;
                int n = line.Count, firstOut = -1, lastOut = -1;
                bool any = false;
                for (int i = 0; i < n; i++)
                {
                    if (foot.DistanceTo(line[i]) <= reach) any = true;
                    else
                    {
                        if (firstOut < 0) firstOut = i;
                        lastOut = i;
                    }
                }

                if (!any) continue;
                bool middle = firstOut < 0;
                for (int i = firstOut + 1; !middle && i < lastOut; i++)
                    if (foot.DistanceTo(line[i]) <= reach) middle = true;
                bool atStart = !middle && firstOut > 0;
                bool atEnd = !middle && lastOut < n - 1;
                if (middle || atStart && atEnd)
                {
                    report.Add(LiftIssueSeverity.Error, end, "trail", T("the {0} would sit on {1} (a built trail)", Name(end), trail.Name));
                    continue;
                }

                report.Link(new TerminalTrailLink(trail.Id, end, atStart));
                report.Add(LiftIssueSeverity.Info, end, "trail-link", trail.Name + (atStart ? " starts at the " : " ends at the ") + Name(end));
            }
        }

        static void CheckLine(LiftPlacementReport report, LiftAlignment a, TerminalFootprint lower, TerminalFootprint upper, ExclusionMask mask, LiftPlacementSettings s)
        {
            if (a.IsDegenerate)
            {
                report.Add(LiftIssueSeverity.Error, null, "same-spot", T("both terminals are at the same spot"));
                return;
            }

            if (a.RiseMeters <= 0.0)
                report.Add(LiftIssueSeverity.Error, null, "reversed", T("the upper terminal is {0:0.0} m lower than the lower one — place the lower terminal first, at the bottom", -a.RiseMeters));
            if (a.HorizontalMeters < s.MinimumHorizontalMeters)
                report.Add(LiftIssueSeverity.Error, null, "too-close", T("the terminals are {0:0} m apart (at least {1:0} m)", a.HorizontalMeters, s.MinimumHorizontalMeters));
            if (lower.Overlaps(upper))
                report.Add(LiftIssueSeverity.Error, null, "overlap", T("the terminal footprints overlap"));

            if (a.RiseMeters > 0.0 && a.RiseMeters < s.LowRiseWarningMeters)
                report.Add(LiftIssueSeverity.Warning, null, "low-rise", T("it rises only {0:0.0} m", a.RiseMeters));
            if (a.InclinationDegrees > s.SteepWarningDegrees)
                report.Add(LiftIssueSeverity.Warning, null, "steep", T("average incline {0:0.0}° is steep for a chairlift (over {1:0}°)", a.InclinationDegrees, s.SteepWarningDegrees));
            if (a.HorizontalMeters > s.LongWarningMeters)
                report.Add(LiftIssueSeverity.Warning, null, "long", T("{0:0} m is a very long line (over {1:0} m)", a.HorizontalMeters, s.LongWarningMeters));

            if (mask != null && !(report.UsesStarterLowerSite && report.UsesStarterUpperSite))
            {
                foreach (var zone in mask.Zones)
                {
                    if (zone.Kind != ExclusionKind.Protected || !zone.IsCorridor) continue;
                    int steps = Math.Max(2, (int)Math.Ceiling(a.HorizontalMeters / 4.0));
                    for (int k = 1; k < steps; k++)
                    {
                        var p = a.PointAt((double)k / steps);
                        if (lower.Contains(p) || upper.Contains(p)) continue;
                        if (zone.DistanceTo(p) <= 0.0)
                        {
                            report.Add(LiftIssueSeverity.Warning, null, "crosses-corridor", T("the line crosses the {0}", zone.Said));
                            break;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Every anchor must be on the map (guests have to reach it); an exit on steep ground is a warning.
        /// </summary>
        static void CheckStations(LiftPlacementReport report, TerrainQuery query, LiftPlacementSettings s)
        {
            foreach (var station in new[] { report.LowerStation, report.UpperStation })
            {
                if (!station.HasValue) continue;
                foreach (var anchor in station.Value.Anchors)
                {
                    string name = NameOf(anchor.Kind, station.Value.End);
                    if (!anchor.OnMap)
                    {
                        report.Add(LiftIssueSeverity.Error, station.Value.End, "anchor-off-map", T("the {0} is off the map", name));
                        continue;
                    }

                    if (anchor.Kind == StationAnchorKind.Exit)
                    {
                        double slope = query.SlopeAt(anchor.Point).InclinationDegrees;
                        if (slope > s.Stations.SteepExitWarningDegrees)
                            report.Add(LiftIssueSeverity.Warning, station.Value.End, "steep-exit", T("the ground at the {0} is steep ({1:0}°)", name, slope));
                    }
                }
            }
        }

        /// <summary>
        /// Towers that carry the whole line are an info line; a line no tower layout within the limits can
        /// carry is an error naming where placement got stuck.
        /// </summary>
        static void CheckTowers(LiftPlacementReport report, LiftTowerPlan plan)
        {
            var c = CultureInfo.InvariantCulture;
            var t = plan.Settings;
            if (plan.IsComplete)
                report.Add(LiftIssueSeverity.Info, null, "towers", string.Format(c, "{0} tower{1} · longest span {2:0} m (max {3:0}) · tallest {4:0.0} m ({5:0}–{6:0} m)",
                    plan.Towers.Count, plan.Towers.Count == 1 ? "" : "s", plan.LongestSpanMeters, t.MaxSpanMeters, plan.TallestTowerMeters, t.MinTowerHeightMeters, t.MaxTowerHeightMeters));
            else
                report.Add(LiftIssueSeverity.Error, null, "towers-fail", T("towers cannot carry the line: {0}", plan.FailureReason));
        }

        /// <summary>
        /// Each stretch where the straight line between the terminals lacks clearance is listed. When the
        /// towers carry the line over all of them it is context (info); otherwise a warning beside the
        /// tower error.
        /// </summary>
        static void CheckClearance(LiftPlacementReport report, LiftProfile profile, LiftTowerPlan towers, LiftPlacementSettings s)
        {
            bool carried = towers != null && towers.IsComplete;
            var severity = carried ? LiftIssueSeverity.Info : LiftIssueSeverity.Warning;
            int shown = 0;
            foreach (var p in profile.Problems)
            {
                if (shown == Math.Max(0, s.MaxClearanceIssues)) break;
                shown++;
                string where = p.LengthMeters < 1.0
                    ? T("at {0:0} m", p.CrestMeters)
                    : T("{0:0}–{1:0} m along the line (crest at {2:0} m)", p.StartMeters, p.EndMeters, p.CrestMeters);
                string fix = carried ? T("the towers carry the line over it") : T("towers must carry the line over it");
                if (p.GroundAboveLine)
                    report.Add(severity, null, "ridge", T("ridge: the ground rises {0:0.0} m above the straight line {1} — {2}", -p.LowestClearanceMeters, where, fix));
                else
                    report.Add(severity, null, "low-clearance", T("low clearance: {0:0.0} m above the ground {1} (needs {2:0.0} m) — {3}", p.LowestClearanceMeters, where, p.RequiredAtCrestMeters, fix));
            }

            int more = profile.Problems.Count - shown;
            if (more > 0) report.Add(severity, null, "clearance-more", more == 1 ? T("{0} more stretch without clearance", more) : T("{0} more stretches without clearance", more));
        }

        static bool FootprintTouchesCorridor(TerminalFootprint foot, ExclusionZone corridor)
        {
            // Corridor = all points within half its width of the segment Start–End.
            double half = corridor.WidthMeters / 2;
            double de = corridor.End.East - corridor.Start.East, dn = corridor.End.North - corridor.Start.North;
            double len = Math.Sqrt(de * de + dn * dn);
            int steps = Math.Max(1, (int)Math.Ceiling(len / 1.0));
            for (int k = 0; k <= steps; k++)
            {
                var p = new MapPoint(corridor.Start.East + de * k / steps, corridor.Start.North + dn * k / steps);
                if (foot.DistanceTo(p) < half) return true;
            }

            return false;
        }
    }
}
