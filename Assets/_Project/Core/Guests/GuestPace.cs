using System;
using ChairliftCo.Core.Randomness;

namespace ChairliftCo.Core.Guests
{
    /// <summary>The speed range of one skill level: slowest and fastest speed, and the pitch at which the fastest is reached.</summary>
    public readonly struct SkillSpeedLimits
    {
        public SkillSpeedLimits(double minMetersPerSecond, double maxMetersPerSecond, double fullSpeedPitchDegrees)
        {
            MinMetersPerSecond = minMetersPerSecond;
            MaxMetersPerSecond = maxMetersPerSecond;
            FullSpeedPitchDegrees = fullSpeedPitchDegrees;
        }

        /// <summary>Slowest speed: skating or gliding on the flat and uphill, never stopping on a run.</summary>
        public double MinMetersPerSecond { get; }

        /// <summary>Fastest speed any guest of this skill skis; steeper ground does not make it faster (it is held by turning and braking).</summary>
        public double MaxMetersPerSecond { get; }

        /// <summary>Pitch at which the guest reaches its fastest speed.</summary>
        public double FullSpeedPitchDegrees { get; }
    }

    /// <summary>Tuning for <see cref="GuestPace"/> (Step 5.5).</summary>
    public sealed class GuestSpeedSettings
    {
        /// <summary>Speed limits by skill (index = <see cref="GuestSkill"/>): about 5–23 km/h for beginners up to 11–58 km/h for experts.</summary>
        public SkillSpeedLimits[] Limits { get; set; } =
        {
            new SkillSpeedLimits(1.5, 6.5, 12.0),  // Beginner
            new SkillSpeedLimits(2.0, 10.0, 18.0), // Intermediate
            new SkillSpeedLimits(2.5, 13.0, 24.0), // Advanced
            new SkillSpeedLimits(3.0, 16.0, 30.0), // Expert
        };

        /// <summary>At or below this pitch (and uphill) guests go at their slowest speed.</summary>
        public double FlatPitchDegrees { get; set; } = 2.0;

        /// <summary>
        /// Shape of the rise from slowest to fastest: speed share = (pitch share)^this. Below 1 guests pick up
        /// speed quickly on gentle ground and gain less as it steepens (0.5: square root, like a speed held by drag).
        /// </summary>
        public double PitchResponse { get; set; } = 0.5;

        /// <summary>The slowest guest of a skill tops out at this share of the skill's fastest speed; the quickest at all of it.</summary>
        public double SlowestPaceShare { get; set; } = 0.8;

        /// <summary>How quickly a guest speeds up toward its target speed (m/s²; gravity on a 10° slope gives ~1.7).</summary>
        public double AccelerationMetersPerSecondSquared { get; set; } = 1.2;

        /// <summary>How quickly a guest slows down toward its target speed (m/s²): braking is quicker than gaining speed.</summary>
        public double BrakingMetersPerSecondSquared { get; set; } = 2.5;

        /// <summary>Horizontal distance the pitch is measured over (see <see cref="GuestRoute.PitchAt"/>).</summary>
        public double PitchWindowMeters { get; set; } = 10.0;

        public SkillSpeedLimits For(GuestSkill skill) => Limits[(int)skill];

        public void Validate()
        {
            if (Limits == null || Limits.Length != 4) throw new ArgumentException("Need speed limits for the four skills.");
            foreach (var l in Limits)
            {
                if (!(l.MinMetersPerSecond > 0.0) || !(l.MaxMetersPerSecond > l.MinMetersPerSecond) || double.IsInfinity(l.MaxMetersPerSecond))
                    throw new ArgumentException("Each skill needs 0 < min < max speed.");
                if (!(l.FullSpeedPitchDegrees > FlatPitchDegrees) || l.FullSpeedPitchDegrees >= 90.0)
                    throw new ArgumentException("Full-speed pitch must lie between the flat pitch and 90°.");
            }

            if (double.IsNaN(FlatPitchDegrees) || FlatPitchDegrees < 0.0) throw new ArgumentException("Flat pitch must not be negative.");
            if (!(PitchResponse > 0.0) || PitchResponse > 4.0) throw new ArgumentException("Pitch response must be in (0, 4].");
            if (!(SlowestPaceShare > 0.0) || SlowestPaceShare > 1.0) throw new ArgumentException("Slowest pace share must be in (0, 1].");
            if (!(AccelerationMetersPerSecondSquared > 0.0) || double.IsInfinity(AccelerationMetersPerSecondSquared)) throw new ArgumentException("Acceleration must be positive.");
            if (!(BrakingMetersPerSecondSquared > 0.0) || double.IsInfinity(BrakingMetersPerSecondSquared)) throw new ArgumentException("Braking must be positive.");
            if (!(PitchWindowMeters > 0.0) || double.IsInfinity(PitchWindowMeters)) throw new ArgumentException("Pitch window must be positive.");
        }
    }

    /// <summary>
    /// How fast one guest skis (Step 5.5). The target speed rises with the pitch of the guest's own line (as
    /// the square root of the pitch share by default: quick on gentle ground, leveling off as it steepens),
    /// from its slowest speed at the flat pitch to its fastest at the skill's full-speed pitch, and is
    /// clamped to [min, max] everywhere: uphill and flat ground give the minimum (guests skate on), steeper
    /// ground never exceeds the maximum (guests turn and brake). Each guest's maximum is its own, seeded
    /// share of the skill's maximum (<see cref="RandomStreams.GuestSpeed"/>), so guests of one skill differ
    /// but never leave the skill's limits. The actual speed approaches the target at limited acceleration and
    /// braking, so it changes smoothly. Turning lowers the pitch of a guest's line (it crosses the slope), so a
    /// guest who swings wide goes slower on the same run.
    /// </summary>
    public sealed class GuestPace
    {
        GuestPace(GuestSkill skill, double min, double max, double fullPitch, GuestSpeedSettings settings)
        {
            Skill = skill;
            MinMetersPerSecond = min;
            MaxMetersPerSecond = max;
            FullSpeedPitchDegrees = fullPitch;
            FlatPitchDegrees = settings.FlatPitchDegrees;
            PitchResponse = settings.PitchResponse;
            AccelerationMetersPerSecondSquared = settings.AccelerationMetersPerSecondSquared;
            BrakingMetersPerSecondSquared = settings.BrakingMetersPerSecondSquared;
            PitchWindowMeters = settings.PitchWindowMeters;
        }

        public GuestSkill Skill { get; }

        /// <summary>This guest's slowest speed (the skill's minimum).</summary>
        public double MinMetersPerSecond { get; }

        /// <summary>This guest's fastest speed: between the slowest pace share and all of the skill's maximum.</summary>
        public double MaxMetersPerSecond { get; }

        public double FullSpeedPitchDegrees { get; }
        public double FlatPitchDegrees { get; }
        public double PitchResponse { get; }
        public double AccelerationMetersPerSecondSquared { get; }
        public double BrakingMetersPerSecondSquared { get; }
        public double PitchWindowMeters { get; }

        /// <summary>The pace of guest <paramref name="guestId"/> of <paramref name="skill"/>, from the seed.</summary>
        public static GuestPace For(int seed, int guestId, GuestSkill skill, GuestSpeedSettings settings = null)
        {
            settings ??= new GuestSpeedSettings();
            settings.Validate();
            var limits = settings.For(skill);
            var random = DeterministicRandom.ForItem(seed, RandomStreams.GuestSpeed, (ulong)guestId);
            double share = random.Range(settings.SlowestPaceShare, 1.0);
            double max = Math.Max(limits.MinMetersPerSecond, limits.MaxMetersPerSecond * share);
            return new GuestPace(skill, limits.MinMetersPerSecond, max, limits.FullSpeedPitchDegrees, settings);
        }

        /// <summary>Target speed on a line pitched <paramref name="linePitchDegrees"/> (positive downhill), within [min, max].</summary>
        public double TargetSpeed(double linePitchDegrees)
        {
            if (double.IsNaN(linePitchDegrees)) return MinMetersPerSecond;
            double x = (linePitchDegrees - FlatPitchDegrees) / (FullSpeedPitchDegrees - FlatPitchDegrees);
            if (!(x > 0.0)) return MinMetersPerSecond;
            if (x >= 1.0) return MaxMetersPerSecond;
            return MinMetersPerSecond + (MaxMetersPerSecond - MinMetersPerSecond) * Math.Pow(x, PitchResponse);
        }

        /// <summary>
        /// Pitch of the guest's own line at <paramref name="distanceMeters"/> along <paramref name="route"/>: the
        /// route's pitch, flattened by how much longer the line is than the centerline there (its turns' stretch).
        /// </summary>
        public double LinePitchDegrees(GuestRoute route, GuestTurns turns, double distanceMeters)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            return LinePitchDegrees(route, distanceMeters, (turns ?? GuestTurns.None).StretchOn(route, distanceMeters), ref route.Near);
        }

        /// <summary>The same, for a line whose <paramref name="stretch"/> there is already known.</summary>
        double LinePitchDegrees(GuestRoute route, double distanceMeters, double stretch, ref int near)
        {
            double pitch = route.PitchAt(distanceMeters, PitchWindowMeters, ref near);
            if (stretch <= 1.0) return pitch;
            return Math.Atan(Math.Tan(pitch * Math.PI / 180.0) / stretch) * 180.0 / Math.PI;
        }

        /// <summary>Target speed at <paramref name="distanceMeters"/> along <paramref name="route"/> on the guest's line.</summary>
        public double TargetSpeedOn(GuestRoute route, GuestTurns turns, double distanceMeters) =>
            TargetSpeed(LinePitchDegrees(route, turns, distanceMeters));

        /// <summary>The same, for a line whose <paramref name="stretch"/> (<see cref="GuestTurns.StretchOn"/>) there is already known.</summary>
        internal double TargetSpeedOn(GuestRoute route, double distanceMeters, double stretch, ref int near) =>
            TargetSpeed(LinePitchDegrees(route, distanceMeters, stretch, ref near));

        /// <summary>The speed after <paramref name="seconds"/> going from <paramref name="current"/> toward <paramref name="target"/> at limited acceleration or braking, within [min, max].</summary>
        public double Approach(double current, double target, double seconds)
        {
            double v = Clamp(current);
            target = Clamp(target);
            if (target > v) v = Math.Min(target, v + AccelerationMetersPerSecondSquared * seconds);
            else v = Math.Max(target, v - BrakingMetersPerSecondSquared * seconds);
            return v;
        }

        /// <summary><paramref name="speed"/> held within this guest's [min, max].</summary>
        public double Clamp(double speed)
        {
            if (double.IsNaN(speed)) return MinMetersPerSecond;
            return speed < MinMetersPerSecond ? MinMetersPerSecond : speed > MaxMetersPerSecond ? MaxMetersPerSecond : speed;
        }
    }
}
