using System;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>Sizes of the protected starter sites (proposed defaults in meters).</summary>
    public sealed class StarterSiteSettings
    {
        /// <summary>Horizontal distance between the centers of the starter chair's lower and top stations.</summary>
        public double LiftLengthMeters { get; set; } = 600.0;

        /// <summary>Width of the cleared lift line (chairs, towers and a safe margin either side).</summary>
        public double LiftLineWidthMeters { get; set; } = 20.0;

        /// <summary>Top terminal footprint, including its unloading area.</summary>
        public double TopStationWidthMeters { get; set; } = 16.0;
        public double TopStationDepthMeters { get; set; } = 12.0;

        /// <summary>Free space kept around the top station footprint.</summary>
        public double TopClearanceMeters { get; set; } = 8.0;

        /// <summary>Soft forest edge beyond the base pad, the lift line and the top station.</summary>
        public double PadFeatherMeters { get; set; } = 12.0;
        public double LiftLineFeatherMeters { get; set; } = 6.0;
        public double TopFeatherMeters { get; set; } = 10.0;

        internal void Validate()
        {
            if (!(LiftLengthMeters >= 100.0 && LiftLengthMeters <= 1500.0)) throw new ArgumentOutOfRangeException(nameof(LiftLengthMeters), LiftLengthMeters, "Must be 100–1,500 m.");
            if (!(LiftLineWidthMeters >= 8.0 && LiftLineWidthMeters <= 60.0)) throw new ArgumentOutOfRangeException(nameof(LiftLineWidthMeters), LiftLineWidthMeters, "Must be 8–60 m.");
            if (!(TopStationWidthMeters > 0.0 && TopStationWidthMeters <= 100.0)) throw new ArgumentOutOfRangeException(nameof(TopStationWidthMeters), TopStationWidthMeters, "Must be 0–100 m.");
            if (!(TopStationDepthMeters > 0.0 && TopStationDepthMeters <= 100.0)) throw new ArgumentOutOfRangeException(nameof(TopStationDepthMeters), TopStationDepthMeters, "Must be 0–100 m.");
            if (!(TopClearanceMeters >= 0.0 && TopClearanceMeters <= 50.0)) throw new ArgumentOutOfRangeException(nameof(TopClearanceMeters), TopClearanceMeters, "Must be 0–50 m.");
            foreach (var (value, name) in new[] { (PadFeatherMeters, nameof(PadFeatherMeters)), (LiftLineFeatherMeters, nameof(LiftLineFeatherMeters)), (TopFeatherMeters, nameof(TopFeatherMeters)) })
                if (!(value >= 0.0 && value <= 100.0)) throw new ArgumentOutOfRangeException(name, value, "Must be 0–100 m.");
        }
    }

    /// <summary>
    /// Land reserved for the inherited starter assets: the base pad (lodge, lower station), the
    /// starter double chair's lift line running straight north (uphill) from the lower station, and its top
    /// station. Planned from the base site alone, so the same mountain always gives the same sites.
    /// </summary>
    public sealed class StarterSites
    {
        public const string BasePadZone = "Base pad";

        /// <summary>The level ground below the pad (parking lot and square): kept clear of trees, open to building.</summary>
        public const string BaseGroundZone = "Level ground by the lodge";
        public const string LiftLineZone = "Starter lift line";
        public const string TopStationZone = "Starter top station";
        public const string ReservoirZone = "reservoir";

        /// <summary>What the largest reservoir takes up from its middle: nobody builds here, so that it can always grow.</summary>
        public const double ReservoirRadiusMeters = 65.0;

        StarterSites(BaseSite baseSite, MapPoint lowerStation, MapPoint topStationCenter, MapRect topStation, MapRect topSite,
            double topElevation, StarterSiteSettings settings)
        {
            Base = baseSite;
            LiftBottom = lowerStation;
            LiftTop = topStationCenter;
            TopStation = topStation;
            TopSite = topSite;
            TopElevationMeters = topElevation;
            Settings = settings;
        }

        public BaseSite Base { get; }

        /// <summary>Lift line ends: lower station center and top station center.</summary>
        public MapPoint LiftBottom { get; }
        public MapPoint LiftTop { get; }

        /// <summary>Top station footprint and the protected site around it (footprint + clearance).</summary>
        public MapRect TopStation { get; }
        public MapRect TopSite { get; }

        /// <summary>Natural terrain height at the top station center.</summary>
        public double TopElevationMeters { get; }

        /// <summary>The middle of the reservoir; null on a mountain that has no place for one.</summary>
        public MapPoint? ReservoirAt { get; private set; }

        public double LiftRiseMeters => TopElevationMeters - Base.PadElevationMeters;

        public StarterSiteSettings Settings { get; }

        /// <summary>Plans the starter sites for a mountain that reserved a base.</summary>
        public static StarterSites Plan(GeneratedMountain mountain, StarterSiteSettings settings = null)
        {
            if (mountain == null) throw new ArgumentNullException(nameof(mountain));
            if (mountain.BaseSite == null) throw new ArgumentException("The mountain has no reserved base.", nameof(mountain));
            settings ??= new StarterSiteSettings();
            settings.Validate();

            var frame = mountain.Field.Frame;
            var bottom = mountain.BaseSite.LowerStation.Center;
            double halfDepth = 0.5 * settings.TopStationDepthMeters + settings.TopClearanceMeters;
            double topNorth = Math.Min(bottom.North + settings.LiftLengthMeters, frame.SizeMeters - halfDepth);
            var top = new MapPoint(bottom.East, topNorth);
            var station = MapRect.FromCenter(top, settings.TopStationWidthMeters, settings.TopStationDepthMeters);
            var site = station.Inflate(settings.TopClearanceMeters);
            var query = new TerrainQuery(mountain.Field);
            return new StarterSites(mountain.BaseSite, bottom, top, station, site, query.HeightAt(top), settings)
            {
                ReservoirAt = mountain.ReservoirAt,
            };
        }

        /// <summary>The protected zones (base pad, lift line, top station site, reservoir) and the cleared level ground below the pad.</summary>
        public ExclusionMask ToMask()
        {
            var s = Settings;
            var mask = new ExclusionMask(new[]
            {
                ExclusionZone.Rect(BasePadZone, ExclusionKind.Protected, Base.Pad, s.PadFeatherMeters),
                ExclusionZone.Rect(BaseGroundZone, ExclusionKind.Clearing, Base.LowerGround, s.PadFeatherMeters),
                ExclusionZone.Corridor(LiftLineZone, ExclusionKind.Protected, LiftBottom, LiftTop, s.LiftLineWidthMeters, s.LiftLineFeatherMeters),
                ExclusionZone.Rect(TopStationZone, ExclusionKind.Protected, TopSite, s.TopFeatherMeters),
            });
            if (ReservoirAt is MapPoint at) mask.Add(ExclusionZone.Corridor(ReservoirZone, ExclusionKind.Protected, at, at, 2.0 * ReservoirRadiusMeters, s.PadFeatherMeters));
            return mask;
        }
    }
}
