using System;

namespace ChairliftCo.Core.Snow
{
    /// <summary>One hour's weather at one height: what the snow there feels.</summary>
    public readonly struct HourAir
    {
        public HourAir(double temperatureC, double snowCm = 0.0, double rainMm = 0.0, double sun = 0.0)
        {
            TemperatureC = temperatureC;
            SnowCm = snowCm;
            RainMm = rainMm;
            Sun = sun;
        }

        public double TemperatureC { get; }

        /// <summary>Fresh snow and rain of the hour.</summary>
        public double SnowCm { get; }

        public double RainMm { get; }

        /// <summary>How strongly the sun shines on level ground: 0 at night or under thick clouds, 1 straight from above.</summary>
        public double Sun { get; }

        /// <summary>The same hour <paramref name="meters"/> higher up: colder, with more snow, and with snow instead of rain where it freezes.</summary>
        public HourAir Higher(double meters, SnowSettings settings)
        {
            double t = TemperatureC - settings.CoolingPerMeter * meters;
            double more = Math.Max(0.0, 1.0 + settings.SnowfallPerMeter * meters);
            bool freezes = RainMm > 0.0 && t <= settings.RainFreezesC;
            return new HourAir(t, SnowCm * more + (freezes ? RainMm * settings.SnowCmPerRainMm : 0.0), freezes ? 0.0 : RainMm, Sun);
        }
    }

    /// <summary>
    /// The snow in one place: how deep it lies and what its surface is like (Step 10.1). Everything that happens to it is here, for trails and
    /// open ground alike: an hour of weather, runs, a snowcat, snow from a gun. A plain value that can be stored as it is.
    /// </summary>
    [Serializable]
    public struct SnowPack
    {
        /// <summary>Snow that fell, with the loose part of it; and snow that was made. Centimeters.</summary>
        public double NaturalCm, LooseCm, MadeCm;

        /// <summary>The surface, each 0–1: how wet, how much ice, how bumpy, how much of the snowcat's work is left.</summary>
        public double Wet, Ice, Bumps, Corduroy;

        public double DepthCm => NaturalCm + MadeCm;

        /// <summary>What it would be as water, millimeters.</summary>
        public double WaterMm(SnowSettings s) => (NaturalCm - LooseCm) * s.SettledMmPerCm + LooseCm * s.LooseMmPerCm + MadeCm * s.MadeMmPerCm;

        /// <summary>An hour of weather; returns what melted, millimeters of water.</summary>
        /// <param name="exposure">How the ground faces the sun: 0 level, up to 1 steep to the south, down to -1 steep to the north.</param>
        public double Weather(in HourAir air, double exposure, SnowSettings s)
        {
            double t = air.TemperatureC;
            if (air.SnowCm > 0.0)
            {
                NaturalCm += air.SnowCm;
                LooseCm += air.SnowCm;
                Corduroy *= Math.Max(0.0, 1.0 - air.SnowCm / s.HidesCorduroyCm);
                Ice *= Math.Max(0.0, 1.0 - air.SnowCm / s.HidesIceCm);
                Bumps *= Math.Max(0.0, 1.0 - air.SnowCm / s.FillsBumpsCm);
            }

            double sun = air.Sun * Math.Clamp(1.0 + exposure, 0.1, 2.0) * Math.Clamp((t + 4.0) / 6.0, 0.0, 1.0); // in hard frost the sun melts nothing
            double melted = Melt(s.MeltMmPerDegreeHour * Math.Max(0.0, t) + s.SunMeltMmPerHour * sun + s.MeltMmPerRainMm * air.RainMm, s);
            if (DepthCm <= 0.0)
            {
                this = default;
                return melted;
            }

            Wet = Math.Min(1.0, Wet + (melted + air.RainMm) / s.SoakedMm);
            if (t < 0.0)
            {
                double frozen = Wet * Math.Min(1.0, -t * s.FreezesPerDegreeHour);
                Wet -= frozen;
                Ice = Math.Min(1.0, Ice + frozen * s.IceFromWet);
            }
            else
            {
                Ice *= 1.0 - 0.25 * Wet; // it thaws
                Wet *= 1.0 - s.DrainsPerHour;
            }

            Settle(Math.Min(1.0, s.SettlesPerHour * (1.0 + 0.5 * Math.Max(0.0, t) + 6.0 * Wet)), s);
            return melted;
        }

        /// <summary>Guests ski over it; returns what they take with them, millimeters of water. Narrow trails are skied over more often in each place.</summary>
        /// <param name="condition">What they found it like.</param>
        public double Ski(int runs, double widthMeters, double slopeDegrees, SnowCondition condition, SnowSettings s)
        {
            if (runs <= 0 || DepthCm <= 0.0) return 0.0;
            double n = runs * s.UsualWidthMeters / Math.Max(4.0, widthMeters);
            Settle(1.0 - Math.Exp(-n / s.RunsToPack), s);
            Corduroy = Math.Max(0.0, Corduroy - n / s.RunsToEraseCorduroy);
            double steep = Math.Clamp((slopeDegrees - s.MogulsFromDegrees) / (s.MogulsFullDegrees - s.MogulsFromDegrees), 0.0, 1.5);
            Bumps = Math.Min(1.0, Bumps + n * steep / s.RunsToMoguls);
            return Remove(n * s.WornCmPerRun * WearOf(condition) * (0.6 + slopeDegrees / 25.0), s);
        }

        /// <summary>How fast a surface wears against a groomed one.</summary>
        static double WearOf(SnowCondition condition) => condition switch
        {
            SnowCondition.Slush => 1.6,
            SnowCondition.ThinCover => 1.2,
            SnowCondition.Moguls => 1.1,
            SnowCondition.Icy => 0.8,
            SnowCondition.Powder => 0.7,
            _ => 1.0,
        };

        /// <summary>A snowcat goes over it: loose snow is packed, bumps are gone and most ice is broken up. It brings no snow.</summary>
        public void Groom(SnowSettings s)
        {
            Settle(1.0, s);
            Bumps = 0.0;
            Ice *= 0.3;
            Corduroy = 1.0;
        }

        /// <summary>A gun adds machine-made snow.</summary>
        public void Make(double centimeters, SnowSettings s)
        {
            if (!(centimeters > 0.0)) return;
            MadeCm += centimeters;
            Corduroy *= Math.Max(0.0, 1.0 - 0.5 * centimeters / s.HidesCorduroyCm);
            Ice *= Math.Max(0.0, 1.0 - centimeters / s.HidesIceCm);
        }

        /// <summary>
        /// What the surface is called (Step 10.3), the first that applies: too little snow counts before everything, then what the weather has done
        /// (slush, powder, ice), then what the guests and the snowcat have (moguls, groomed); hardpack is what is left.
        /// </summary>
        public SnowCondition Condition(double thinBelowCm, SnowSettings s) =>
            DepthCm < thinBelowCm ? SnowCondition.ThinCover
            : Wet >= s.SlushWet ? SnowCondition.Slush
            : LooseCm >= s.PowderCm ? SnowCondition.Powder
            : Ice >= s.IcyIce ? SnowCondition.Icy
            : Bumps >= s.MogulBumps ? SnowCondition.Moguls
            : Corduroy >= s.GroomedCorduroy ? SnowCondition.Groomed
            : SnowCondition.Hardpack;

        /// <summary>A share of the loose snow becomes settled snow of the same weight.</summary>
        void Settle(double share, SnowSettings s)
        {
            double settles = LooseCm * share;
            LooseCm -= settles;
            NaturalCm -= settles * (1.0 - s.LooseMmPerCm / s.SettledMmPerCm);
        }

        /// <summary>The fresh snow on top goes first, the dense machine-made snow last and slower.</summary>
        double Melt(double mm, SnowSettings s)
        {
            double natural = TakeNatural(mm, s);
            double made = Math.Min(MadeCm * s.MadeMmPerCm, (mm - natural) * s.MadeMeltShare);
            MadeCm = Math.Max(0.0, MadeCm - made / s.MadeMmPerCm);
            return natural + made;
        }

        double TakeNatural(double mm, SnowSettings s)
        {
            double loose = Math.Min(mm, LooseCm * s.LooseMmPerCm);
            LooseCm = Math.Max(0.0, LooseCm - loose / s.LooseMmPerCm);
            NaturalCm -= loose / s.LooseMmPerCm;
            double settled = Math.Min(mm - loose, Math.Max(0.0, NaturalCm - LooseCm) * s.SettledMmPerCm);
            NaturalCm = Math.Max(LooseCm, NaturalCm - settled / s.SettledMmPerCm);
            return loose + settled;
        }

        /// <summary>Takes some depth off, natural and made snow alike.</summary>
        double Remove(double centimeters, SnowSettings s)
        {
            double before = WaterMm(s), depth = DepthCm, left = Math.Max(0.0, 1.0 - centimeters / depth);
            NaturalCm *= left;
            LooseCm *= left;
            MadeCm *= left;
            return before - WaterMm(s);
        }
    }
}
