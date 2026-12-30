using System;
using System.Collections.Generic;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>
    /// Built facilities in the way of new trails and lifts (Step 7.3), the other side of <see cref="FacilityPlacementCheck"/>:
    /// a trail may not run over a building, a lift terminal may not stand on one and a lift line may not pass within
    /// <see cref="LineReachMeters"/> of one. Crossing an entrance's approach is allowed.
    /// </summary>
    public static class FacilityObstacles
    {
        /// <summary>As <see cref="FacilityPlacementSettings.LiftLineReachMeters"/>.</summary>
        public const double LineReachMeters = 8.0;

        public const double SampleSpacingMeters = 2.0;

        /// <summary>"runs into Base Lodge" when the trail's surface (half its width either side) covers a building; else null.</summary>
        public static string TrailBlocker(IReadOnlyList<MapPoint> centerline, double widthMeters, FacilityPlan plan)
        {
            if (plan == null || centerline == null || centerline.Count == 0) return null;
            double reach = widthMeters / 2;
            foreach (var site in plan.Sites)
            {
                var body = site.Footprint.Body;
                if (centerline.Count == 1)
                {
                    if (body.DistanceTo(centerline[0]) < reach) return T("runs into {0}", Named(site.Name));
                    continue;
                }

                for (int i = 0; i + 1 < centerline.Count; i++)
                    foreach (var p in Samples(centerline[i], centerline[i + 1]))
                        if (body.DistanceTo(p) < reach)
                            return T("runs into {0}", Named(site.Name));
            }

            return null;
        }

        /// <summary>Adds an error to <paramref name="report"/> for each built facility under a terminal or the line.</summary>
        public static void AddTo(LiftPlacementReport report, FacilityPlan plan)
        {
            if (report == null || plan == null) return;
            foreach (var site in plan.Sites)
            {
                var body = site.Footprint.Body;
                bool onTerminal = false;
                foreach (var end in new[] { TerminalEnd.Lower, TerminalEnd.Upper })
                {
                    var t = end == TerminalEnd.Lower ? report.Lower : report.Upper;
                    if (!t.HasValue || !body.Overlaps(Rect(t.Value))) continue;
                    report.Add(LiftIssueSeverity.Error, end, "facility", end == TerminalEnd.Lower ? T("the lower terminal would stand on {0}", Named(site.Name)) : T("the upper terminal would stand on {0}", Named(site.Name)));
                    onTerminal = true;
                }

                if (onTerminal || !report.Lower.HasValue || !report.Upper.HasValue) continue;
                var a = report.Lower.Value;
                var b = report.Upper.Value;
                foreach (var p in Samples(a.Center, b.Center))
                {
                    if (a.Contains(p) || b.Contains(p)) continue;
                    if (body.DistanceTo(p) <= LineReachMeters)
                    {
                        report.Add(LiftIssueSeverity.Error, null, "facility-line", T("the line would pass over {0}", Named(site.Name)));
                        break;
                    }
                }
            }
        }

        static OrientedRect Rect(TerminalFootprint f) => new OrientedRect(f.Center, f.DirectionEast, f.DirectionNorth, f.LengthMeters, f.WidthMeters);

        static IEnumerable<MapPoint> Samples(MapPoint a, MapPoint b)
        {
            double de = b.East - a.East, dn = b.North - a.North;
            int steps = Math.Max(1, (int)Math.Ceiling(Math.Sqrt(de * de + dn * dn) / SampleSpacingMeters));
            for (int k = 0; k <= steps; k++) yield return new MapPoint(a.East + de * k / steps, a.North + dn * k / steps);
        }
    }
}
