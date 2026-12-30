using System;

namespace ChairliftCo.Runtime.Audio
{
    /// <summary>
    /// The sounds of what the player does and of what happens at the resort. Their order is their weight: of everything asked for in one moment
    /// only the last in this list is heard, so a new lift is one sound and not a click, a message and a hammer at once. The files carry these
    /// names, with a number behind where there are several takes of one.
    /// </summary>
    public enum Cue
    {
        // What a key changes in something not yet built.
        Turn,

        // Buttons.
        Click,
        Choose,
        StepUp,
        StepDown,
        SwitchOn,
        SwitchOff,

        // Panels, and what is done on the mountain.
        Undo,
        Close,
        Open,
        Pick,
        Question,
        Point,
        Pause,
        Resume,
        Speed1,
        Speed2,
        Speed3,
        Speed4,

        // News.
        Info,
        Good,
        Bad,
        Alert,

        Denied,

        // Something was done that counts.
        Save,
        Money,
        Remove,
        Equip,
        Upgrade,
        BuildBuilding,
        BuildTrail,
        BuildLift,

        // The day and the winter.
        Morning,
        DayBad,
        DayGood,
        DayOpen,
        NewWinter,
        Bankrupt,
        Goal,

        /// <summary>A game begins; it is heard on while the title makes room for the resort.</summary>
        Start,
    }

    public static class Cues
    {
        public static readonly int Count = Enum.GetValues(typeof(Cue)).Length;

        /// <summary>The five notes all cues are made of, in half tones from the A of <see cref="Cue.Point"/>: F, G, A, C, D and on.</summary>
        static readonly int[] Ladder = { -4, -2, 0, 3, 5, 8, 10, 12 };

        /// <summary>Told by the game and not an answer to the player.</summary>
        public static bool IsNews(Cue cue) => cue >= Cue.Info && cue <= Cue.Alert;

        /// <summary>A small tune of its own: the music makes room for it, and no news talks into it.</summary>
        public static bool IsTune(Cue cue) => cue >= Cue.Save;

        /// <summary>Seconds before the same is heard again. Buttons may follow each other as fast as they are pressed; days that fly by are not all rung in.</summary>
        public static double Rest(Cue cue) => cue >= Cue.Morning && cue <= Cue.DayOpen ? 10.0 : IsNews(cue) ? 1.0 : 0.05;

        /// <summary>How fast a cue is played for its <paramref name="step"/>th note: a trail climbs the ladder as it is drawn, and then goes to and fro at its top.</summary>
        public static float Pitch(int step)
        {
            if (step < 1) return 1f;
            int rung = step <= Ladder.Length ? step - 1 : Ladder.Length - 4 + Math.Abs(3 - (step - Ladder.Length) % 6);
            return (float)Math.Pow(2.0, Ladder[rung] / 12.0);
        }

        /// <summary>The cue a file is for: "Click2" is a take of Click, "Speed2" a cue of its own. Null for a name that says nothing.</summary>
        public static Cue? Of(string file)
        {
            if (Named(file) is Cue whole) return whole;
            return file.Length > 1 && char.IsDigit(file[file.Length - 1]) ? Named(file.Substring(0, file.Length - 1)) : null;
        }

        static Cue? Named(string name) => Enum.TryParse(name, out Cue cue) && cue.ToString() == name ? cue : (Cue?)null;
    }
}
