using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Routing;
using ChairliftCo.Core.Trails;

namespace ChairliftCo.Core.Guests
{
    /// <summary>Which of a guest's decisions came last (Step 6.9).</summary>
    public enum GuestDecision
    {
        None,
        Lift,
        Run,
    }

    /// <summary>
    /// Text for the guest inspector (Step 6.9): who the guest is, and a decision with every alternative it weighed — the one
    /// taken first, then the others by score, each with its score or the reason it was rejected.
    /// </summary>
    public static class GuestInspection
    {
        /// <summary>Alternatives listed per decision; the rest are summed up in one line.</summary>
        public const int MaxAlternatives = 6;

        /// <summary>"Guest 12 · day visitor · intermediate on skis · day ticket · rents · budget $120 · patience 7 min · variety 0.40".</summary>
        public static string Profile(Guest guest) => string.Format(CultureInfo.InvariantCulture,
            "Guest {0} · {1} · {2} on {3} · {4} · {5} · budget ${6} · patience {7} · variety {8:0.00}",
            guest.Id, ProfileName(guest.Profile), guest.Skill.ToString().ToLowerInvariant(), guest.Equipment == GuestEquipment.Snowboard ? "a snowboard" : "skis",
            guest.Admission == GuestAdmission.SeasonPass ? "season pass" : "day ticket", guest.OwnsGear ? "own gear" : "rents",
            guest.Budget, GuestSatisfaction.Duration(guest.PatienceSeconds), guest.Variety);

        public static string ProfileName(GuestProfileKind kind) => kind switch
        {
            GuestProfileKind.FirstTimer => "first-timer",
            GuestProfileKind.DayVisitor => "day visitor",
            GuestProfileKind.Passholder => "passholder",
            GuestProfileKind.Enthusiast => "enthusiast",
            _ => kind.ToString().ToLowerInvariant(),
        };

        /// <summary>
        /// "Lift pick Lift 2: walk 211 m · ~3 s wait · 1850 m run (best of 4 lifts)" then one line per lift weighed:
        /// "  ✓ Lift 2  score 4.12 · ~3 s wait · walk 211 m", "  · Lift 1  score 3.10 · ~45 s wait", "  ✗ Lift 3  closed".
        /// </summary>
        public static List<string> LiftAlternatives(LiftChoice choice, int max = MaxAlternatives)
        {
            var lines = new List<string>();
            if (choice == null) return lines;
            lines.Add("Lift pick " + choice.Describe());
            var options = new List<LiftOptionScore>(choice.Options);
            options.Sort((a, b) =>
            {
                if (ReferenceEquals(a, choice.Chosen)) return -1;
                if (ReferenceEquals(b, choice.Chosen)) return 1;
                if (a.Suitable != b.Suitable) return a.Suitable ? -1 : 1;
                int c = b.Score.CompareTo(a.Score);
                return c != 0 ? c : a.Candidate.LiftId.CompareTo(b.Candidate.LiftId);
            });
            for (int i = 0; i < options.Count && i < max; i++)
            {
                var o = options[i];
                var c = o.Candidate;
                string mark = ReferenceEquals(o, choice.Chosen) ? "  ✓ " : o.Suitable || o.TooLong ? "  · " : "  ✗ ";
                if (!o.Suitable && !o.TooLong)
                {
                    lines.Add(mark + c.Name + "  " + o.Rejected);
                    continue;
                }

                string line = string.Format(CultureInfo.InvariantCulture, "{0}{1}  score {2:0.00} · {3} wait", mark, c.Name, o.Score, LiftWaits.Label(c.WaitSeconds));
                if (c.ApproachNote != null) line += " · " + c.ApproachNote;
                else if (c.WalkMeters >= 0.5) line += string.Format(CultureInfo.InvariantCulture, " · walk {0:0} m", c.WalkMeters);
                if (o.TooLong) line += " · beyond patience";
                lines.Add(line);
            }

            if (options.Count > max) lines.Add(string.Format(CultureInfo.InvariantCulture, "  … and {0} more", options.Count - max));
            return lines;
        }

        /// <summary>
        /// "Run pick Ridgeline → Pine Hollow to Lift 1 bottom station (best of 9 suitable; 4 too hard)" then one line per way down:
        /// "  ✓ Ridgeline → Pine Hollow to Lift 1 bottom station  score 1.12 · 60 % new", "  ✗ Headwall to the base  too hard: black on Headwall".
        /// </summary>
        public static List<string> RunAlternatives(RunChoice choice, TrailNetwork trails, int max = MaxAlternatives)
        {
            var lines = new List<string>();
            if (choice == null) return lines;
            lines.Add("Run pick  " + choice.Describe(trails));
            var options = new List<RunOptionScore>(choice.Options);
            options.Sort((a, b) =>
            {
                if (ReferenceEquals(a, choice.Chosen)) return -1;
                if (ReferenceEquals(b, choice.Chosen)) return 1;
                if (a.Suitable != b.Suitable) return a.Suitable ? -1 : 1;
                return b.Score.CompareTo(a.Score);
            });
            for (int i = 0; i < options.Count && i < max; i++)
            {
                var o = options[i];
                string mark = ReferenceEquals(o, choice.Chosen) ? "  ✓ " : o.Suitable ? "  · " : "  ✗ ";
                string name = o.Option.Describe(trails);
                lines.Add(o.Suitable
                    ? string.Format(CultureInfo.InvariantCulture, "{0}{1}  score {2:0.00} · {3:0} % new", mark, name, o.Score, 100.0 * o.Novelty)
                    : mark + name + "  " + o.Rejected);
            }

            if (options.Count > max) lines.Add(string.Format(CultureInfo.InvariantCulture, "  … and {0} more", options.Count - max));
            return lines;
        }
    }
}
