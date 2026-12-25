using System;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>
    /// Sizes of the starter base buildings and the reserved pad around them. All values are proposed
    /// gameplay defaults in meters; footprints are axis-aligned (width east–west × depth north–south).
    /// </summary>
    public sealed class BaseSiteSettings
    {
        /// <summary>Starter lodge with ticket window and kitchen.</summary>
        public double LodgeWidthMeters { get; set; } = 32.0;
        public double LodgeDepthMeters { get; set; } = 20.0;

        /// <summary>Bottom terminal of the starter double chair, including its loading area.</summary>
        public double StationWidthMeters { get; set; } = 16.0;
        public double StationDepthMeters { get; set; } = 12.0;

        /// <summary>Basic starter parking lot.</summary>
        public double LotWidthMeters { get; set; } = 60.0;
        public double LotDepthMeters { get; set; } = 40.0;

        /// <summary>Free space between footprints and between footprints and the pad edge.</summary>
        public double ClearanceMeters { get; set; } = 8.0;

        /// <summary>Narrowest blend ring joining the level pad to the surrounding terrain.</summary>
        public double MinBlendMeters { get; set; } = 24.0;

        /// <summary>The blend ring is widened until the grade it adds stays below this (0.10 = 10 %).</summary>
        public double MaxBlendGrade { get; set; } = 0.10;
    }

    /// <summary>
    /// The reserved base area: a level pad holding the starter lodge, the lower lift station and the
    /// parking lot, joined to the surrounding terrain by a smooth blend ring.
    /// </summary>
    /// <remarks>
    /// Layout from east to west: lower station, lodge, lot, in one row along the pad's north (uphill) edge,
    /// separated by <see cref="BaseSiteSettings.ClearanceMeters"/>. A row keeps the pad shallow in the
    /// uphill direction, so the cut and fill on the sloping apron stay small, and every building faces the
    /// mountain; the starter lift can climb straight north from the station.
    /// </remarks>
    public sealed class BaseSite
    {
        internal BaseSite(MapRect pad, double padElevation, double blendMeters, MapRect lowerStation, MapRect lodge, MapRect parkingLot)
        {
            Pad = pad;
            PadElevationMeters = padElevation;
            BlendMeters = blendMeters;
            LowerStation = lowerStation;
            Lodge = lodge;
            ParkingLot = parkingLot;
        }

        /// <summary>The level area; every sample inside it is exactly <see cref="PadElevationMeters"/>.</summary>
        public MapRect Pad { get; }

        public double PadElevationMeters { get; }

        /// <summary>Width of the ring around the pad over which terrain blends back to its natural shape.</summary>
        public double BlendMeters { get; }

        public MapRect LowerStation { get; }
        public MapRect Lodge { get; }
        public MapRect ParkingLot { get; }

        /// <summary>
        /// Plans the footprints with the pad's north edge at <paramref name="northEdge"/> and the lower
        /// station centered on <paramref name="stationEast"/>.
        /// </summary>
        internal static (MapRect pad, MapRect station, MapRect lodge, MapRect lot) Plan(BaseSiteSettings s, double stationEast, double northEdge)
        {
            double gap = s.ClearanceMeters;
            double top = northEdge - gap; // every footprint's north side lines up, facing the mountain

            var station = new MapRect(stationEast - s.StationWidthMeters / 2.0, top - s.StationDepthMeters, stationEast + s.StationWidthMeters / 2.0, top);
            double east = station.MinEast - gap;
            var lodge = new MapRect(east - s.LodgeWidthMeters, top - s.LodgeDepthMeters, east, top);
            east = lodge.MinEast - gap;
            var lot = new MapRect(east - s.LotWidthMeters, top - s.LotDepthMeters, east, top);

            double depth = Math.Max(s.StationDepthMeters, Math.Max(s.LodgeDepthMeters, s.LotDepthMeters)) + 2.0 * gap;
            var pad = new MapRect(lot.MinEast - gap, northEdge - depth, station.MaxEast + gap, northEdge);
            return (pad, station, lodge, lot);
        }

        internal static void Validate(BaseSiteSettings s)
        {
            Positive(s.LodgeWidthMeters, nameof(s.LodgeWidthMeters));
            Positive(s.LodgeDepthMeters, nameof(s.LodgeDepthMeters));
            Positive(s.StationWidthMeters, nameof(s.StationWidthMeters));
            Positive(s.StationDepthMeters, nameof(s.StationDepthMeters));
            Positive(s.LotWidthMeters, nameof(s.LotWidthMeters));
            Positive(s.LotDepthMeters, nameof(s.LotDepthMeters));
            if (!(s.ClearanceMeters >= 4.0))
                throw new ArgumentOutOfRangeException(nameof(s.ClearanceMeters), s.ClearanceMeters, "Must be at least 4 m (one sample spacing).");
            Positive(s.MinBlendMeters, nameof(s.MinBlendMeters));
            if (!(s.MaxBlendGrade > 0.0 && s.MaxBlendGrade <= 1.0))
                throw new ArgumentOutOfRangeException(nameof(s.MaxBlendGrade), s.MaxBlendGrade, "Must be in (0, 1].");
        }

        static void Positive(double value, string name)
        {
            if (!(value > 0.0 && value <= 500.0))
                throw new ArgumentOutOfRangeException(name, value, "Must be between 0 and 500 m.");
        }
    }
}
