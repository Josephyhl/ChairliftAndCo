using ChairliftCo.Core.Randomness;

namespace ChairliftCo.Core.Terrain
{
    /// <summary>
    /// Smooth 2D lattice value noise in [-1, 1] for bounded terrain detail.
    /// </summary>
    /// <remarks>
    /// Each integer lattice point gets a value in [-1, 1] from a hash of (key, x, y); between lattice
    /// points the values are blended with the quintic fade 6t⁵ − 15t⁴ + 10t³, so the noise has continuous
    /// first and second derivatives. The blend is a convex combination, so the result never leaves
    /// [-1, 1], and its slope along an axis is at most 2 × 1.875 = 3.75 per lattice unit.
    /// Only +, − and × are used, so results are identical on every IEEE 754 platform.
    /// </remarks>
    public readonly struct ValueNoise
    {
        /// <summary>Upper bound of |∂noise/∂x| and |∂noise/∂y| per lattice unit.</summary>
        public const double MaxAxisSlope = 3.75;

        readonly ulong _key;

        public ValueNoise(ulong key) => _key = key;

        public double Sample(double x, double y)
        {
            long x0 = FloorToLong(x);
            long y0 = FloorToLong(y);
            double tx = Fade(x - x0);
            double ty = Fade(y - y0);

            double a = Lattice(x0, y0);
            double b = Lattice(x0 + 1, y0);
            double c = Lattice(x0, y0 + 1);
            double d = Lattice(x0 + 1, y0 + 1);

            double bottom = a + (b - a) * tx;
            double top = c + (d - c) * tx;
            return bottom + (top - bottom) * ty;
        }

        /// <summary>Lattice value in [-1, 1].</summary>
        public double Lattice(long x, long y)
        {
            unchecked
            {
                ulong h = DeterministicRandom.Mix(_key ^ DeterministicRandom.Mix((ulong)x * 0x9E3779B97F4A7C15UL + (ulong)y));
                return (h >> 11) * (2.0 / (1UL << 53)) - 1.0;
            }
        }

        static double Fade(double t) => t * t * t * (t * (t * 6.0 - 15.0) + 10.0);

        static long FloorToLong(double value)
        {
            long truncated = (long)value;
            return value < truncated ? truncated - 1 : truncated;
        }
    }
}
