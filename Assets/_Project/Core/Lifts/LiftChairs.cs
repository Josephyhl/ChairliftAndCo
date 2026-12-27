using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>
    /// A lift model from the design's preset table (Step 4.6): seats per chair, line speed and dispatch
    /// interval. Ideal throughput and ride numbers come in Step 4.8.
    /// </summary>
    public sealed class LiftPreset
    {
        public LiftPreset(string id, string name, int seats, double lineSpeedMetersPerSecond, double dispatchIntervalSeconds, bool detachable)
        {
            if (seats < 1) throw new ArgumentOutOfRangeException(nameof(seats));
            if (!(lineSpeedMetersPerSecond > 0.0)) throw new ArgumentOutOfRangeException(nameof(lineSpeedMetersPerSecond));
            if (!(dispatchIntervalSeconds > 0.0)) throw new ArgumentOutOfRangeException(nameof(dispatchIntervalSeconds));
            Id = id;
            Name = name;
            Seats = seats;
            LineSpeedMetersPerSecond = lineSpeedMetersPerSecond;
            DispatchIntervalSeconds = dispatchIntervalSeconds;
            Detachable = detachable;
        }

        public string Id { get; }
        public string Name { get; }
        public int Seats { get; }
        public double LineSpeedMetersPerSecond { get; }
        public double DispatchIntervalSeconds { get; }

        /// <summary>Chairs detach from the fast line in the stations (express); fixed-grip chairs never leave it.</summary>
        public bool Detachable { get; }

        /// <summary>Distance between chairs on the line: one chair leaves every dispatch interval at line speed.</summary>
        public double ChairSpacingMeters => LineSpeedMetersPerSecond * DispatchIntervalSeconds;

        public static readonly LiftPreset Double = new LiftPreset("double", "Double", 2, 2.3, 6.0, false);
        public static readonly LiftPreset FixedQuad = new LiftPreset("fixed-quad", "Fixed quad", 4, 2.5, 6.0, false);
        public static readonly LiftPreset ExpressQuad = new LiftPreset("express-quad", "Express quad", 4, 5.0, 6.0, true);

        /// <summary>The design's presets in table order.</summary>
        public static IReadOnlyList<LiftPreset> All { get; } = new[] { Double, FixedQuad, ExpressQuad };

        public override string ToString() => Name;
    }

    /// <summary>What a piece of a chair is.</summary>
    public enum ChairPartKind
    {
        /// <summary>Clamp on the cable and the bar down to the chair.</summary>
        Hanger,

        /// <summary>The frame across the chair behind and under the seats.</summary>
        Frame,

        /// <summary>One seat cushion per rider.</summary>
        Seat,

        /// <summary>One back rest per rider.</summary>
        Back,

        /// <summary>The foot rest bar in front.</summary>
        Footrest,
    }

    /// <summary>A box of a chair in chair space (meters): origin at the cable grip, +Y up, +Z the way riders face, +X to their right.</summary>
    public readonly struct ChairPart
    {
        public ChairPart(ChairPartKind kind, int seat, double cx, double cy, double cz, double sx, double sy, double sz)
        {
            Kind = kind;
            Seat = seat;
            CenterX = cx;
            CenterY = cy;
            CenterZ = cz;
            SizeX = sx;
            SizeY = sy;
            SizeZ = sz;
        }

        public ChairPartKind Kind { get; }

        /// <summary>Seat index (0 = leftmost as riders see it) for seats and backs; -1 otherwise.</summary>
        public int Seat { get; }
        public double CenterX { get; }
        public double CenterY { get; }
        public double CenterZ { get; }
        public double SizeX { get; }
        public double SizeY { get; }
        public double SizeZ { get; }
        public double MinX => CenterX - SizeX / 2;
        public double MaxX => CenterX + SizeX / 2;
    }

    /// <summary>
    /// The placeholder chair for a seat count (Step 4.6): one cushion and back rest per seat side by side,
    /// with a gap between neighbours so each seat reads on its own, a frame, a foot rest and the hanger up
    /// to the grip. Plain data; the mesh is built from it in Runtime.
    /// </summary>
    public sealed class ChairLayout
    {
        /// <summary>Seat width and the gap between neighbouring seats, meters.</summary>
        public const double SeatWidthMeters = 0.50;
        public const double SeatGapMeters = 0.08;
        public const double SeatPitchMeters = SeatWidthMeters + SeatGapMeters;

        /// <summary>Distance from the cable grip down to the seat surface.</summary>
        public const double HangerMeters = 2.6;

        readonly List<ChairPart> _parts;

        ChairLayout(int seats, List<ChairPart> parts)
        {
            Seats = seats;
            _parts = parts;
        }

        public int Seats { get; }
        public IReadOnlyList<ChairPart> Parts => _parts;

        /// <summary>Overall width of the seating, meters.</summary>
        public double WidthMeters => Seats * SeatPitchMeters - SeatGapMeters;

        public int Count(ChairPartKind kind)
        {
            int n = 0;
            foreach (var p in _parts) if (p.Kind == kind) n++;
            return n;
        }

        public static ChairLayout For(int seats)
        {
            if (seats < 1 || seats > 8) throw new ArgumentOutOfRangeException(nameof(seats), "1–8 seats");
            var parts = new List<ChairPart>();
            double width = seats * SeatPitchMeters - SeatGapMeters;
            double seatY = -HangerMeters;

            // Hanger: from the grip straight down behind the chair, then the frame across behind the backs.
            double frameY = seatY + 0.30;
            parts.Add(new ChairPart(ChairPartKind.Hanger, -1, 0, frameY / 2, -0.35, 0.08, -frameY, 0.08));
            parts.Add(new ChairPart(ChairPartKind.Frame, -1, 0, frameY, -0.33, width + 0.12, 0.07, 0.07));
            parts.Add(new ChairPart(ChairPartKind.Frame, -1, 0, seatY - 0.07, 0.0, width + 0.12, 0.06, 0.55));
            parts.Add(new ChairPart(ChairPartKind.Footrest, -1, 0, seatY - 0.45, 0.42, width, 0.05, 0.10));

            for (int i = 0; i < seats; i++)
            {
                double x = (i - (seats - 1) / 2.0) * SeatPitchMeters;
                parts.Add(new ChairPart(ChairPartKind.Seat, i, x, seatY + 0.04, 0.02, SeatWidthMeters, 0.08, 0.50));
                // The back rest meets its cushion, so each rider's seat reads as one piece.
                parts.Add(new ChairPart(ChairPartKind.Back, i, x, seatY + 0.33, -0.255, SeatWidthMeters, 0.58, 0.07));
            }

            return new ChairLayout(seats, parts);
        }
    }

    /// <summary>Where one chair hangs on the loop.</summary>
    public readonly struct ChairPose
    {
        public ChairPose(int index, double distanceMeters, MapPoint point, double gripElevationMeters, double headingEast, double headingNorth, CablePart part)
        {
            Index = index;
            DistanceMeters = distanceMeters;
            Point = point;
            GripElevationMeters = gripElevationMeters;
            HeadingEast = headingEast;
            HeadingNorth = headingNorth;
            Part = part;
        }

        public int Index { get; }

        /// <summary>Distance along the loop from its start.</summary>
        public double DistanceMeters { get; }
        public MapPoint Point { get; }

        /// <summary>Elevation of the grip on the cable.</summary>
        public double GripElevationMeters { get; }

        /// <summary>Unit direction of travel in plan view (riders face it).</summary>
        public double HeadingEast { get; }
        public double HeadingNorth { get; }
        public CablePart Part { get; }
    }

    /// <summary>
    /// Chairs spread evenly around a cable loop (Step 4.6, still; motion is Step 4.7): as many as fit at the
    /// preset's spacing (line speed × dispatch interval), spaced evenly so the loop closes, the first at the
    /// start of the up strand.
    /// </summary>
    public sealed class LiftChairSet
    {
        readonly List<ChairPose> _chairs;

        LiftChairSet(LiftPreset preset, LiftCableLoop loop, List<ChairPose> chairs, double spacing)
        {
            Preset = preset;
            Loop = loop;
            _chairs = chairs;
            SpacingMeters = spacing;
        }

        public LiftPreset Preset { get; }
        public LiftCableLoop Loop { get; }
        public IReadOnlyList<ChairPose> Chairs => _chairs;

        /// <summary>Actual spacing along the loop (at least the preset's, so the loop closes evenly).</summary>
        public double SpacingMeters { get; }

        public int SeatCount => _chairs.Count * Preset.Seats;

        public static LiftChairSet Place(LiftCableLoop loop, LiftPreset preset)
        {
            if (loop == null) throw new ArgumentNullException(nameof(loop));
            if (preset == null) throw new ArgumentNullException(nameof(preset));
            double length = loop.LengthMeters;
            int count = Math.Max(1, (int)Math.Floor(length / preset.ChairSpacingMeters));
            double spacing = length / count;
            var points = loop.Points;
            var chairs = new List<ChairPose>(count);
            int segment = 1;
            for (int k = 0; k < count; k++)
            {
                double s = k * spacing;
                while (segment < points.Count - 1 && points[segment].DistanceMeters < s) segment++;
                var a = points[segment - 1];
                var b = points[segment];
                double span = b.DistanceMeters - a.DistanceMeters;
                double t = span > 0 ? Math.Max(0.0, Math.Min(1.0, (s - a.DistanceMeters) / span)) : 0.0;
                var p = new MapPoint(a.Point.East + (b.Point.East - a.Point.East) * t, a.Point.North + (b.Point.North - a.Point.North) * t);
                double z = a.ElevationMeters + (b.ElevationMeters - a.ElevationMeters) * t;
                double he = b.Point.East - a.Point.East, hn = b.Point.North - a.Point.North;
                double h = Math.Sqrt(he * he + hn * hn);
                if (h > 0) { he /= h; hn /= h; }
                else { he = 0; hn = 1; }
                chairs.Add(new ChairPose(k, s, p, z, he, hn, b.Part));
            }

            return new LiftChairSet(preset, loop, chairs, spacing);
        }
    }
}
