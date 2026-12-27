using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>What hangs on the rope: open chairs or closed cabins (D73).</summary>
    public enum LiftCarrier
    {
        Chair,
        Cabin,
    }

    /// <summary>Where on the mountain a lift model belongs (owner A11). Advice shown when choosing one; nothing is forbidden.</summary>
    public enum LiftRole
    {
        /// <summary>Green runs and short lifts low on the mountain.</summary>
        LowerMountain,

        /// <summary>Lifts that start or end halfway up.</summary>
        MidMountain,

        /// <summary>The long way from the base to the summit.</summary>
        BaseToSummit,
    }

    /// <summary>
    /// A lift model from the design's preset table (Step 4.6): seats per chair, rated line speed and dispatch
    /// interval. Ideal throughput follows from seats and interval alone (Step 4.8). "Chair" stands for a cabin
    /// too wherever seats, spacing and dispatch are meant (D73).
    /// </summary>
    public sealed class LiftPreset
    {
        public LiftPreset(string id, string name, int seats, double lineSpeedMetersPerSecond, double dispatchIntervalSeconds, bool detachable,
            LiftCarrier carrier = LiftCarrier.Chair, LiftRole role = LiftRole.LowerMountain)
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
            Carrier = carrier;
            Role = role;
        }

        public string Id { get; }
        public string Name { get; }
        public int Seats { get; }
        public double LineSpeedMetersPerSecond { get; }
        public double DispatchIntervalSeconds { get; }

        /// <summary>Chairs detach from the fast line in the stations (express); fixed-grip chairs never leave it.</summary>
        public bool Detachable { get; }

        public LiftCarrier Carrier { get; }
        public LiftRole Role { get; }

        /// <summary>"chair" or "cabin", for text about one of them.</summary>
        public string CarrierName => Carrier == LiftCarrier.Cabin ? "cabin" : "chair";

        /// <summary>Where the model belongs, in a few words for the player.</summary>
        public string RoleLabel => Role == LiftRole.BaseToSummit ? "base to summit" : Role == LiftRole.MidMountain ? "mid-mountain" : "green runs, lower mountain";

        /// <summary>Distance between chairs on the line: one chair leaves every dispatch interval at line speed.</summary>
        public double ChairSpacingMeters => LineSpeedMetersPerSecond * DispatchIntervalSeconds;

        /// <summary>Chairs leaving the load point per hour.</summary>
        public double DispatchesPerHour => 3600.0 / DispatchIntervalSeconds;

        /// <summary>The design's ideal throughput: seats × 3,600 / dispatch seconds (every seat filled).</summary>
        public double IdealRidersPerHour => Seats * DispatchesPerHour;

        public static readonly LiftPreset Double = new LiftPreset("double", "Double", 2, 2.3, 6.0, false);
        public static readonly LiftPreset FixedQuad = new LiftPreset("fixed-quad", "Fixed quad", 4, 2.5, 6.0, false);
        public static readonly LiftPreset ExpressQuad = new LiftPreset("express-quad", "Express quad", 4, 5.0, 6.0, true, role: LiftRole.MidMountain);
        public static readonly LiftPreset ExpressSix = new LiftPreset("express-six", "Express six", 6, 5.0, 6.0, true, role: LiftRole.BaseToSummit);
        public static readonly LiftPreset Gondola = new LiftPreset("gondola", "Gondola", 8, 6.0, 10.0, true, LiftCarrier.Cabin, LiftRole.BaseToSummit);

        /// <summary>The design's presets in table order.</summary>
        public static IReadOnlyList<LiftPreset> All { get; } = new[] { Double, FixedQuad, ExpressQuad, ExpressSix, Gondola };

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

    /// <summary>A chair passing a point of the loop: the n-th pass since travel zero, which chair, and at what rope travel.</summary>
    public readonly struct ChairPass
    {
        public ChairPass(long number, int chairIndex, double travelMeters)
        {
            Number = number;
            ChairIndex = chairIndex;
            TravelMeters = travelMeters;
        }

        public long Number { get; }
        public int ChairIndex { get; }
        public double TravelMeters { get; }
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
    /// Chairs spread evenly around a cable loop (Step 4.6) and carried round it (Step 4.7): the first at the
    /// start of the up strand at time zero, all clamped to the rope and moving at the line speed, so at any
    /// time each chair is exactly one spacing (measured along the rope) behind the next, through the strands
    /// and both turns alike. Positions depend only on simulation time.
    /// The dispatch interval is kept exactly (Step 4.8): the loop gets the fewest whole chairs that are no
    /// farther apart than the preset's spacing, and the line runs just slow enough (never above the rated
    /// speed, at most one chair's worth below it) that one chair passes every interval.
    /// </summary>
    public sealed class LiftChairSet
    {
        readonly List<ChairPose> _chairs;

        LiftChairSet(LiftPreset preset, LiftCableLoop loop, int count, double spacing)
        {
            Preset = preset;
            Loop = loop;
            Count = count;
            SpacingMeters = spacing;
            _chairs = new List<ChairPose>(count);
            PosesAt(0.0, _chairs);
        }

        public LiftPreset Preset { get; }
        public LiftCableLoop Loop { get; }
        public int Count { get; }

        /// <summary>Where the chairs hang at time zero.</summary>
        public IReadOnlyList<ChairPose> Chairs => _chairs;

        /// <summary>Actual spacing along the loop (at most the preset's, so the loop closes evenly on whole chairs).</summary>
        public double SpacingMeters { get; }

        public int SeatCount => Count * Preset.Seats;

        /// <summary>Actual line speed: spacing / dispatch interval, at most the preset's rated speed.</summary>
        public double LineSpeedMetersPerSecond => SpacingMeters / Preset.DispatchIntervalSeconds;

        /// <summary>Time between two chairs passing the same point: exactly the preset's dispatch interval.</summary>
        public double HeadwaySeconds => Preset.DispatchIntervalSeconds;

        /// <summary>Time for one chair to go once round the loop.</summary>
        public double LapSeconds => Loop.LengthMeters / LineSpeedMetersPerSecond;

        /// <summary>Distance along the loop of chair <paramref name="index"/> at a simulation time, within one lap (rope always running).</summary>
        public double DistanceAt(int index, double seconds) => DistanceAtTravel(index, LineSpeedMetersPerSecond * seconds);

        /// <summary>
        /// Distance along the loop of chair <paramref name="index"/> once the rope has moved
        /// <paramref name="travelMeters"/> since time zero (Step 4.10: a stopped rope stops adding travel).
        /// </summary>
        public double DistanceAtTravel(int index, double travelMeters)
        {
            if (index < 0 || index >= Count) throw new ArgumentOutOfRangeException(nameof(index));
            double lap = Loop.LengthMeters;
            // Travel is reduced to one lap first so long sessions keep their precision.
            double travel = lap > 0 ? travelMeters % lap : 0.0;
            double s = (index * SpacingMeters + travel) % lap;
            return s < 0 ? s + lap : s;
        }

        /// <summary>Where chair <paramref name="index"/> hangs at a simulation time.</summary>
        public ChairPose PoseAt(int index, double seconds) => PoseAtTravel(index, LineSpeedMetersPerSecond * seconds);

        public ChairPose PoseAtTravel(int index, double travelMeters) => PoseAtDistance(index, DistanceAtTravel(index, travelMeters));

        /// <summary>Chair <paramref name="index"/> hanging at a distance along the loop.</summary>
        public ChairPose PoseAtDistance(int index, double distanceMeters)
        {
            var c = Loop.Sample(distanceMeters);
            return new ChairPose(index, c.DistanceMeters, c.Point, c.ElevationMeters, c.HeadingEast, c.HeadingNorth, c.Part);
        }

        /// <summary>Every chair at a simulation time, in index order (fills <paramref name="into"/>, no other allocation).</summary>
        public void PosesAt(double seconds, List<ChairPose> into) => PosesAtTravel(LineSpeedMetersPerSecond * seconds, into);

        public void PosesAtTravel(double travelMeters, List<ChairPose> into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Clear();
            for (int k = 0; k < Count; k++) into.Add(PoseAtTravel(k, travelMeters));
        }

        /// <summary>
        /// Chairs passing the loop distance <paramref name="pointMeters"/> while the rope travels from
        /// <paramref name="fromTravel"/> (excluded) to <paramref name="toTravel"/> (included), in order: the
        /// n-th pass happens at travel point + n × spacing and carries chair (−n) mod count.
        /// </summary>
        public void PassesBetween(double pointMeters, double fromTravel, double toTravel, List<ChairPass> into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Clear();
            if (!(toTravel > fromTravel)) return;
            double sp = SpacingMeters;
            long j = (long)Math.Floor((fromTravel - pointMeters) / sp);
            for (; ; j++)
            {
                double t = pointMeters + j * sp;
                if (t <= fromTravel) continue;
                if (t > toTravel) break;
                into.Add(new ChairPass(j, (int)(((-j) % Count + Count) % Count), t));
            }
        }

        public static LiftChairSet Place(LiftCableLoop loop, LiftPreset preset)
        {
            if (loop == null) throw new ArgumentNullException(nameof(loop));
            if (preset == null) throw new ArgumentNullException(nameof(preset));
            double length = loop.LengthMeters;
            // The tolerance keeps a loop that is an exact multiple of the spacing from gaining a chair by rounding.
            int count = Math.Max(1, (int)Math.Ceiling(length / preset.ChairSpacingMeters - 1e-9));
            return new LiftChairSet(preset, loop, count, length / count);
        }
    }
}
