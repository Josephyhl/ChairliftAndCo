using System;
using System.Collections.Generic;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Runtime.Winter
{
    /// <summary>A trail as its snow is drawn: the line, the width and where its segments meet.</summary>
    public sealed class TrailLine
    {
        readonly double[] _ends;

        public TrailLine(BuiltTrail trail, IReadOnlyList<SnowSegmentView> segments)
        {
            if (segments.Count < 1 || segments.Count > TrailSnowMap.MostSegments) throw new ArgumentOutOfRangeException(nameof(segments));
            Id = trail.Id;
            Centerline = trail.Centerline;
            WidthMeters = trail.WidthMeters;
            _ends = new double[segments.Count + 1];
            for (int i = 0; i < segments.Count; i++) _ends[i + 1] = segments[i].ToMeters;
        }

        public int Id { get; }
        public IReadOnlyList<MapPoint> Centerline { get; }
        public double WidthMeters { get; }
        public int Segments => _ends.Length - 1;
        public double LengthMeters => _ends[Segments];

        /// <summary>Mean length of a segment on the map; the shader turns segment coordinates back into meters with it.</summary>
        public double SegmentMeters => LengthMeters / Segments;

        /// <summary>Which segment a place along the line is in, and how far through it: 2.5 is the middle of the third.</summary>
        public double Coordinate(double along)
        {
            int i = 0;
            while (i < Segments - 1 && along > _ends[i + 1]) i++;
            double length = _ends[i + 1] - _ends[i];
            return i + (length > 0.0 ? Math.Max(0.0, Math.Min(1.0, (along - _ends[i]) / length)) : 0.0);
        }

        /// <summary>The other way round: meters along the line at a segment coordinate.</summary>
        public double Along(double coordinate)
        {
            int i = Math.Max(0, Math.Min(Segments - 1, (int)coordinate));
            return _ends[i] + (coordinate - i) * (_ends[i + 1] - _ends[i]);
        }

        /// <summary>The point <paramref name="along"/> meters down the line and the way the trail runs there (unit, east and north).</summary>
        public MapPoint At(double along, out double east, out double north)
        {
            int i = 1;
            double length = Distance(Centerline[0], Centerline[1]);
            while (i < Centerline.Count - 1 && along > length)
            {
                along -= length;
                i++;
                length = Distance(Centerline[i - 1], Centerline[i]);
            }

            var a = Centerline[i - 1];
            var b = Centerline[i];
            east = length > 0.0 ? (b.East - a.East) / length : 0.0;
            north = length > 0.0 ? (b.North - a.North) / length : 1.0;
            along = Math.Max(0.0, Math.Min(length, along));
            return new MapPoint(a.East + east * along, a.North + north * along);
        }

        /// <summary>Distance to the line, and where that is: meters along it and to the right of it.</summary>
        public double Nearest(MapPoint point, out double along, out double across)
        {
            double best = double.MaxValue, start = 0.0;
            along = across = 0.0;
            for (int i = 0; i + 1 < Centerline.Count; i++)
            {
                var a = Centerline[i];
                var b = Centerline[i + 1];
                double length = Distance(a, b);
                if (length <= 0.0) continue;
                double ue = (b.East - a.East) / length, un = (b.North - a.North) / length, pe = point.East - a.East, pn = point.North - a.North;
                double on = Math.Max(0.0, Math.Min(length, pe * ue + pn * un)), side = pe * un - pn * ue, beyond = pe * ue + pn * un - on;
                double squared = side * side + beyond * beyond;
                if (squared < best)
                {
                    best = squared;
                    along = start + on;
                    across = (side < 0.0 ? -1.0 : 1.0) * Math.Sqrt(squared);
                }

                start += length;
            }

            return Math.Sqrt(best);
        }

        internal static double Distance(MapPoint a, MapPoint b) => Math.Sqrt((b.East - a.East) * (b.East - a.East) + (b.North - a.North) * (b.North - a.North));
    }

    /// <summary>
    /// Which trail and which of its segments every spot of the map belongs to, painted once when the trails change (M10 art). Four
    /// 16-bit values a texel: the trail's place in the list plus one (0 off the trails), the segment coordinate ÷ 256, meters to the
    /// right of the centerline ÷ 128 + ½, and meters to the nearer end ÷ 64 (1: farther). What the segments look like is kept apart in a small table, so a change of the
    /// snow never paints the map again. Where trails overlap,
    /// the one a spot lies deepest inside has it, as in <see cref="GroomedSurfaceMap"/>.
    /// </summary>
    public sealed class TrailSnowMap
    {
        public const int DefaultSize = 1024;
        public const int MostSegments = 255;
        public const int Channels = 4;

        /// <summary>The map reaches this far beyond a trail's edge: further than its borders stray in the shader, and a texel more.</summary>
        public const double MarginMeters = 18.0;

        /// <summary>A trail has nothing to say over another one this close to its ends: it joins there.</summary>
        const double JoinMeters = 24.0;

        readonly float[] _inside;

        public TrailSnowMap(double mapSizeMeters, int size = DefaultSize)
        {
            Size = size;
            MapSizeMeters = mapSizeMeters;
            Texels = new ushort[Channels * size * size];
            _inside = new float[size * size];
        }

        public int Size { get; }
        public double MapSizeMeters { get; }
        public double MetersPerTexel => MapSizeMeters / Size;
        public ushort[] Texels { get; }

        public void Paint(IReadOnlyList<TrailLine> trails)
        {
            Array.Clear(Texels, 0, Texels.Length);
            for (int i = 0; i < _inside.Length; i++) _inside[i] = float.NegativeInfinity;
            for (int t = 0; t < trails.Count; t++) Paint(trails[t], (ushort)(t + 1));
        }

        void Paint(TrailLine trail, ushort slot)
        {
            double half = trail.WidthMeters / 2.0, reach = half + MarginMeters, start = 0.0, meters = MetersPerTexel;
            for (int s = 0; s + 1 < trail.Centerline.Count; s++)
            {
                var a = trail.Centerline[s];
                var b = trail.Centerline[s + 1];
                double length = TrailLine.Distance(a, b);
                if (length <= 0.0) continue;
                double ue = (b.East - a.East) / length, un = (b.North - a.North) / length;
                int x0 = Texel(Math.Min(a.East, b.East) - reach), x1 = Texel(Math.Max(a.East, b.East) + reach);
                int y0 = Texel(Math.Min(a.North, b.North) - reach), y1 = Texel(Math.Max(a.North, b.North) + reach);
                for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    double pe = (x + 0.5) * meters - a.East, pn = (y + 0.5) * meters - a.North;
                    double along = pe * ue + pn * un, side = pe * un - pn * ue;
                    double on = Math.Max(0.0, Math.Min(length, along)), beyond = along - on;
                    double away = Math.Sqrt(side * side + beyond * beyond);
                    int i = y * Size + x;
                    // Toward its ends a trail gives way: where it joins another, that one keeps its snow.
                    double inside = Math.Min(half - away, 0.35 * Math.Max(0.0, Math.Min(start + on, trail.LengthMeters - start - on) - JoinMeters));
                    // Along one trail the nearest stretch counts, or the round end of the stretch before would lie over the next one.
                    bool own = Texels[Channels * i] == slot;
                    if (away > reach || (own ? away >= Math.Abs(Texels[Channels * i + 2] / 65535.0 - 0.5) * 128.0 : inside <= _inside[i])) continue;
                    _inside[i] = (float)inside;
                    Texels[Channels * i] = slot;
                    Texels[Channels * i + 1] = (ushort)Math.Round(trail.Coordinate(start + on) / 256.0 * 65535.0);
                    Texels[Channels * i + 2] = (ushort)Math.Round(Math.Max(0.0, Math.Min(1.0, (side < 0.0 ? -away : away) / 128.0 + 0.5)) * 65535.0);
                    Texels[Channels * i + 3] = (ushort)Math.Round(Math.Max(0.0, Math.Min(1.0, Math.Min(start + on, trail.LengthMeters - start - on) / 64.0)) * 65535.0);
                }

                start += length;
            }
        }

        /// <summary>Place in the list of the trail that has this spot (−1: none), and its share of the texels around it.</summary>
        public int TrailAt(MapPoint point, out float share)
        {
            double x = point.East / MetersPerTexel - 0.5, y = point.North / MetersPerTexel - 0.5, fx = x - Math.Floor(x), fy = y - Math.Floor(y);
            int slot = SlotAt((int)Math.Floor(x + 0.5), (int)Math.Floor(y + 0.5));
            share = 0f;
            for (int k = 0; k < 4; k++)
                if (SlotAt((int)Math.Floor(x) + (k & 1), (int)Math.Floor(y) + (k >> 1)) == slot)
                    share += (float)(((k & 1) == 0 ? 1.0 - fx : fx) * (k < 2 ? 1.0 - fy : fy));
            return slot - 1;
        }

        int SlotAt(int x, int y) => Texels[Channels * (Math.Max(0, Math.Min(Size - 1, y)) * Size + Math.Max(0, Math.Min(Size - 1, x)))];

        int Texel(double meters) => Math.Max(0, Math.Min(Size - 1, (int)(meters / MetersPerTexel)));
    }
}
