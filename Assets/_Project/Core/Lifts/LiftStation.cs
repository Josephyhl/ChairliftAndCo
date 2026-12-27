using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Terrain;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>Where anchors sit relative to a station (proposed defaults in meters).</summary>
    public sealed class LiftStationSettings
    {
        /// <summary>Load and unload points: this far from the bullwheel center along the line, under the up strand.</summary>
        public double LoadOffsetMeters { get; set; } = 3.0;

        /// <summary>The lower station's queue entry: this far behind the station's back edge, on the up-strand side.</summary>
        public double EntrySetbackMeters { get; set; } = 3.0;

        /// <summary>The upper station's exit: this far beyond the station's side edge, on the up-strand side.</summary>
        public double ExitSetbackMeters { get; set; } = 3.0;

        /// <summary>Placeholder roof height above the ground at the station center.</summary>
        public double RoofHeightMeters { get; set; } = 10.0;

        /// <summary>Exit ground steeper than this is a warning (guests ski off there).</summary>
        public double SteepExitWarningDegrees { get; set; } = 30.0;
    }

    /// <summary>What a station anchor is for.</summary>
    public enum StationAnchorKind
    {
        /// <summary>Lower station: where guests join the lift's queue.</summary>
        Entry,

        /// <summary>Lower station: where riders board, under the up strand.</summary>
        Load,

        /// <summary>Upper station: where riders get off, under the up strand.</summary>
        Unload,

        /// <summary>Upper station: where guests leave the lift toward the trails.</summary>
        Exit,
    }

    /// <summary>A point guests use at a station, on the ground, with the way they face there.</summary>
    public readonly struct StationAnchor
    {
        public StationAnchor(StationAnchorKind kind, MapPoint point, double groundMeters, double facingEast, double facingNorth, bool onMap)
        {
            Kind = kind;
            Point = point;
            GroundMeters = groundMeters;
            FacingEast = facingEast;
            FacingNorth = facingNorth;
            OnMap = onMap;
        }

        public StationAnchorKind Kind { get; }
        public MapPoint Point { get; }

        /// <summary>Ground elevation at the anchor (clamped to the map edge when off the map).</summary>
        public double GroundMeters { get; }

        /// <summary>Unit direction a guest faces at the anchor (toward the load point, uphill when boarding, away from the lift at the exit).</summary>
        public double FacingEast { get; }
        public double FacingNorth { get; }
        public bool OnMap { get; }

        /// <summary>Compass bearing of <see cref="FacingEast"/>/<see cref="FacingNorth"/>: 0 north, 90 east.</summary>
        public double FacingDegrees
        {
            get
            {
                double b = Math.Atan2(FacingEast, FacingNorth) * 180.0 / Math.PI;
                if (b < 0) b += 360.0;
                return b >= 360.0 ? b - 360.0 : b;
            }
        }
    }

    /// <summary>
    /// A terminal station turned to its line (Step 4.5): the footprint, the bullwheel (center at the
    /// terminal center, at the terminal line height, radius half the gauge) and the guest anchors. Directions:
    /// <see cref="UphillEast"/>/<see cref="UphillNorth"/> point up the line (from the lower to the upper
    /// terminal); the up strand runs on the right of that direction (D43). The lower station has an entry
    /// behind it and a load point just in front of the bullwheel under the up strand; the upper station has
    /// an unload point just before the bullwheel under the up strand and an exit off its up-strand side.
    /// The station faces the line: the lower one uphill, the upper one downhill. Plain data.
    /// </summary>
    public readonly struct LiftStation
    {
        readonly StationAnchor[] _anchors;

        LiftStation(TerminalEnd end, TerminalFootprint footprint, double groundMeters, double lineHeightMeters, double roofMeters, double radius,
            double ue, double un, StationAnchor[] anchors)
        {
            End = end;
            Footprint = footprint;
            GroundMeters = groundMeters;
            LineHeightMeters = lineHeightMeters;
            RoofMeters = roofMeters;
            BullwheelRadiusMeters = radius;
            UphillEast = ue;
            UphillNorth = un;
            _anchors = anchors;
        }

        public TerminalEnd End { get; }
        public TerminalFootprint Footprint { get; }
        public MapPoint Center => Footprint.Center;

        /// <summary>Ground at the station center.</summary>
        public double GroundMeters { get; }

        /// <summary>Height of the cable (and bullwheel) above the ground at the center.</summary>
        public double LineHeightMeters { get; }
        public double BullwheelElevationMeters => GroundMeters + LineHeightMeters;
        public double BullwheelRadiusMeters { get; }

        /// <summary>Placeholder roof elevation.</summary>
        public double RoofMeters { get; }

        /// <summary>Unit direction up the line (lower to upper terminal; north while only the lower terminal exists).</summary>
        public double UphillEast { get; }
        public double UphillNorth { get; }

        /// <summary>Unit direction the station faces: toward the other terminal (uphill for the lower station, downhill for the upper).</summary>
        public double FacingEast => End == TerminalEnd.Lower ? UphillEast : -UphillEast;
        public double FacingNorth => End == TerminalEnd.Lower ? UphillNorth : -UphillNorth;

        /// <summary>Compass bearing the station faces: 0 north, 90 east.</summary>
        public double FacingDegrees
        {
            get
            {
                double b = Math.Atan2(FacingEast, FacingNorth) * 180.0 / Math.PI;
                if (b < 0) b += 360.0;
                return b >= 360.0 ? b - 360.0 : b;
            }
        }

        /// <summary>Unit direction to the up-strand side (right of uphill).</summary>
        public double UpSideEast => UphillNorth;
        public double UpSideNorth => -UphillEast;

        public IReadOnlyList<StationAnchor> Anchors => _anchors ?? Array.Empty<StationAnchor>();

        /// <summary>Lower station: Entry. Upper station: Unload.</summary>
        public StationAnchor In => _anchors[0];

        /// <summary>Lower station: Load. Upper station: Exit.</summary>
        public StationAnchor Out => _anchors[1];

        public StationAnchor? Find(StationAnchorKind kind)
        {
            if (_anchors == null) return null;
            foreach (var a in _anchors) if (a.Kind == kind) return a;
            return null;
        }

        /// <summary>Orients a station on its footprint (whose direction is up the line) and places its anchors.</summary>
        public static LiftStation For(TerminalEnd end, TerminalFootprint footprint, TerrainQuery query, LiftProfileSettings profile = null, LiftStationSettings settings = null)
        {
            if (query == null) throw new ArgumentNullException(nameof(query));
            profile ??= new LiftProfileSettings();
            settings ??= new LiftStationSettings();
            var frame = query.Field.Frame;
            double ue = footprint.DirectionEast, un = footprint.DirectionNorth;
            double re = un, rn = -ue;
            double half = Math.Max(0.5, profile.GaugeMeters / 2);
            var c = footprint.Center;
            double ground = Height(query, frame, c);

            MapPoint Offset(double along, double right) => new MapPoint(c.East + ue * along + re * right, c.North + un * along + rn * right);

            StationAnchor Anchor(StationAnchorKind kind, MapPoint p, double fe, double fn) =>
                new StationAnchor(kind, p, Height(query, frame, p), fe, fn, frame.Contains(p));

            StationAnchor[] anchors;
            if (end == TerminalEnd.Lower)
            {
                var entry = Offset(-(footprint.LengthMeters / 2 + settings.EntrySetbackMeters), half);
                var load = Offset(settings.LoadOffsetMeters, half);
                anchors = new[] { Anchor(StationAnchorKind.Entry, entry, ue, un), Anchor(StationAnchorKind.Load, load, ue, un) };
            }
            else
            {
                var unload = Offset(-settings.LoadOffsetMeters, half);
                var exit = Offset(-settings.LoadOffsetMeters, footprint.WidthMeters / 2 + settings.ExitSetbackMeters);
                anchors = new[] { Anchor(StationAnchorKind.Unload, unload, ue, un), Anchor(StationAnchorKind.Exit, exit, re, rn) };
            }

            return new LiftStation(end, footprint, ground, profile.TerminalLineHeightMeters, ground + settings.RoofHeightMeters, half, ue, un, anchors);
        }

        static double Height(TerrainQuery query, MapFrame frame, MapPoint p) =>
            query.HeightAt(new MapPoint(Math.Max(0.0, Math.Min(frame.SizeMeters, p.East)), Math.Max(0.0, Math.Min(frame.SizeMeters, p.North))));
    }
}
