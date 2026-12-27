using System;
using System.Collections.Generic;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Trails
{
    /// <summary>
    /// Where the snow is groomed, as a map-wide field the terrain shader paints from (art pass 2, owner A6/A7):
    /// built trails and packed areas (lift stations, the base pad) become part of the mountain's own snow surface
    /// instead of strips lying on it, so edges can blend, junctions merge and nothing overlaps or flickers.
    /// </summary>
    /// <remarks>
    /// One texel holds four signed 16-bit values (−1…1), row 0 = south, texel centers at (i + ½) × texel size:
    /// <list type="bullet">
    /// <item>signed distance to the groomed edge ÷ <see cref="EdgeRangeMeters"/> (inside positive, clamped);</item>
    /// <item>distance across the trail from its centerline ÷ <see cref="AcrossRangeMeters"/> (right positive), which
    /// the corduroy follows round every bend;</item>
    /// <item>cosine and sine of the distance along the trail over <see cref="WavePeriodMeters"/>, for ski tracks that
    /// weave down the run (a periodic pair interpolates cleanly where a plain distance would not); the pair shrinks to
    /// zero toward a seam with another shape, where the stripes of both fade out.</item>
    /// </list>
    /// Shapes join with a smooth union of <see cref="BlendMeters"/>, which rounds the corners of junctions the way a
    /// groomer does. Where shapes overlap, across and along come from the one the point lies deepest inside.
    /// Cosmetic only: trail widths, routing and costs never read this map.
    /// </remarks>
    public sealed class GroomedSurfaceMap
    {
        public const int DefaultSize = 2048;
        public const double EdgeRangeMeters = 16.0;
        public const double AcrossRangeMeters = 64.0;
        public const double WavePeriodMeters = 46.0;

        /// <summary>Reach of the smooth union: two edges this close start to round into each other.</summary>
        public const double BlendMeters = 6.0;

        // Where two shapes are nearly equally deep, neither's stripes may show: neighboring texels could belong to either.
        const double SeamMeters = 1.6, SeamFadeMeters = 3.0;

        public const int Channels = 4;

        readonly short[] _texels;
        double[] _bestSquared = Array.Empty<double>();
        float[] _across = Array.Empty<float>();
        float[] _along = Array.Empty<float>();

        public GroomedSurfaceMap(double mapSizeMeters, int size = DefaultSize)
        {
            if (!(mapSizeMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(mapSizeMeters));
            if (size < 2 || size > 8192) throw new ArgumentOutOfRangeException(nameof(size));
            Size = size;
            MapSizeMeters = mapSizeMeters;
            MetersPerTexel = mapSizeMeters / size;
            _texels = new short[size * size * Channels];
            Clear();
        }

        public int Size { get; }
        public double MapSizeMeters { get; }
        public double MetersPerTexel { get; }

        /// <summary>Raw texels (four per texel), ready to upload as a signed-normalized 16-bit RGBA texture.</summary>
        public short[] Texels => _texels;

        /// <summary>Forgets every shape: nothing is groomed.</summary>
        public void Clear()
        {
            short none = Quantize(-1.0);
            for (int i = 0; i < _texels.Length; i += Channels)
            {
                _texels[i] = none;
                _texels[i + 1] = 0;
                _texels[i + 2] = 0;
                _texels[i + 3] = 0;
            }
        }

        /// <summary>Adds a trail: everything within half the width of its centerline, with round ends.</summary>
        public void AddTrail(IReadOnlyList<MapPoint> centerline, double widthMeters)
        {
            if (centerline == null) throw new ArgumentNullException(nameof(centerline));
            if (!(widthMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(widthMeters));
            if (centerline.Count < 2) return;
            double half = widthMeters / 2, reach = half + EdgeRangeMeters;

            double minE = double.MaxValue, minN = double.MaxValue, maxE = double.MinValue, maxN = double.MinValue;
            foreach (var p in centerline)
            {
                minE = Math.Min(minE, p.East);
                maxE = Math.Max(maxE, p.East);
                minN = Math.Min(minN, p.North);
                maxN = Math.Max(maxN, p.North);
            }

            if (!Window(minE - reach, minN - reach, maxE + reach, maxN + reach, out int x0, out int y0, out int x1, out int y1)) return;
            int w = x1 - x0 + 1, h = y1 - y0 + 1, count = w * h;
            if (_bestSquared.Length < count)
            {
                _bestSquared = new double[count];
                _across = new float[count];
                _along = new float[count];
            }

            for (int i = 0; i < count; i++) _bestSquared[i] = double.MaxValue;

            // Nearest point of the centerline for every texel in reach.
            double start = 0.0;
            for (int s = 0; s + 1 < centerline.Count; s++)
            {
                var a = centerline[s];
                var b = centerline[s + 1];
                double de = b.East - a.East, dn = b.North - a.North;
                double length = Math.Sqrt(de * de + dn * dn);
                if (length <= 0.0) continue;
                double ue = de / length, un = dn / length;
                if (Window(Math.Min(a.East, b.East) - reach, Math.Min(a.North, b.North) - reach,
                        Math.Max(a.East, b.East) + reach, Math.Max(a.North, b.North) + reach, out int sx0, out int sy0, out int sx1, out int sy1))
                {
                    for (int y = sy0; y <= sy1; y++)
                    for (int x = sx0; x <= sx1; x++)
                    {
                        double pe = (x + 0.5) * MetersPerTexel - a.East, pn = (y + 0.5) * MetersPerTexel - a.North;
                        double t = pe * ue + pn * un;
                        double side = pe * un - pn * ue; // right of travel is positive
                        double beyond = t < 0.0 ? t : t > length ? t - length : 0.0;
                        double squared = side * side + beyond * beyond;
                        int i = (y - y0) * w + (x - x0);
                        if (squared >= _bestSquared[i]) continue;
                        _bestSquared[i] = squared;
                        // Round a bend's outside the offset is the true distance, so stripes stay evenly spaced there.
                        bool end = s == 0 && t < 0.0 || s + 2 == centerline.Count && t > length;
                        double across = end ? side : (side < 0.0 ? -1.0 : 1.0) * Math.Sqrt(squared);
                        _across[i] = (float)across;
                        _along[i] = (float)(start + Math.Max(0.0, Math.Min(length, t)));
                    }
                }

                start += length;
            }

            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int i = (y - y0) * w + (x - x0);
                if (_bestSquared[i] == double.MaxValue) continue;
                Join(x, y, half - Math.Sqrt(_bestSquared[i]), _across[i], _along[i]);
            }
        }

        /// <summary>
        /// Adds a packed area: a rectangle with rounded corners, its length along (<paramref name="directionEast"/>,
        /// <paramref name="directionNorth"/>), which is also the way its corduroy runs.
        /// </summary>
        public void AddArea(MapPoint center, double directionEast, double directionNorth, double lengthMeters, double widthMeters, double cornerMeters)
        {
            double n = Math.Sqrt(directionEast * directionEast + directionNorth * directionNorth);
            if (!(n > 0.0)) throw new ArgumentException("The direction must not be zero.");
            if (!(lengthMeters > 0.0) || !(widthMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(lengthMeters));
            double ue = directionEast / n, un = directionNorth / n;
            double corner = Math.Max(0.0, Math.Min(cornerMeters, 0.5 * Math.Min(lengthMeters, widthMeters)));
            double hl = lengthMeters / 2 - corner, hw = widthMeters / 2 - corner;
            double reach = 0.5 * Math.Sqrt(lengthMeters * lengthMeters + widthMeters * widthMeters) + EdgeRangeMeters;
            if (!Window(center.East - reach, center.North - reach, center.East + reach, center.North + reach, out int x0, out int y0, out int x1, out int y1)) return;
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                double pe = (x + 0.5) * MetersPerTexel - center.East, pn = (y + 0.5) * MetersPerTexel - center.North;
                double along = pe * ue + pn * un, side = pe * un - pn * ue;
                double qx = Math.Abs(along) - hl, qy = Math.Abs(side) - hw;
                double ox = Math.Max(qx, 0.0), oy = Math.Max(qy, 0.0);
                double outside = Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0.0) - corner;
                Join(x, y, -outside, side, along);
            }
        }

        /// <summary>Signed distance to the groomed edge at a texel, meters (inside positive; clamped to ±<see cref="EdgeRangeMeters"/>).</summary>
        public double InsideAt(int x, int y) => _texels[Channels * (y * Size + x)] / 32767.0 * EdgeRangeMeters;

        /// <summary>Distance across the trail from its centerline at a texel, meters.</summary>
        public double AcrossAt(int x, int y) => _texels[Channels * (y * Size + x) + 1] / 32767.0 * AcrossRangeMeters;

        /// <summary>Signed distance to the groomed edge at the texel holding <paramref name="point"/>, meters.</summary>
        public double InsideAt(MapPoint point) => InsideAt(TexelOf(point.East), TexelOf(point.North));

        int TexelOf(double meters) => Math.Max(0, Math.Min(Size - 1, (int)(meters / MetersPerTexel)));

        void Join(int x, int y, double inside, double across, double along)
        {
            if (inside <= -EdgeRangeMeters) return;
            int k = Channels * (y * Size + x);
            double old = _texels[k] / 32767.0 * EdgeRangeMeters;
            // Smooth maximum: exact where the edges are further apart than the blend, rounded where they meet.
            double t = Math.Max(0.0, Math.Min(1.0, 0.5 + 0.5 * (inside - old) / BlendMeters));
            double joined = old + (inside - old) * t + BlendMeters * t * (1.0 - t);
            _texels[k] = Quantize(joined / EdgeRangeMeters);
            // The stripes die out toward a seam between two shapes: the wave's length is how clearly this shape owns the texel.
            double owned = Math.Max(0.0, Math.Min(1.0, (Math.Abs(inside - old) - SeamMeters) / SeamFadeMeters));
            if (inside < old)
            {
                double have = Math.Sqrt((double)_texels[k + 2] * _texels[k + 2] + (double)_texels[k + 3] * _texels[k + 3]) / 32767.0;
                if (have <= owned) return;
                _texels[k + 2] = (short)Math.Round(_texels[k + 2] * owned / have);
                _texels[k + 3] = (short)Math.Round(_texels[k + 3] * owned / have);
                return;
            }

            double phase = 2.0 * Math.PI * along / WavePeriodMeters;
            _texels[k + 1] = Quantize(across / AcrossRangeMeters);
            _texels[k + 2] = Quantize(owned * Math.Cos(phase));
            _texels[k + 3] = Quantize(owned * Math.Sin(phase));
        }

        bool Window(double minE, double minN, double maxE, double maxN, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = Math.Max(0, (int)Math.Floor(minE / MetersPerTexel - 0.5));
            y0 = Math.Max(0, (int)Math.Floor(minN / MetersPerTexel - 0.5));
            x1 = Math.Min(Size - 1, (int)Math.Ceiling(maxE / MetersPerTexel - 0.5));
            y1 = Math.Min(Size - 1, (int)Math.Ceiling(maxN / MetersPerTexel - 0.5));
            return x0 <= x1 && y0 <= y1;
        }

        static short Quantize(double v) => (short)Math.Round(Math.Max(-1.0, Math.Min(1.0, v)) * 32767.0);
    }
}
