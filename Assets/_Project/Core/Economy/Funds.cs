using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Economy
{
    /// <summary>
    /// The resort's account (Step 3.9; Step 8.1, D84): what it may spend, on top of the <see cref="Economy.Ledger"/> that keeps
    /// every amount. Prices and costs are whole dollars and are recorded in cents. Construction spends it all at once or not
    /// at all, so a refused purchase leaves the ledger untouched; running costs are paid even below zero; takings are received.
    /// In sandbox mode (<see cref="Unlimited"/>) every purchase is affordable and is still recorded. It keeps no figures of its
    /// own: the balance and the totals are the ledger's.
    /// </summary>
    public sealed class Funds
    {
        /// <summary>Starting cash from the design (<see cref="EconomySettings.DefaultStartingCash"/>).</summary>
        public const long DefaultStartingCash = EconomySettings.DefaultStartingCash;

        public Funds(long startingCash = DefaultStartingCash, bool unlimited = false, EconomySettings settings = null)
        {
            Settings = settings ?? new EconomySettings();
            Settings.Validate();
            if (startingCash < 0) throw new ArgumentOutOfRangeException(nameof(startingCash), startingCash, "Starting cash cannot be negative.");
            Ledger = new Ledger(Money.Cents(startingCash));
            StartingCash = startingCash;
            Unlimited = unlimited;
        }

        /// <summary>The prices and costs in force: whoever spends or earns this money reads them here (Step 8.0).</summary>
        public EconomySettings Settings { get; }

        /// <summary>Every amount, once (Step 8.1).</summary>
        public Ledger Ledger { get; }

        public long StartingCash { get; }

        /// <summary>Cash in whole dollars, rounded down; the ledger has the cents.</summary>
        public long Balance => Money.Dollars(Ledger.CashCents);

        public long BalanceCents => Ledger.CashCents;

        /// <summary>Sandbox: unlimited construction; the balance still moves so spending stays visible.</summary>
        public bool Unlimited { get; set; }

        /// <summary>Total paid out since the start, whole dollars.</summary>
        public long Spent => Money.Dollars(Ledger.CashOutCents);

        /// <summary>Total received since the start, whole dollars.</summary>
        public long Received => Money.Dollars(Ledger.CashInCents);

        public IReadOnlyList<LedgerEntry> Entries => Ledger.Entries;

        /// <summary>Raised after any change of the account.</summary>
        public event Action<Funds> Changed;

        public bool CanAfford(long amount) => amount <= 0 || Unlimited || Money.Cents(amount) <= Ledger.CashCents;

        /// <summary>Spends <paramref name="amount"/> on an investment if affordable; otherwise, or when that event was paid already, changes nothing and returns false.</summary>
        public bool TrySpend(long amount, string description, LedgerCategory category = LedgerCategory.Construction, LedgerSource source = default, string key = null)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), amount, "Use a positive amount.");
            Expect(category, -1);
            return CanAfford(amount) && Post(category, amount, source, description, key, null);
        }

        /// <summary>
        /// Makes and pays for one investment together, or neither (Step 8.2): nothing is touched when it cannot be afforded or
        /// that event was paid already; when <paramref name="make"/> throws or returns null, <paramref name="undo"/> takes back
        /// what it had changed and nothing is paid. Returns what was made, or null.
        /// </summary>
        public T TryInvest<T>(long amount, string description, LedgerCategory category, LedgerSource source, string key, Func<T> make, Action undo = null) where T : class
        {
            if (make == null) throw new ArgumentNullException(nameof(make));
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), amount, "Use a positive amount.");
            Expect(category, -1);
            if (!CanAfford(amount) || Ledger.Find(key) != null) return null;
            T made = null;
            try
            {
                made = make();
            }
            finally
            {
                if (made == null) undo?.Invoke();
            }

            if (made != null) Post(category, amount, source, description, key, null);
            return made;
        }

        /// <summary>
        /// Pays a running cost that is owed whether or not there is cash (Step 7.4): the balance may go below zero. Construction
        /// uses <see cref="TrySpend"/> instead. False when that event was paid already.
        /// </summary>
        public bool Charge(LedgerCategory category, long amount, LedgerSource source, string description, string key = null, double? seconds = null)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), amount, "Use a positive amount.");
            Expect(category, -1);
            return Post(category, amount, source, description, key, seconds);
        }

        /// <summary>Takes in <paramref name="amount"/>: a guest paying for a service. False when that event was received already.</summary>
        public bool Receive(LedgerCategory category, long amount, LedgerSource source, string description, string key = null, double? seconds = null)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), amount, "Use a positive amount.");
            Expect(category, 1);
            return Post(category, amount, source, description, key, seconds);
        }

        static void Expect(LedgerCategory category, int cashSign)
        {
            if (LedgerCategories.CashSign(category) != cashSign)
                throw new ArgumentException(LedgerCategories.Name(category) + (cashSign > 0 ? " does not bring cash in." : " does not pay cash out."), nameof(category));
        }

        bool Post(LedgerCategory category, long dollars, LedgerSource source, string description, string key, double? seconds)
        {
            if (!Ledger.Post(category, Money.Cents(dollars), source, description, key, seconds)) return false;
            if (dollars != 0) Changed?.Invoke(this);
            return true;
        }

        /// <summary>"$50,000" (or "−$1,200").</summary>
        public static string Format(long dollars) => Money.Format(Money.Cents(dollars));
    }
}
