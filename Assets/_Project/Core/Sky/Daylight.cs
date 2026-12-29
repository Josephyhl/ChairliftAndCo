using System;

namespace ChairliftCo.Core.Sky
{
    /// <summary>
    /// The sun over the resort on one date (Step 10.8): when it rises and sets, where it stands and how light it is. Worked out from the
    /// latitude and the date alone; the resort keeps standard time all winter. Only for the eye: no rule of the simulation asks it but the
    /// sun's melting of the snow.
    /// </summary>
    public readonly struct Daylight
    {
        /// <summary>New England.</summary>
        public const double DefaultLatitudeDegrees = 44.0;

        /// <summary>When the sun stands highest on average, by the clock: a little before twelve, east of the middle of the time zone.</summary>
        const double MeanNoon = 11.88;

        const double Tilt = 23.44, RiseElevation = -0.833, Dark = -6.0, Bright = 6.0, Radians = Math.PI / 180.0;

        readonly double _sinLatitude, _cosLatitude, _sinDeclination, _cosDeclination;

        Daylight(double latitudeDegrees, double declinationDegrees, double noonHour)
        {
            NoonHour = noonHour;
            _sinLatitude = Math.Sin(latitudeDegrees * Radians);
            _cosLatitude = Math.Cos(latitudeDegrees * Radians);
            _sinDeclination = Math.Sin(declinationDegrees * Radians);
            _cosDeclination = Math.Cos(declinationDegrees * Radians);
            double half = Math.Clamp((Math.Sin(RiseElevation * Radians) - _sinLatitude * _sinDeclination) / (_cosLatitude * _cosDeclination), -1.0, 1.0);
            double hours = Math.Acos(half) / Radians / 15.0;
            SunriseHour = noonHour - hours;
            SunsetHour = noonHour + hours;
        }

        public static Daylight On(DateTime date, double latitudeDegrees = DefaultLatitudeDegrees)
        {
            if (!(Math.Abs(latitudeDegrees) <= 65.0)) throw new ArgumentOutOfRangeException(nameof(latitudeDegrees), latitudeDegrees, "The sun rises and sets every day up to 65 degrees.");
            double b = 2.0 * Math.PI * (date.DayOfYear - 81) / 364.0, aheadMinutes = 9.87 * Math.Sin(2.0 * b) - 7.53 * Math.Cos(b) - 1.5 * Math.Sin(b);
            return new Daylight(latitudeDegrees, -Tilt * Math.Cos(2.0 * Math.PI * (date.DayOfYear + 10) / 365.24), MeanNoon - aheadMinutes / 60.0);
        }

        /// <summary>Times of day, 24 hours.</summary>
        public double SunriseHour { get; }

        public double NoonHour { get; }

        public double SunsetHour { get; }
        public double LengthHours => SunsetHour - SunriseHour;

        /// <summary>How high the sun stands; below 0 it is under the horizon.</summary>
        public double SunElevationDegrees(double hour) => Math.Asin(Math.Clamp(SinElevation(hour), -1.0, 1.0)) / Radians;

        /// <summary>Where the sun stands: 0 = north, clockwise.</summary>
        public double SunAzimuthDegrees(double hour)
        {
            double angle = 15.0 * (hour - NoonHour) * Radians;
            double east = -_cosDeclination * Math.Sin(angle), north = _sinDeclination * _cosLatitude - _cosDeclination * _sinLatitude * Math.Cos(angle);
            double azimuth = Math.Atan2(east, north) / Radians;
            return azimuth < 0.0 ? azimuth + 360.0 : azimuth;
        }

        /// <summary>How light it is under a clear sky: 0 night, 1 full day, in between at dusk and dawn.</summary>
        public double LightAt(double hour)
        {
            double s = Math.Clamp((SunElevationDegrees(hour) - Dark) / (Bright - Dark), 0.0, 1.0);
            return s * s * (3.0 - 2.0 * s);
        }

        double SinElevation(double hour) => _sinLatitude * _sinDeclination + _cosLatitude * _cosDeclination * Math.Cos(15.0 * (hour - NoonHour) * Radians);
    }
}
