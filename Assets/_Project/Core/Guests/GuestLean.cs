using System;

namespace ChairliftCo.Core.Guests
{
    /// <summary>
    /// How far a skier or snowboarder leans into a turn (Step 5.2): the balance angle atan(v² / (g·r)) of a
    /// carved turn at speed v on radius r, capped at <see cref="MaxDegrees"/>. Positive leans to the right
    /// (a right turn), negative to the left; zero going straight. Movement (5.3–5.4) supplies speed and
    /// radius; the figure view rolls the guest by this angle about its contact with the snow.
    /// </summary>
    public static class GuestLean
    {
        public const double Gravity = 9.81;

        /// <summary>Steepest lean drawn, degrees (racers reach more; leisure guests rarely pass this).</summary>
        public const double MaxDegrees = 40.0;

        /// <summary>
        /// Lean in degrees for <paramref name="speedMetersPerSecond"/> on a turn of signed
        /// <paramref name="turnRadiusMeters"/> (positive turning right, negative left, infinite or 0 for straight).
        /// </summary>
        public static double Degrees(double speedMetersPerSecond, double turnRadiusMeters)
        {
            if (double.IsNaN(speedMetersPerSecond) || double.IsNaN(turnRadiusMeters)) return 0.0;
            if (turnRadiusMeters == 0.0 || double.IsInfinity(turnRadiusMeters)) return 0.0;
            double v = Math.Max(0.0, speedMetersPerSecond);
            double angle = Math.Atan(v * v / (Gravity * Math.Abs(turnRadiusMeters))) * 180.0 / Math.PI;
            return Math.Sign(turnRadiusMeters) * Math.Min(MaxDegrees, angle);
        }
    }
}
