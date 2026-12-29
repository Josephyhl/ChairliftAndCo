using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Lifts
{
    /// <summary>What the wind lets a lift do (Step 9.8).</summary>
    public enum LiftWindState
    {
        Normal,

        /// <summary>The rope runs slower, so fewer riders get up.</summary>
        Reduced,

        /// <summary>Nobody new boards; whoever is aboard is brought up.</summary>
        Hold,
    }

    /// <summary>The gusts from which a lift model runs slower and from which it takes nobody, km/h.</summary>
    public readonly struct LiftWindLimits
    {
        public LiftWindLimits(double reducedKmh, double holdKmh)
        {
            if (!(reducedKmh > 0.0) || !(holdKmh >= reducedKmh) || double.IsInfinity(holdKmh)) throw new ArgumentException("A lift slows down before it takes nobody, both above 0.");
            ReducedKmh = reducedKmh;
            HoldKmh = holdKmh;
        }

        public double ReducedKmh { get; }
        public double HoldKmh { get; }

        public LiftWindState At(double gustKmh) => gustKmh >= HoldKmh ? LiftWindState.Hold : gustKmh >= ReducedKmh ? LiftWindState.Reduced : LiftWindState.Normal;
    }

    /// <summary>
    /// How lifts run in the wind (Step 9.8, D104): by the model alone, the same wind for all. Gameplay figures of the owner's, not
    /// safety standards. Models that do not exist yet have theirs ready.
    /// </summary>
    public sealed class LiftWindSettings
    {
        /// <summary>By <see cref="LiftPreset.Id"/>.</summary>
        public Dictionary<string, LiftWindLimits> Limits { get; set; } = new Dictionary<string, LiftWindLimits>
        {
            ["magic-carpet"] = new LiftWindLimits(70.0, 90.0),
            ["t-bar"] = new LiftWindLimits(65.0, 85.0),
            ["double"] = new LiftWindLimits(45.0, 65.0),
            ["triple"] = new LiftWindLimits(45.0, 65.0),
            ["fixed-quad"] = new LiftWindLimits(50.0, 70.0),
            ["express-quad"] = new LiftWindLimits(55.0, 75.0),
            ["express-six"] = new LiftWindLimits(60.0, 80.0),
            ["express-eight"] = new LiftWindLimits(60.0, 80.0),
            ["gondola"] = new LiftWindLimits(50.0, 70.0),
            ["3s-gondola"] = new LiftWindLimits(80.0, 100.0),
        };

        /// <summary>For a model without limits of its own.</summary>
        public LiftWindLimits Other { get; set; } = new LiftWindLimits(45.0, 65.0);

        /// <summary>Rope speed when reduced, against the usual. Chairs come as much later, so the riders an hour go down by the same.</summary>
        public double ReducedSpeed { get; set; } = 0.6;

        /// <summary>How long the gusts have to stay below a limit before a lift goes back to more.</summary>
        public double RecoveryMinutes { get; set; } = 20.0;

        public void Validate()
        {
            if (Limits == null) throw new ArgumentException("The lifts need their wind limits.");
            foreach (var pair in Limits)
                if (!(pair.Value.ReducedKmh > 0.0)) throw new ArgumentException("The limits of " + pair.Key + " are missing.");
            if (!(Other.ReducedKmh > 0.0)) throw new ArgumentException("The limits of other models are missing.");
            if (!(ReducedSpeed > 0.0 && ReducedSpeed <= 1.0)) throw new ArgumentException("The reduced speed is in (0, 1].");
            if (!(RecoveryMinutes >= 0.0) || double.IsInfinity(RecoveryMinutes)) throw new ArgumentException("The recovery must be finite and not negative.");
        }

        public LiftWindLimits Of(LiftPreset preset) => preset != null && Limits.TryGetValue(preset.Id, out var limits) ? limits : Other;
    }

    /// <summary>What a day's gusts make of one lift, worked out ahead: for planning and for the forecast. The lift itself follows the same rules as they come.</summary>
    public readonly struct LiftWindDay
    {
        LiftWindDay(LiftWindState worst, double from, double to, double heldSeconds, double slowSeconds)
        {
            Worst = worst;
            FromSeconds = from;
            ToSeconds = to;
            HeldSeconds = heldSeconds;
            SlowSeconds = slowSeconds;
        }

        public LiftWindState Worst { get; }

        /// <summary>When it first runs at its worst, and until when, seconds after opening.</summary>
        public double FromSeconds { get; }

        public double ToSeconds { get; }
        public double HeldSeconds { get; }
        public double SlowSeconds { get; }

        /// <summary>Nobody rides all day.</summary>
        public bool AllDay(double daySeconds) => HeldSeconds >= daySeconds - 1.0;

        /// <param name="gustAt">The gusts by seconds after opening, km/h.</param>
        public static LiftWindDay Of(LiftWindSettings settings, LiftPreset preset, Func<double, double> gustAt, double daySeconds, double stepSeconds = 60.0)
        {
            var limits = settings.Of(preset);
            var watch = new LiftWindWatch();
            var worst = LiftWindState.Normal;
            double from = 0.0, to = 0.0, held = 0.0, slow = 0.0;
            for (double t = 0.0; t < daySeconds; t += stepSeconds)
            {
                var state = watch.Next(limits.At(gustAt(t)), t, 60.0 * settings.RecoveryMinutes);
                if (state > worst)
                {
                    worst = state;
                    from = t;
                }

                if (state == LiftWindState.Normal) continue;
                double end = Math.Min(daySeconds, t + stepSeconds);
                if (state == worst) to = end;
                if (state == LiftWindState.Hold) held += end - t;
                else slow += end - t;
            }

            return new LiftWindDay(worst, from, to, held, slow);
        }
    }

    /// <summary>Follows the wind at one lift: worse at once, better only after the gusts have stayed down for a while.</summary>
    public sealed partial class LiftWindWatch
    {
        double _calmFrom = double.NaN;

        public LiftWindState State { get; private set; }

        public void Clear()
        {
            State = LiftWindState.Normal;
            _calmFrom = double.NaN;
        }

        /// <param name="due">What the gusts of this moment allow.</param>
        public LiftWindState Next(LiftWindState due, double seconds, double recoverySeconds)
        {
            if (due >= State)
            {
                State = due;
                _calmFrom = double.NaN;
                return State;
            }

            if (double.IsNaN(_calmFrom)) _calmFrom = seconds;
            if (seconds - _calmFrom < recoverySeconds) return State;
            State = due;
            _calmFrom = double.NaN;
            return State;
        }
    }
}
