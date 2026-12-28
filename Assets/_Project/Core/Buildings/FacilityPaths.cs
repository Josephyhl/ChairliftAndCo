using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;

namespace ChairliftCo.Core.Buildings
{
    /// <summary>
    /// A walking path from a facility's approach to a place guests come from (Step 7.3): the base, or a lift's bottom or
    /// top station. Straight on the map for now. Not drawn: guests walk straight over the snow (owner, 2026-12-27).
    /// </summary>
    public readonly struct FacilityPath
    {
        public FacilityPath(MapPoint from, MapPoint to, string toName, int liftId, bool upper)
        {
            From = from;
            To = to;
            ToName = toName ?? throw new ArgumentNullException(nameof(toName));
            LiftId = liftId;
            Upper = upper;
        }

        /// <summary>The far end of the facility's approach.</summary>
        public MapPoint From { get; }

        /// <summary>The base pad's center or the station's center.</summary>
        public MapPoint To { get; }

        /// <summary>"Base", "Lift 2 bottom station".</summary>
        public string ToName { get; }

        /// <summary>The lift of a station path, else 0 (the base).</summary>
        public int LiftId { get; }

        public bool ToBase => LiftId == 0;

        /// <summary>For a station path: the top (unload) station.</summary>
        public bool Upper { get; }

        public double LengthMeters
        {
            get
            {
                double de = To.East - From.East, dn = To.North - From.North;
                return Math.Sqrt(de * de + dn * dn);
            }
        }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0} {1:0} m", ToName, LengthMeters);
    }

    /// <summary>
    /// Which walking paths reach a facility (Step 7.3): one to the base when the approach is within
    /// <see cref="FacilityPlacementSettings.BaseWalkMeters"/> of the base pad, and one to each lift station within
    /// <see cref="FacilityPlacementSettings.StationWalkMeters"/> of it — the base first, then lifts by id, bottom before top.
    /// </summary>
    public static class FacilityPaths
    {
        public const string BaseName = "Base";

        /// <summary>The strip of trees a path clears when its facility is built.</summary>
        public const double WidthMeters = 3.0;

        /// <summary>The tree clearing for <paramref name="path"/>, under the facility's clearing name so demolishing gives both back.</summary>
        public static ExclusionZone Clearing(FacilitySite site, FacilityPath path) =>
            ExclusionZone.Corridor(site.Clearing.Name, ExclusionKind.Clearing, path.From, path.To, WidthMeters, 0.0);

        public static List<FacilityPath> For(FacilityFootprint footprint, MapRect? basePad, LiftNetwork lifts, FacilityPlacementSettings settings = null)
        {
            settings ??= new FacilityPlacementSettings();
            var paths = new List<FacilityPath>();
            var from = footprint.ApproachPoint;
            if (basePad.HasValue && basePad.Value.DistanceTo(from) <= settings.BaseWalkMeters)
                paths.Add(new FacilityPath(from, basePad.Value.Center, BaseName, 0, false));
            if (lifts == null) return paths;

            var list = new List<BuiltLift>(lifts.Lifts);
            list.Sort((a, b) => a.Id.CompareTo(b.Id));
            foreach (var lift in list)
            {
                foreach (bool upper in new[] { false, true })
                {
                    var station = upper ? lift.Upper.Center : lift.Lower.Center;
                    var path = new FacilityPath(from, station, LiftStationReach.StationName(lift, upper), lift.Id, upper);
                    if (path.LengthMeters <= settings.StationWalkMeters) paths.Add(path);
                }
            }

            return paths;
        }

        /// <summary>"Base 23 m · Lift 2 bottom station 41 m", or "none".</summary>
        public static string Describe(IReadOnlyList<FacilityPath> paths)
        {
            if (paths == null || paths.Count == 0) return "none";
            var parts = new List<string>();
            foreach (var p in paths) parts.Add(p.ToString());
            return string.Join(" · ", parts);
        }
    }

    /// <summary>
    /// The facilities the inherited resort starts with (Step 7.3, design §2): the base lodge on its reserved place on the
    /// base pad, entrance facing south onto the pad. Already paid for and never removed.
    /// </summary>
    public static class StarterFacilities
    {
        public const string LodgeName = "Base Lodge";
        public const double LodgeFacingDegrees = 180.0;

        /// <summary>The inherited parking lot (Step 7.7: the design's "basic lot").</summary>
        public const string LotName = "Base Lot";

        public static FacilityFootprint Lodge(StarterSites starter)
        {
            if (starter == null) throw new ArgumentNullException(nameof(starter));
            return new FacilityFootprint(FacilityCatalog.Get(FacilityKind.Lodge), starter.Base.Lodge.Center, LodgeFacingDegrees);
        }

        /// <summary>The Base Lot on the place reserved for it beside the base (D75), its gate toward the lodge.</summary>
        public static FacilityFootprint Lot(StarterSites starter)
        {
            if (starter == null) throw new ArgumentNullException(nameof(starter));
            return new FacilityDraft(FacilityKind.ParkingLot).At(starter.Base.ParkingLot.Center, starter.Base);
        }

        /// <summary>Adds the starter lodge and, since Step 7.7, the Base Lot to an empty plan; returns the lodge.</summary>
        public static FacilitySite AddTo(FacilityPlan plan, StarterSites starter)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (plan.Count != 0) throw new InvalidOperationException("Starter facilities go into an empty plan.");
            var lodge = plan.PlaceStarter(Lodge(starter), LodgeName);
            plan.PlaceStarter(Lot(starter), LotName);
            return lodge;
        }
    }
}
