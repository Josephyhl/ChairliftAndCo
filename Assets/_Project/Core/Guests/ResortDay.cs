using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Randomness;

namespace ChairliftCo.Core.Guests
{
    /// <summary>A share of the day's guests arriving evenly between two times, in hours after the lifts open (Step 6.8).</summary>
    public sealed class ArrivalBand
    {
        public ArrivalBand(double fromHours, double toHours, double weight)
        {
            FromHours = fromHours;
            ToHours = toHours;
            Weight = weight;
        }

        public double FromHours { get; }
        public double ToHours { get; }
        public double Weight { get; }
    }

    /// <summary>
    /// When guests arrive (Step 6.8, D70): bands of the operating day, each with a share; a guest's arrival time is drawn from
    /// its own sequence of <see cref="RandomStreams.GuestArrivals"/>, so it is the same however the roster grew. A starting set.
    /// </summary>
    public sealed class GuestArrivalSettings
    {
        /// <summary>Most come in the first hour, fewer later, the last by 13:30 (lifts open at 9:00).</summary>
        public ArrivalBand[] Bands { get; set; } =
        {
            new ArrivalBand(0.0, 1.0, 0.40),
            new ArrivalBand(1.0, 2.0, 0.30),
            new ArrivalBand(2.0, 3.0, 0.15),
            new ArrivalBand(3.0, 4.5, 0.15),
        };

        public void Validate()
        {
            if (Bands == null || Bands.Length == 0) throw new ArgumentException("At least one arrival band is needed.");
            double total = 0.0;
            foreach (var b in Bands)
            {
                if (b == null || !(b.FromHours >= 0.0) || !(b.ToHours >= b.FromHours) || double.IsInfinity(b.ToHours))
                    throw new ArgumentException("Arrival bands need 0 ≤ from ≤ to.");
                if (!(b.Weight >= 0.0) || double.IsInfinity(b.Weight)) throw new ArgumentException("Arrival band weights must not be negative.");
                total += b.Weight;
            }

            if (!(total > 0.0)) throw new ArgumentException("The arrival bands need a positive total weight.");
        }

        /// <summary>Seconds after opening, from two uniform draws: one picks the band by weight, one the time inside it.</summary>
        public double Draw(double bandDraw, double timeDraw)
        {
            double total = 0.0;
            foreach (var b in Bands) total += b.Weight;
            double at = bandDraw * total;
            var band = Bands[Bands.Length - 1];
            foreach (var b in Bands)
            {
                if (b.Weight <= 0.0) continue;
                band = b;
                at -= b.Weight;
                if (at < 0.0) break;
            }

            return Math.Round(3600.0 * (band.FromHours + timeDraw * (band.ToHours - band.FromHours)), 1);
        }
    }

    /// <summary>What part of its day the resort is in (Step 9.3).</summary>
    public enum OperatingStage
    {
        /// <summary>Between two days: the player plans; no time passes.</summary>
        Planning,

        /// <summary>The lifts run and guests are let in.</summary>
        Open,

        /// <summary>The lifts run, but whoever comes now is too late for a day on the snow.</summary>
        NoMoreAdmissions,

        /// <summary>The last half hour of the lifts.</summary>
        LastChair,

        /// <summary>The lifts take nobody new; those in line still ride, then everybody hands back their gear and goes home.</summary>
        Closing,
    }

    /// <summary>
    /// The operating day and when guests leave (Steps 6.8 and 9.3, D70). The simulation clock starts when the lifts open.
    /// Night skiing would be later hours here; nothing else counts on 16:00.
    /// </summary>
    public sealed class ResortDaySettings
    {
        /// <summary>Hour of day the lifts open: the simulation clock's 0.</summary>
        public double OpensAtHour { get; set; } = 9.0;

        /// <summary>Hour of day the day ends: guests head home from the next place they would choose a lift.</summary>
        public double ClosesAtHour { get; set; } = 16.0;

        /// <summary>How long before closing the last guests are let in (Step 9.3).</summary>
        public double LastAdmissionMinutes { get; set; } = 60.0;

        /// <summary>How long before closing the last chair is called (Step 9.3).</summary>
        public double LastChairMinutes { get; set; } = 30.0;

        /// <summary>Hour of day by which staff bring home whoever is still on the mountain (Step 8.3: a lift left stopped, say).</summary>
        public double NightAtHour { get; set; } = 19.0;

        /// <summary>Seconds after opening when it is night.</summary>
        public double NightSeconds => (NightAtHour - OpensAtHour) * 3600.0;

        /// <summary>A guest whose energy falls to this goes home (there is nowhere to rest until M7).</summary>
        public double ExhaustedEnergy { get; set; } = 0.15;

        /// <summary>A guest whose satisfaction falls below this goes home.</summary>
        public double LeaveBelowSatisfaction { get; set; } = 40.0;

        /// <summary>Satisfaction off for a lift closing while the guest queued for it or headed there.</summary>
        public double ClosurePoints { get; set; } = 4.0;

        /// <summary>Satisfaction off for being brought back to the base by staff.</summary>
        public double RecoveryPoints { get; set; } = 10.0;

        /// <summary>Seconds after opening when the day ends.</summary>
        public double CloseSeconds => (ClosesAtHour - OpensAtHour) * 3600.0;

        /// <summary>Seconds after opening from which nobody is let in any more (Step 9.3).</summary>
        public double LastAdmissionSeconds => Math.Max(0.0, CloseSeconds - LastAdmissionMinutes * 60.0);

        /// <summary>Seconds after opening from which the last chair is called (Step 9.3).</summary>
        public double LastChairSeconds => Math.Max(0.0, CloseSeconds - LastChairMinutes * 60.0);

        /// <summary>The part of a running day at <paramref name="seconds"/> after opening (Step 9.3).</summary>
        public OperatingStage StageAt(double seconds) =>
            seconds >= CloseSeconds ? OperatingStage.Closing
            : seconds >= LastChairSeconds ? OperatingStage.LastChair
            : seconds >= LastAdmissionSeconds ? OperatingStage.NoMoreAdmissions
            : OperatingStage.Open;

        /// <summary>Why somebody who comes at <paramref name="seconds"/> is too late to be let in, or null (Step 9.3).</summary>
        public string TooLate(double seconds) => seconds < LastAdmissionSeconds ? null : "came after the last admission (" + TimeOfDay(LastAdmissionSeconds) + ")";

        public void Validate()
        {
            if (!(OpensAtHour >= 0.0 && ClosesAtHour > OpensAtHour && ClosesAtHour <= 24.0)) throw new ArgumentException("The day needs 0 ≤ open < close ≤ 24 h.");
            if (!(NightAtHour >= ClosesAtHour && NightAtHour <= 24.0)) throw new ArgumentException("Night needs close ≤ night ≤ 24 h.");
            if (!(LastAdmissionMinutes >= LastChairMinutes && LastChairMinutes >= 0.0) || double.IsInfinity(LastAdmissionMinutes))
                throw new ArgumentException("The last admission comes before the last chair, and both before closing.");
            if (!(ExhaustedEnergy >= 0.0 && ExhaustedEnergy < 1.0)) throw new ArgumentException("The exhausted energy must be in [0, 1).");
            if (!(LeaveBelowSatisfaction >= 0.0 && LeaveBelowSatisfaction <= 100.0)) throw new ArgumentException("The leaving satisfaction must be in 0–100.");
            if (!(ClosurePoints >= 0.0) || !(RecoveryPoints >= 0.0)) throw new ArgumentException("Points must not be negative.");
        }

        /// <summary>"11:42": the time of day <paramref name="seconds"/> after opening.</summary>
        public string TimeOfDay(double seconds)
        {
            long minutes = (long)Math.Floor(OpensAtHour * 60.0 + Math.Max(0.0, seconds) / 60.0);
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", minutes / 60 % 24, minutes % 60);
        }

        /// <summary>Why <paramref name="guest"/> would go home now, or null: the day is over, it is exhausted, or it is unhappy.</summary>
        public string LeavingReason(Guest guest, double seconds)
        {
            if (seconds >= CloseSeconds) return "the day is over (" + TimeOfDay(CloseSeconds) + ")";
            if (guest.Needs.Energy <= ExhaustedEnergy)
                return string.Format(CultureInfo.InvariantCulture, "exhausted (energy {0:0} %)", 100.0 * guest.Needs.Energy);
            if (guest.Satisfaction.Score < LeaveBelowSatisfaction)
            {
                var main = guest.Satisfaction.MainDeduction;
                return string.Format(CultureInfo.InvariantCulture, "unhappy ({0:0}{1})", guest.Satisfaction.Score,
                    main.HasValue ? ", mostly " + GuestSatisfaction.Label(main.Value) : "");
            }

            return null;
        }

        /// <summary>
        /// Why a guest arriving now cannot be admitted for money, or null: a day guest must cover the ticket (and a rental
        /// without gear) from its budget, a passholder without gear the rental.
        /// </summary>
        public static string Unaffordable(Guest guest, GuestNeedsSettings prices)
        {
            long ticket = guest.Admission == GuestAdmission.DayTicket ? prices.TicketDollars : 0;
            long rental = guest.NeedsRental ? prices.RentalDollars : 0;
            if (ticket + rental <= guest.Budget) return null;
            string what = ticket > 0 && rental > 0 ? "a ticket and a rental" : ticket > 0 ? "a ticket" : "a rental";
            return string.Format(CultureInfo.InvariantCulture, "cannot afford {0} (${1}; budget ${2})", what, ticket + rental, guest.Budget);
        }
    }

    /// <summary>How a guest's visit ended.</summary>
    public enum DepartureKind
    {
        /// <summary>Not admitted on arrival (could not afford admission, or nothing it could ski was open).</summary>
        TurnedAway,

        /// <summary>Went home from the base on its own.</summary>
        Left,

        /// <summary>No way to the base: staff brought it back (an unresolved route).</summary>
        Recovered,
    }

    /// <summary>
    /// The record of a guest's departure (Step 6.8): when, how, the main reason, and what the day was like — satisfaction,
    /// intended spending, runs skied, time waited and the driver that took the most satisfaction.
    /// </summary>
    public sealed partial class GuestDeparture
    {
        public GuestDeparture(Guest guest, double seconds, DepartureKind kind, string reason, string where = null)
        {
            GuestId = guest.Id;
            Seconds = seconds;
            Kind = kind;
            Reason = reason;
            Where = where;
            Satisfaction = guest.Satisfaction.Score;
            IntendedSpend = guest.Needs.IntendedSpend;
            Runs = guest.History.Descents;
            WaitedSeconds = guest.History.WaitedSeconds;
            MainDeduction = guest.Satisfaction.MainDeduction;
        }

        public int GuestId { get; }
        public double Seconds { get; }
        public DepartureKind Kind { get; }

        /// <summary>The main reason for leaving: "exhausted (energy 14 %)", "the day is over (16:00)", "cannot afford …".</summary>
        public string Reason { get; }

        /// <summary>Where a recovered guest was stranded ("Lift 3 bottom station"), else null.</summary>
        public string Where { get; }

        public double Satisfaction { get; }
        public long IntendedSpend { get; }
        public int Runs { get; }
        public double WaitedSeconds { get; }
        public SatisfactionDriver? MainDeduction { get; }

        /// <summary>"guest 12 left at 15:10: exhausted (energy 14 %) · satisfaction 78 · 14 runs · waited 6 min · plans $95 · mostly hunger".</summary>
        public string Describe(ResortDaySettings day)
        {
            string how = Kind switch
            {
                DepartureKind.TurnedAway => "was turned away",
                DepartureKind.Recovered => "was recovered by staff" + (Where != null ? " from " + Where : ""),
                _ => "left",
            };
            string line = string.Format(CultureInfo.InvariantCulture, "guest {0} {1} at {2}: {3}", GuestId, how, day.TimeOfDay(Seconds), Reason);
            if (Kind == DepartureKind.TurnedAway) return line;
            line += string.Format(CultureInfo.InvariantCulture, " · satisfaction {0:0} · {1} run{2} · waited {3} · plans ${4}", Satisfaction, Runs, Runs == 1 ? "" : "s",
                GuestSatisfaction.Duration(WaitedSeconds), IntendedSpend);
            return MainDeduction.HasValue ? line + " · mostly " + GuestSatisfaction.Label(MainDeduction.Value) : line;
        }

        public override string ToString() => Describe(new ResortDaySettings());
    }

    /// <summary>Every guest in one place at a time, counted (Step 6.8): expected, at the resort by state, and departed by kind.</summary>
    public sealed class GuestAccount
    {
        public int Expected { get; internal set; }
        public int Present { get; internal set; }
        public int TurnedAway { get; internal set; }
        public int Left { get; internal set; }
        public int Recovered { get; internal set; }
        public int Total => Expected + Present + TurnedAway + Left + Recovered;

        /// <summary>Counts <paramref name="roster"/> against <paramref name="departures"/>: departed guests by their record's kind.</summary>
        public static GuestAccount Of(GuestRoster roster, IReadOnlyList<GuestDeparture> departures)
        {
            var a = new GuestAccount { Expected = roster.CountIn(GuestState.Expected), Present = roster.Present };
            foreach (var d in departures)
            {
                if (d.Kind == DepartureKind.TurnedAway) a.TurnedAway++;
                else if (d.Kind == DepartureKind.Recovered) a.Recovered++;
                else a.Left++;
            }

            return a;
        }
    }
}
