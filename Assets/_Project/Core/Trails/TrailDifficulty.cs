using System;
using System.Globalization;

namespace ChairliftCo.Core.Trails
{
    /// <summary>Trail difficulty, easiest first (design: green circle, blue square, black diamond, double diamond).</summary>
    public enum DifficultyLevel
    {
        Green,
        Blue,
        Black,
        DoubleBlack,
    }

    /// <summary>What decided a rating.</summary>
    public enum DifficultyFactor
    {
        /// <summary>The steepest sustained pitch fell in the level's band.</summary>
        Pitch,

        /// <summary>The corridor is narrow, raising the pitch rating by one level.</summary>
        NarrowCorridor,
    }

    /// <summary>Adjustable rules of <see cref="TrailDifficulty"/>. Values are the design's provisional bands.</summary>
    public sealed class DifficultySettings
    {
        /// <summary>Steepest sustained pitch (degrees) from which a run is blue; below is green.</summary>
        public double BlueFromDegrees { get; set; } = 10.0;

        /// <summary>From here a run is black.</summary>
        public double BlackFromDegrees { get; set; } = 20.0;

        /// <summary>From here a run is double black.</summary>
        public double DoubleBlackFromDegrees { get; set; } = 30.0;

        /// <summary>
        /// A corridor narrower than this, meters, raises a blue or harder rating by one level (less room to
        /// turn and to pass); a narrow green stays green (a cat track). Proposed: 12 m.
        /// </summary>
        public double NarrowWidthMeters { get; set; } = 12.0;

        public void Validate()
        {
            if (!(BlueFromDegrees > 0.0 && BlueFromDegrees < BlackFromDegrees && BlackFromDegrees < DoubleBlackFromDegrees && DoubleBlackFromDegrees < 90.0))
                throw new ArgumentOutOfRangeException(nameof(BlueFromDegrees), "Bands must rise: 0 < blue < black < double black < 90°.");
            if (!(NarrowWidthMeters >= 0.0 && NarrowWidthMeters <= 100.0))
                throw new ArgumentOutOfRangeException(nameof(NarrowWidthMeters), NarrowWidthMeters, "Must be 0–100 m.");
        }
    }

    /// <summary>A trail's difficulty, the level its pitch alone gives, and what decided it.</summary>
    public readonly struct DifficultyRating
    {
        public DifficultyRating(DifficultyLevel level, DifficultyLevel pitchLevel, DifficultyFactor factor, double pitchDegrees, double windowMeters, double widthMeters, double bandFromDegrees, double bandToDegrees, double narrowWidthMeters)
        {
            Level = level;
            PitchLevel = pitchLevel;
            Factor = factor;
            PitchDegrees = pitchDegrees;
            WindowMeters = windowMeters;
            WidthMeters = widthMeters;
            BandFromDegrees = bandFromDegrees;
            BandToDegrees = bandToDegrees;
            NarrowWidthMeters = narrowWidthMeters;
        }

        public DifficultyLevel Level { get; }

        /// <summary>The level of the steepest sustained pitch alone.</summary>
        public DifficultyLevel PitchLevel { get; }

        public DifficultyFactor Factor { get; }

        /// <summary>Steepest sustained pitch used (descent, ≥ 0).</summary>
        public double PitchDegrees { get; }

        public double WindowMeters { get; }
        public double WidthMeters { get; }

        /// <summary>The pitch level's band, degrees (upper is +∞ for double black).</summary>
        public double BandFromDegrees { get; }
        public double BandToDegrees { get; }

        public double NarrowWidthMeters { get; }

        public string Name => TrailDifficulty.Name(Level);
        public string Symbol => TrailDifficulty.Symbol(Level);

        /// <summary>The deciding factor in words, e.g. "steepest 25.3° over 30 m (black: 20–30°)".</summary>
        public string DecidingFactor()
        {
            string pitch = string.Format(CultureInfo.InvariantCulture, "steepest {0:0.0}° over {1:0} m", PitchDegrees, WindowMeters);
            string band = double.IsPositiveInfinity(BandToDegrees)
                ? string.Format(CultureInfo.InvariantCulture, "{0}: {1:0}° or more", TrailDifficulty.ShortName(PitchLevel), BandFromDegrees)
                : BandFromDegrees <= 0.0
                    ? string.Format(CultureInfo.InvariantCulture, "{0}: under {1:0}°", TrailDifficulty.ShortName(PitchLevel), BandToDegrees)
                    : string.Format(CultureInfo.InvariantCulture, "{0}: {1:0}–{2:0}°", TrailDifficulty.ShortName(PitchLevel), BandFromDegrees, BandToDegrees);
            if (Factor == DifficultyFactor.NarrowCorridor)
                return string.Format(CultureInfo.InvariantCulture, "narrow: {0:0} m wide (under {1:0} m) raises {2} ({3}) to {4}",
                    WidthMeters, NarrowWidthMeters, TrailDifficulty.ShortName(PitchLevel), pitch, TrailDifficulty.ShortName(Level));
            return pitch + " (" + band + ")";
        }
    }

    /// <summary>
    /// Rates a trail (Step 3.8) from its steepest sustained pitch (<see cref="TrailMetrics"/>, rolling 30 m;
    /// short runs over their length) in the design's provisional bands — under 10°, 10–20°, 20–30°, 30° or
    /// more — then applies explicit adjustments (a narrow corridor raises blue and harder by one level).
    /// Obstacles join as an adjustment when the game has them. Ice and poor coverage are conditions, kept
    /// apart from the rating.
    /// </summary>
    public static class TrailDifficulty
    {
        public static DifficultyLevel LevelForPitch(double pitchDegrees, DifficultySettings settings)
        {
            if (pitchDegrees >= settings.DoubleBlackFromDegrees) return DifficultyLevel.DoubleBlack;
            if (pitchDegrees >= settings.BlackFromDegrees) return DifficultyLevel.Black;
            if (pitchDegrees >= settings.BlueFromDegrees) return DifficultyLevel.Blue;
            return DifficultyLevel.Green;
        }

        public static DifficultyRating Rate(TrailProfile profile, double widthMeters, DifficultySettings settings = null)
        {
            settings ??= new DifficultySettings();
            settings.Validate();
            double pitch = Math.Max(0.0, profile.SteepestSustainedDegrees); // a run that only climbs rates by its (zero) descent
            var pitchLevel = LevelForPitch(pitch, settings);
            var level = pitchLevel;
            var factor = DifficultyFactor.Pitch;
            if (widthMeters < settings.NarrowWidthMeters && pitchLevel >= DifficultyLevel.Blue && pitchLevel < DifficultyLevel.DoubleBlack)
            {
                level = pitchLevel + 1;
                factor = DifficultyFactor.NarrowCorridor;
            }

            double from = pitchLevel switch
            {
                DifficultyLevel.Green => 0.0,
                DifficultyLevel.Blue => settings.BlueFromDegrees,
                DifficultyLevel.Black => settings.BlackFromDegrees,
                _ => settings.DoubleBlackFromDegrees,
            };
            double to = pitchLevel switch
            {
                DifficultyLevel.Green => settings.BlueFromDegrees,
                DifficultyLevel.Blue => settings.BlackFromDegrees,
                DifficultyLevel.Black => settings.DoubleBlackFromDegrees,
                _ => double.PositiveInfinity,
            };
            return new DifficultyRating(level, pitchLevel, factor, pitch, profile.WindowMeters, widthMeters, from, to, settings.NarrowWidthMeters);
        }

        public static string Name(DifficultyLevel level) => level switch
        {
            DifficultyLevel.Green => "Green circle",
            DifficultyLevel.Blue => "Blue square",
            DifficultyLevel.Black => "Black diamond",
            _ => "Double black diamond",
        };

        public static string ShortName(DifficultyLevel level) => level switch
        {
            DifficultyLevel.Green => "green",
            DifficultyLevel.Blue => "blue",
            DifficultyLevel.Black => "black",
            _ => "double black",
        };

        /// <summary>Symbol shown beside the color: ● ■ ◆ ◆◆.</summary>
        public static string Symbol(DifficultyLevel level) => level switch
        {
            DifficultyLevel.Green => "\u25CF",
            DifficultyLevel.Blue => "\u25A0",
            DifficultyLevel.Black => "\u25C6",
            _ => "\u25C6\u25C6",
        };
    }
}
