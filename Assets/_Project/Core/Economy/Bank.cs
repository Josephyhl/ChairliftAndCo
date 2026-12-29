using System;
using System.Collections.Generic;
using System.Globalization;

namespace ChairliftCo.Core.Economy
{
    /// <summary>
    /// Borrowing (Step 8.10, D93): the player draws and repays when it wants, up to a limit that grows with what it has built, and
    /// pays interest on the day's closing debt. Nothing is ever borrowed automatically. The debt is the ledger's
    /// (<see cref="Ledger.DebtCents"/>): principal moves cash only, interest is an expense below the operating profit.
    /// </summary>
    public sealed class Bank
    {
        readonly Funds _funds;

        public Bank(Funds funds) => _funds = funds ?? throw new ArgumentNullException(nameof(funds));

        FinancingSettings Settings => _funds.Settings.Financing;
        Ledger Ledger => _funds.Ledger;

        /// <summary>Owed to the bank; loans are drawn and repaid in whole dollars.</summary>
        public long DebtDollars => Money.Dollars(Ledger.DebtCents);

        /// <summary>The most the bank lends now: a fixed part and a share of what the player's assets are still worth.</summary>
        public long LimitDollars => LimitAt(Ledger.AssetsCents);

        long LimitAt(long assetsCents) => Settings.CreditDollars + (long)Math.Floor(assetsCents * Settings.CreditShare / Money.CentsPerDollar);

        /// <summary>What can still be drawn; 0 when the debt is at or over the limit.</summary>
        public long AvailableDollars => Math.Max(0, LimitDollars - DebtDollars);

        /// <summary>
        /// The most cash that can be found without operating: credit, or selling buildings still worth <paramref name="sellableCents"/>
        /// and using the credit left then.
        /// </summary>
        public long WithinReach(long sellableCents) => Math.Max(AvailableDollars,
            SaleDollars(sellableCents, Settings) + Math.Max(0, LimitAt(Ledger.AssetsCents - sellableCents) - DebtDollars));

        /// <summary>What a building worth <paramref name="bookCents"/> sells for.</summary>
        public static long SaleDollars(long bookCents, FinancingSettings settings) => (long)Math.Floor(bookCents * settings.SaleShare / Money.CentsPerDollar);

        /// <summary>Draws <paramref name="dollars"/>, or as much of it as the limit leaves; returns what was drawn.</summary>
        public long Borrow(long dollars)
        {
            if (dollars < 0) throw new ArgumentOutOfRangeException(nameof(dollars), dollars, "Use a positive amount.");
            long drawn = Math.Min(dollars, AvailableDollars);
            if (drawn > 0) _funds.Receive(LedgerCategory.LoanDrawn, drawn, LedgerSource.Bank, "Loan drawn");
            return drawn;
        }

        /// <summary>Repays <paramref name="dollars"/>, or as much of it as is owed and the cash allows; returns what was repaid.</summary>
        public long Repay(long dollars)
        {
            if (dollars < 0) throw new ArgumentOutOfRangeException(nameof(dollars), dollars, "Use a positive amount.");
            long repaid = Math.Min(dollars, DebtDollars);
            if (!_funds.Unlimited) repaid = Math.Min(repaid, Math.Max(0, _funds.Balance));
            if (repaid > 0) _funds.Charge(LedgerCategory.LoanRepaid, repaid, LedgerSource.Bank, "Loan repaid");
            return repaid;
        }

        /// <summary>A day's interest on the debt as it stands, cents.</summary>
        public long InterestCents => Interest(Ledger.DebtCents, Settings.DailyInterest);

        static long Interest(long cents, double rate) => cents > 0 ? (long)Math.Round(cents * rate, MidpointRounding.AwayFromZero) : 0;

        /// <summary>Ends a day: interest on the debt, and on cash below zero (not in the sandbox), once a day each.</summary>
        public void CloseDay(double seconds)
        {
            long overdraft = _funds.Unlimited ? 0 : Interest(-Ledger.CashCents, Settings.OverdraftInterest);
            if (Ledger.Find(Ledger.Today("interest:loan")) != null || Ledger.Find(Ledger.Today("interest:overdraft")) != null) return;
            Ledger.Post(LedgerCategory.Interest, InterestCents, LedgerSource.Bank, "Interest on " + Money.Format(Ledger.DebtCents) + " borrowed", Ledger.Today("interest:loan"), seconds);
            Ledger.Post(LedgerCategory.Interest, overdraft, LedgerSource.Bank, "Interest on cash below zero", Ledger.Today("interest:overdraft"), seconds);
        }

        /// <summary>"Owed $20,000 at 0.3 % a day ($60) · up to $58,500 more".</summary>
        public string Describe() => string.Format(CultureInfo.InvariantCulture, "{0} at {1:0.##} % a day{2} · {3}",
            DebtDollars > 0 ? "Owed " + Funds.Format(DebtDollars) : "Nothing owed; a loan costs interest", Settings.DailyInterest * 100.0, DebtDollars > 0 ? " (" + Money.Format(InterestCents) + ")" : "",
            AvailableDollars > 0 ? "up to " + Funds.Format(AvailableDollars) + (DebtDollars > 0 ? " more" : "") : "nothing more to borrow");
    }

    /// <summary>Whether the resort can pay its bills (Step 8.10).</summary>
    public enum SolvencyState
    {
        Sound,

        /// <summary>Cash closed below zero: the player has a planning period and a day to put it right.</summary>
        Short,

        /// <summary>Below zero again after the days of grace: nothing opens until the bills are paid, and they still can be.</summary>
        MustSettle,

        /// <summary>The bills cannot be paid even with all credit and by selling buildings.</summary>
        Bankrupt,
    }

    /// <summary>
    /// Follows cash below zero from warning to recovery or bankruptcy (Step 8.10, D93; design "Failure and recovery"). Bills are always
    /// paid, so cash can close below zero; that alone ends nothing. After the days of grace the shortfall has to be covered before
    /// the next day opens, and only if nothing within reach covers it is the resort bankrupt.
    /// </summary>
    public sealed partial class Solvency
    {
        public SolvencyState State { get; private set; }

        /// <summary>Days in a row that closed below zero.</summary>
        public int DaysShort { get; private set; }

        /// <summary>A day closed with <paramref name="cashCents"/>; <paramref name="reachDollars"/> is what credit and sales can still bring.</summary>
        public SolvencyState EndDay(long cashCents, long reachDollars, FinancingSettings settings)
        {
            if (State == SolvencyState.Bankrupt) return State;
            DaysShort = cashCents < 0 ? DaysShort + 1 : 0;
            return State = DaysShort == 0 ? SolvencyState.Sound
                : DaysShort <= settings.GraceDays ? SolvencyState.Short
                : cashCents + Money.Cents(reachDollars) >= 0 ? SolvencyState.MustSettle : SolvencyState.Bankrupt;
        }

        /// <summary>The next day is to open: whether it may. The bills are looked at again, now that the player had time to find the money.</summary>
        public bool MayOpen(long cashCents, long reachDollars)
        {
            if (State == SolvencyState.Bankrupt) return false;
            if (cashCents >= 0) State = SolvencyState.Sound; // DaysShort stays until a day closes in the black
            else if (State == SolvencyState.MustSettle)
            {
                if (cashCents + Money.Cents(reachDollars) < 0) State = SolvencyState.Bankrupt;
                return false;
            }

            return true;
        }

        /// <summary>What the player should know and can do, or null while all is well.</summary>
        public string Describe(long cashCents, long reachDollars, FinancingSettings settings)
        {
            string missing = Money.Format(Math.Max(0, -cashCents)), rate = string.Format(CultureInfo.InvariantCulture, "{0:0.##} %", settings.OverdraftInterest * 100.0);
            const string ways = "borrow, sell a building, close what does not pay, or change prices";
            if (State == SolvencyState.Bankrupt) return "Bankrupt: " + missing + " of bills cannot be paid, and there is nothing left to borrow or sell. Start over, or go on in the sandbox.";
            if (cashCents >= 0) return null;
            return State == SolvencyState.MustSettle
                ? missing + " of bills must be paid before the next day opens. Up to " + Funds.Format(reachDollars) + " can be borrowed or had for buildings."
                : missing + " short, at " + rate + " interest a day. Bring cash above zero by the end of the next day: " + ways + ". Up to " + Funds.Format(reachDollars) + " is within reach.";
        }
    }
}
