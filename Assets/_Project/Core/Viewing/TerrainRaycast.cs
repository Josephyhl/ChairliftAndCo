using System;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Viewing
{
    /// <summary>Finds where a ray first meets a height-field surface (for zoom-to-pointer and picking).</summary>
    public static class TerrainRaycast
    {
        /// <summary>
        /// Marches along the ray in <paramref name="stepMeters"/> steps until it passes below the ground,
        /// then bisects that step to about a millimetre. Positions where
        /// <paramref name="groundHeight"/> returns NaN (off the map) never count as a hit.
        /// </summary>
        /// <remarks>A ridge thinner than one step can be skipped; 2 m (half a sample) is the default.</remarks>
        public static bool TryCast(Vector3d origin, Vector3d direction, Func<double, double, double> groundHeight,
            double maxDistance, out Vector3d hit, double stepMeters = 2.0)
        {
            if (groundHeight == null) throw new ArgumentNullException(nameof(groundHeight));
            if (!(stepMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(stepMeters), stepMeters, "Step must be positive.");
            hit = default;
            if (!(maxDistance > 0.0) || !(direction.Length > 0.0)) return false;

            var dir = direction.Normalized();
            double previous = 0.0;
            if (Below(origin, groundHeight)) return false; // starting underground: no meaningful hit

            for (double t = stepMeters; ; t += stepMeters)
            {
                if (t > maxDistance) t = maxDistance;
                if (Below(origin + dir * t, groundHeight))
                {
                    double low = previous, high = t;
                    for (int i = 0; i < 40 && high - low > 1e-3; i++)
                    {
                        double mid = 0.5 * (low + high);
                        if (Below(origin + dir * mid, groundHeight)) high = mid;
                        else low = mid;
                    }

                    var p = origin + dir * high;
                    double ground = groundHeight(p.X, p.Z);
                    hit = new Vector3d(p.X, ground, p.Z);
                    return true;
                }

                if (t >= maxDistance) return false;
                previous = t;
            }
        }

        static bool Below(Vector3d p, Func<double, double, double> groundHeight)
        {
            double h = groundHeight(p.X, p.Z);
            return !double.IsNaN(h) && p.Y <= h;
        }
    }
}
