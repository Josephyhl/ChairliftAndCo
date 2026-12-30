using System;
using ChairliftCo.Core.Randomness;
using ChairliftCo.Core.Spatial;

namespace ChairliftCo.Core.Guests
{
    /// <summary>Limits and ranges for guests' S-turns (Step 5.4).</summary>
    public sealed class GuestTurnSettings
    {
        /// <summary>Kept clear between a guest's line and the trail edge (skis, poles and a little room).</summary>
        public double EdgeMarginMeters { get; set; } = 1.2;

        /// <summary>Main turn wavelength range (one left and one right turn), for an intermediate skier.</summary>
        public double MinWavelengthMeters { get; set; } = 24.0;
        public double MaxWavelengthMeters { get; set; } = 56.0;

        /// <summary>Tightest radius the swing alone may ask for; narrows the swing on short wavelengths.</summary>
        public double MinRadiusMeters { get; set; } = 9.0;

        /// <summary>Share of the free half-width a guest swings across.</summary>
        public double MinWidthUse { get; set; } = 0.35;
        public double MaxWidthUse { get; set; } = 0.95;

        /// <summary>Largest share of the width left beside the swing that a guest's preferred lane may take (spreads guests across wide trails).</summary>
        public double MaxLaneUse { get; set; } = 0.85;

        /// <summary>Largest share of a slow drift (a second, 2.5–4× longer wave) mixed into the main turns.</summary>
        public double MaxDrift { get; set; } = 0.35;

        /// <summary>Shortest distance over which turns grow from the trail's start and fade before its end (back to the middle); at least ¾ of the guest's wavelength.</summary>
        public double EaseMeters { get; set; } = 15.0;

        internal void Validate()
        {
            if (!(EdgeMarginMeters >= 0.0)) throw new ArgumentOutOfRangeException(nameof(EdgeMarginMeters), EdgeMarginMeters, "Must not be negative.");
            if (!(MinWavelengthMeters > 0.0 && MaxWavelengthMeters >= MinWavelengthMeters)) throw new ArgumentOutOfRangeException(nameof(MinWavelengthMeters), MinWavelengthMeters, "Need 0 < min ≤ max.");
            if (!(MinRadiusMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(MinRadiusMeters), MinRadiusMeters, "Must be positive.");
            if (!(MinWidthUse >= 0.0 && MaxWidthUse <= 1.0 && MinWidthUse <= MaxWidthUse)) throw new ArgumentOutOfRangeException(nameof(MinWidthUse), MinWidthUse, "Need 0 ≤ min ≤ max ≤ 1.");
            if (!(MaxLaneUse >= 0.0 && MaxLaneUse <= 1.0)) throw new ArgumentOutOfRangeException(nameof(MaxLaneUse), MaxLaneUse, "Must be in [0, 1].");
            if (!(MaxDrift >= 0.0 && MaxDrift < 1.0)) throw new ArgumentOutOfRangeException(nameof(MaxDrift), MaxDrift, "Must be in [0, 1).");
            if (!(EaseMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(EaseMeters), EaseMeters, "Must be positive.");
        }
    }

    /// <summary>
    /// A guest's S-turns down a run (Step 5.4): a sideways offset from the trail's centerline (positive to the
    /// right of travel) as a function of distance along it,
    /// offset(s) = e(s) · (c + A · ((1 − w) sin(k₁ s + φ₁) + w sin(k₂ s + φ₂))),
    /// a preferred lane c plus a main turn and a slow drift, eased in from the top and out to the middle at
    /// the bottom (e). Because the bracket never exceeds 1, the guest stays within |c| + A of the centerline,
    /// and |c| + A never exceeds half the trail width minus <see cref="GuestTurnSettings.EdgeMarginMeters"/>,
    /// so turns stay inside even the narrowest trail. A is also limited so the swing never asks for a radius under
    /// <see cref="GuestTurnSettings.MinRadiusMeters"/>. Patterns differ per guest (seeded), and by skill:
    /// beginners make longer, wider traverses, experts shorter turns.
    /// </summary>
    public sealed class GuestTurns
    {
        /// <summary>Straight down the centerline.</summary>
        public static readonly GuestTurns None = new GuestTurns(0.0, 1.0, 0.0, 1.0, 0.0, 0.0, 1.0);

        readonly double _k1, _phase1, _k2, _phase2, _mainWeight;
        readonly bool _straight;

        public GuestTurns(double amplitudeMeters, double wavelengthMeters, double phase, double driftWavelengthMeters, double driftPhase, double driftWeight, double easeMeters, double laneMeters = 0.0)
        {
            if (double.IsNaN(laneMeters) || double.IsInfinity(laneMeters)) throw new ArgumentOutOfRangeException(nameof(laneMeters), laneMeters, "Must be finite.");
            LaneMeters = laneMeters;
            if (!(amplitudeMeters >= 0.0) || double.IsInfinity(amplitudeMeters)) throw new ArgumentOutOfRangeException(nameof(amplitudeMeters), amplitudeMeters, "Must be finite and not negative.");
            if (!(wavelengthMeters > 0.0) || !(driftWavelengthMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(wavelengthMeters), wavelengthMeters, "Wavelengths must be positive.");
            if (!(driftWeight >= 0.0 && driftWeight < 1.0)) throw new ArgumentOutOfRangeException(nameof(driftWeight), driftWeight, "Must be in [0, 1).");
            if (!(easeMeters > 0.0)) throw new ArgumentOutOfRangeException(nameof(easeMeters), easeMeters, "Must be positive.");
            AmplitudeMeters = amplitudeMeters;
            WavelengthMeters = wavelengthMeters;
            DriftWavelengthMeters = driftWavelengthMeters;
            DriftWeight = driftWeight;
            EaseMeters = easeMeters;
            _k1 = 2.0 * Math.PI / wavelengthMeters;
            _k2 = 2.0 * Math.PI / driftWavelengthMeters;
            _phase1 = phase;
            _phase2 = driftPhase;
            _mainWeight = 1.0 - driftWeight;
            _straight = amplitudeMeters == 0.0 && laneMeters == 0.0;
        }

        public double AmplitudeMeters { get; }

        /// <summary>The guest's preferred lane: where its turns are centered, right of the centerline if positive.</summary>
        public double LaneMeters { get; }

        /// <summary>Farthest the guest gets from the centerline: |lane| + amplitude.</summary>
        public double ReachMeters => Math.Abs(LaneMeters) + AmplitudeMeters;
        public double WavelengthMeters { get; }
        public double DriftWavelengthMeters { get; }
        public double DriftWeight { get; }
        public double EaseMeters { get; }

        static readonly GuestTurnSettings Usual = new GuestTurnSettings(); // every guest asks every tick

        /// <summary>Largest swing allowed on a trail of <paramref name="widthMeters"/>: half the width less the margin.</summary>
        public static double MaxOffsetMeters(double widthMeters, GuestTurnSettings settings = null)
        {
            return Math.Max(0.0, 0.5 * widthMeters - (settings ?? Usual).EdgeMarginMeters);
        }

        /// <summary>Wavelength factor by skill: beginners traverse longer, experts turn shorter.</summary>
        public static double SkillWavelengthFactor(GuestSkill skill) => skill switch
        {
            GuestSkill.Beginner => 1.3,
            GuestSkill.Intermediate => 1.0,
            GuestSkill.Advanced => 0.85,
            _ => 0.72,
        };

        /// <summary>The turn pattern of guest <paramref name="guestId"/> on a trail of <paramref name="widthMeters"/>, from the seed.</summary>
        public static GuestTurns For(int seed, int guestId, GuestSkill skill, double widthMeters, GuestTurnSettings settings = null)
        {
            settings ??= new GuestTurnSettings();
            settings.Validate();
            if (!(widthMeters >= 0.0) || double.IsInfinity(widthMeters)) throw new ArgumentOutOfRangeException(nameof(widthMeters), widthMeters, "Must be finite and not negative.");
            var random = DeterministicRandom.ForItem(seed, RandomStreams.GuestTurns, (ulong)guestId);
            // Always draw the same values in the same order, whatever the width.
            double wavelength = random.Range(settings.MinWavelengthMeters, settings.MaxWavelengthMeters) * SkillWavelengthFactor(skill);
            double use = random.Range(settings.MinWidthUse, settings.MaxWidthUse);
            double phase = random.Range(0.0, 2.0 * Math.PI);
            double drift = random.Range(0.0, settings.MaxDrift);
            double driftWavelength = wavelength * random.Range(2.5, 4.0);
            double driftPhase = random.Range(0.0, 2.0 * Math.PI);
            double lanePick = random.Range(-1.0, 1.0);

            double free = MaxOffsetMeters(widthMeters, settings);
            double amplitude = use * free;
            // Peak curvature of the swing ≤ A ((1 − w) k₁² + w k₂²); keep it within 1 / MinRadius.
            double k1 = 2.0 * Math.PI / wavelength, k2 = 2.0 * Math.PI / driftWavelength;
            double bend = (1.0 - drift) * k1 * k1 + drift * k2 * k2;
            amplitude = Math.Min(amplitude, 1.0 / (settings.MinRadiusMeters * bend));
            double lane = lanePick * settings.MaxLaneUse * (free - amplitude);
            // Ease over at least three quarters of a turn, and long enough that moving out to the lane adds at
            // most a quarter of the allowed bend (smootherstep: |e''| ≤ 5.78 / E², so lane · 5.78 / E² ≤ 1 / (4 R)).
            double ease = Math.Max(settings.EaseMeters, Math.Max(0.75 * wavelength, Math.Sqrt(23.1 * Math.Abs(lane) * settings.MinRadiusMeters)));
            return new GuestTurns(amplitude, wavelength, phase, driftWavelength, driftPhase, drift, ease, lane);
        }

        /// <summary>Sideways offset (m, positive right of travel) at <paramref name="s"/> along a route of <paramref name="lengthMeters"/>.</summary>
        public double OffsetAt(double s, double lengthMeters)
        {
            if (_straight) return 0.0;
            return Ease(s, lengthMeters) * (LaneMeters + AmplitudeMeters * Wave(s));
        }

        /// <summary>d offset / ds: how fast the guest moves sideways per meter along the route.</summary>
        public double SlopeAt(double s, double lengthMeters)
        {
            if (AmplitudeMeters == 0.0 && LaneMeters == 0.0) return 0.0;
            double e = Ease(s, lengthMeters, out double de);
            double f = Wave(s, out double df);
            return de * (LaneMeters + AmplitudeMeters * f) + e * AmplitudeMeters * df;
        }

        /// <summary>
        /// Ground distance per meter of centerline at <paramref name="s"/>: longer where the guest crosses the
        /// trail, and on the outside of the trail's bends (shorter on the inside). Measured on the guest's own
        /// line over ± 0.5 m; exactly 1 without turns.
        /// </summary>
        public double StretchOn(GuestRoute route, double s)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            return StretchOn(route, s, ref route.Near);
        }

        internal double StretchOn(GuestRoute route, double s, ref int near)
        {
            if (_straight) return 1.0;
            const double half = 0.5;
            double from = Math.Max(0.0, s - half), to = Math.Min(route.LengthMeters, s + half);
            if (to - from < half) { from = Math.Max(0.0, to - 2.0 * half); to = Math.Min(route.LengthMeters, from + 2.0 * half); }
            if (to - from <= 1e-9) return 1.0;
            Along(route, from, ref near, out double ae, out double an);
            Along(route, to, ref near, out double be, out double bn);
            double ground = Math.Sqrt((be - ae) * (be - ae) + (bn - an) * (bn - an));
            return Math.Max(0.05, ground / (to - from));
        }

        /// <summary>Where the guest is at <paramref name="s"/> along <paramref name="route"/>.</summary>
        public MapPoint PointOn(GuestRoute route, double s)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            Along(route, s, ref route.Near, out double east, out double north);
            return new MapPoint(east, north);
        }

        void Along(GuestRoute route, double s, ref int near, out double east, out double north)
        {
            route.Along(s, ref near, out east, out north);
            double offset = OffsetAt(s, route.LengthMeters);
            if (offset == 0.0) return;
            route.SmoothDirection(s, ref near, out double de, out double dn);
            east += dn * offset; // right of travel = (dn, −de)
            north -= de * offset;
        }

        /// <summary>
        /// The guest's position with an extra sideways <paramref name="shiftMeters"/> (Step 5.6: stepping aside to
        /// pass; positive to the right of travel), the total offset kept within <see cref="MaxOffsetMeters"/> of the route's width.
        /// </summary>
        public MapPoint PointOn(GuestRoute route, double s, double shiftMeters)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            Along(route, s, shiftMeters, ref route.Near, out double east, out double north);
            return new MapPoint(east, north);
        }

        internal void Along(GuestRoute route, double s, double shiftMeters, ref int near, out double east, out double north)
        {
            if (shiftMeters == 0.0)
            {
                Along(route, s, ref near, out east, out north);
                return;
            }

            route.Along(s, ref near, out east, out north);
            double free = MaxOffsetMeters(route.WidthMeters);
            double offset = Math.Max(-free, Math.Min(free, OffsetAt(s, route.LengthMeters) + shiftMeters));
            if (offset == 0.0) return;
            route.SmoothDirection(s, ref near, out double de, out double dn);
            east += dn * offset;
            north -= de * offset;
        }

        /// <summary>Heading of the guest's own line (degrees clockwise from north) at <paramref name="s"/>.</summary>
        public double HeadingOn(GuestRoute route, double s, double halfWindowMeters = 1.0)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            return HeadingOn(route, s, halfWindowMeters, ref route.Near);
        }

        internal double HeadingOn(GuestRoute route, double s, double halfWindowMeters, ref int near)
        {
            double from = Math.Max(0.0, s - halfWindowMeters), to = Math.Min(route.LengthMeters, s + halfWindowMeters);
            if (to - from < 1e-6)
            {
                from = Math.Max(0.0, to - 2.0 * halfWindowMeters);
                to = Math.Min(route.LengthMeters, from + 2.0 * halfWindowMeters);
            }

            Along(route, from, ref near, out double ae, out double an);
            Along(route, to, ref near, out double be, out double bn);
            double h = Math.Atan2(be - ae, bn - an) * 180.0 / Math.PI;
            return h < 0.0 ? h + 360.0 : h;
        }

        /// <summary>Signed radius of the guest's own line at <paramref name="s"/> (positive turning right), from three points ± <paramref name="halfWindowMeters"/>.</summary>
        public double TurnRadiusOn(GuestRoute route, double s, double halfWindowMeters = 2.0)
        {
            double from = Math.Max(0.0, s - halfWindowMeters), to = Math.Min(route.LengthMeters, s + halfWindowMeters);
            if (to - from <= 1e-9) return double.PositiveInfinity;
            var a = PointOn(route, from);
            var m = PointOn(route, 0.5 * (from + to));
            var b = PointOn(route, to);
            // Circumradius with sign: cross > 0 when a→m→b turns clockwise (right) seen from above.
            double ax = m.East - a.East, ay = m.North - a.North, bx = b.East - m.East, by = b.North - m.North;
            double cross = ay * bx - ax * by;
            double ab = Math.Sqrt(ax * ax + ay * ay), bc = Math.Sqrt(bx * bx + by * by);
            double cx = b.East - a.East, cy = b.North - a.North, ca = Math.Sqrt(cx * cx + cy * cy);
            if (Math.Abs(cross) < 1e-12) return double.PositiveInfinity;
            return ab * bc * ca / (2.0 * cross);
        }

        double Wave(double s) => _mainWeight * Math.Sin(_k1 * s + _phase1) + DriftWeight * Math.Sin(_k2 * s + _phase2);

        double Wave(double s, out double derivative)
        {
            double w = DriftWeight;
            derivative = (1.0 - w) * _k1 * Math.Cos(_k1 * s + _phase1) + w * _k2 * Math.Cos(_k2 * s + _phase2);
            return (1.0 - w) * Math.Sin(_k1 * s + _phase1) + w * Math.Sin(_k2 * s + _phase2);
        }

        /// <summary>smootherstep(0, E, s) · smootherstep(0, E, L − s) and its derivative (smooth to the second derivative, so no kink in curvature).</summary>
        double Ease(double s, double length, out double derivative)
        {
            double a = Smooth(s / EaseMeters, out double da);
            double b = Smooth((length - s) / EaseMeters, out double db);
            derivative = (da * b - a * db) / EaseMeters;
            return a * b;
        }

        double Ease(double s, double length) => Smooth(s / EaseMeters) * Smooth((length - s) / EaseMeters);

        static double Smooth(double x) => x <= 0.0 ? 0.0 : x >= 1.0 ? 1.0 : x * x * x * (10.0 + x * (6.0 * x - 15.0));

        static double Smooth(double x, out double derivative)
        {
            if (x <= 0.0) { derivative = 0.0; return 0.0; }
            if (x >= 1.0) { derivative = 0.0; return 1.0; }
            derivative = 30.0 * x * x * (1.0 - x) * (1.0 - x);
            return x * x * x * (10.0 + x * (6.0 * x - 15.0));
        }
    }
}
