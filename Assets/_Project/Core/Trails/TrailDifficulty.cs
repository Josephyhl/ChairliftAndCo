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
        /// <summary>The largest share of the trail's length has its pitch in the level's band.</summary>
        Pitch,

        /// <summary>The corridor is narrow, raising the pitch rating by one level.</summary>
        NarrowCorridor,
    }

    /// <summary>Adjustable rules of <see cref="TrailDifficulty"/>. Values are the design's provisional bands.</summary>
    public sealed class DifficultySettings
    {
        /// <summary>Pitch (degrees) from which a stretch is blue; below is green.</summary>
        public double BlueFromDegrees { get; set; } = 10.0;

        /// <summary>From here a stretch is black.</summary>
        public double BlackFromDegrees { get; set; } = 20.0;

        /// <summary>From here a stretch is double black.</summary>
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
        public DifficultyRating(DifficultyLevel level, DifficultyLevel pitchLevel, DifficultyFactor factor, double averageDegrees, double steepestDegrees, double widthMeters, double bandFromDegrees, double bandToDegrees, double narrowWidthMeters, double share = 1.0)
        {
            Level = level;
            PitchLevel = pitchLevel;
            Factor = factor;
            AverageDegrees = averageDegrees;
            SteepestDegrees = steepestDegrees;
            WidthMeters = widthMeters;
            BandFromDegrees = bandFromDegrees;
            BandToDegrees = bandToDegrees;
            NarrowWidthMeters = narrowWidthMeters;
            Share = share;
        }

        public DifficultyLevel Level { get; }

        /// <summary>The level with the largest share of the trail's length, by pitch alone.</summary>
        public DifficultyLevel PitchLevel { get; }

        /// <summary>How much of the trail's length is of the <see cref="PitchLevel"/>, 0–1.</summary>
        public double Share { get; }

        public DifficultyFactor Factor { get; }

        /// <summary>The average pitch from the start to the end (descent, ≥ 0): worth knowing, but it does not decide the level.</summary>
        public double AverageDegrees { get; }

        /// <summary>The steepest sustained pitch (descent, ≥ 0), which does not decide it either.</summary>
        public double SteepestDegrees { get; }

        public double WidthMeters { get; }

        /// <summary>The pitch level's band, degrees (upper is +∞ for double black).</summary>
        public double BandFromDegrees { get; }
        public double BandToDegrees { get; }

        public double NarrowWidthMeters { get; }

        public string Name => TrailDifficulty.Name(Level);
        public string Symbol => TrailDifficulty.Symbol(Level);

        /// <summary>The deciding factor in words, e.g. "54% of it black (20–30°), average 16.0°, steepest 24.2°".</summary>
        public string DecidingFactor()
        {
            string most = string.Format(CultureInfo.InvariantCulture, "{0:0}% of it {1} ", 100.0 * Share, TrailDifficulty.ShortName(PitchLevel));
            string band = double.IsPositiveInfinity(BandToDegrees)
                ? string.Format(CultureInfo.InvariantCulture, "({0:0}° or more)", BandFromDegrees)
                : BandFromDegrees <= 0.0
                    ? string.Format(CultureInfo.InvariantCulture, "(under {0:0}°)", BandToDegrees)
                    : string.Format(CultureInfo.InvariantCulture, "({0:0}–{1:0}°)", BandFromDegrees, BandToDegrees);
            string narrow = Factor == DifficultyFactor.NarrowCorridor
                ? string.Format(CultureInfo.InvariantCulture, ", raised to {0}: only {1:0} m wide (under {2:0} m)", TrailDifficulty.ShortName(Level), WidthMeters, NarrowWidthMeters)
                : "";
            return most + band + narrow + string.Format(CultureInfo.InvariantCulture, ", average {0:0.0}°, steepest {1:0.0}°", AverageDegrees, SteepestDegrees);
        }
    }

    /// <summary>
    /// Rates a trail (Step 3.8). Every piece of it (<see cref="TrailMetrics.Pitches"/>) falls in one of the design's
    /// provisional bands — under 10°, 10–20°, 20–30°, 30° or more — and the band with the largest share of the
    /// length, all its stretches added up, gives the level; the harder one of two that are equal. Where the trail climbs it counts as green. Then
    /// explicit adjustments apply (a narrow corridor raises blue and harder by one level). This is the owner's rule
    /// (D122): one short steep stretch does not make a black run, and a gentle start does not make a blue one of a
    /// run that is mostly black, as the average pitch did (D118). Average and steepest pitch are told beside the rating.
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
            var pitchLevel = LevelWithTheLargestShare(profile, settings, out double share);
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
            return new DifficultyRating(level, pitchLevel, factor, Math.Max(0.0, profile.AverageAngleDegrees), Math.Max(0.0, profile.SteepestSustainedDegrees), widthMeters, from, to, settings.NarrowWidthMeters, share);
        }

        /// <summary>The level with the most meters of the trail in its band, and its share of the length.</summary>
        static DifficultyLevel LevelWithTheLargestShare(TrailProfile profile, DifficultySettings settings, out double share)
        {
            double green = 0.0, blue = 0.0, black = 0.0, doubleBlack = 0.0;
            foreach (var piece in profile.Pitches ?? Array.Empty<TrailPitch>())
                switch (LevelForPitch(piece.Degrees, settings))
                {
                    case DifficultyLevel.Green: green += piece.LengthMeters; break;
                    case DifficultyLevel.Blue: blue += piece.LengthMeters; break;
                    case DifficultyLevel.Black: black += piece.LengthMeters; break;
                    default: doubleBlack += piece.LengthMeters; break;
                }

            var level = DifficultyLevel.Green;
            double most = green;
            if (blue >= most && blue > 0.0) (level, most) = (DifficultyLevel.Blue, blue);
            if (black >= most && black > 0.0) (level, most) = (DifficultyLevel.Black, black);
            if (doubleBlack >= most && doubleBlack > 0.0) (level, most) = (DifficultyLevel.DoubleBlack, doubleBlack);
            double all = green + blue + black + doubleBlack;
            share = all > 0.0 ? most / all : 1.0;
            return level;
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
