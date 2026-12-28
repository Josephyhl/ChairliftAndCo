using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Economy
{
    /// <summary>One charge against the resort's cash: what it paid for, how much and the balance after.</summary>
    public readonly struct FundsEntry
    {
        public FundsEntry(string description, long amount, long balanceAfter)
        {
            Description = description;
            Amount = amount;
            BalanceAfter = balanceAfter;
        }

        public string Description { get; }

        /// <summary>Whole dollars spent (positive) or received (negative).</summary>
        public long Amount { get; }

        public long BalanceAfter { get; }
    }

    /// <summary>
    /// The resort's cash in whole dollars (Step 3.9). Construction spends it all at once or not at all, so a
    /// refused purchase leaves the balance and the record untouched. In sandbox mode (<see cref="Unlimited"/>)
    /// every purchase is affordable and is still recorded. The M8 ledger takes this over.
    /// </summary>
    public sealed class Funds
    {
        /// <summary>Starting cash from the design (<see cref="EconomySettings.DefaultStartingCash"/>).</summary>
        public const long DefaultStartingCash = EconomySettings.DefaultStartingCash;

        readonly List<FundsEntry> _entries = new List<FundsEntry>();

        public Funds(long startingCash = DefaultStartingCash, bool unlimited = false, EconomySettings settings = null)
        {
            Settings = settings ?? new EconomySettings();
            Settings.Validate();
            if (startingCash < 0) throw new ArgumentOutOfRangeException(nameof(startingCash), startingCash, "Starting cash cannot be negative.");
            Balance = startingCash;
            StartingCash = startingCash;
            Unlimited = unlimited;
        }

        /// <summary>The prices and costs in force: whoever spends or earns this money reads them here (Step 8.0).</summary>
        public EconomySettings Settings { get; }

        public long StartingCash { get; }
        public long Balance { get; private set; }

        /// <summary>Sandbox: unlimited construction; the balance still moves so spending stays visible.</summary>
        public bool Unlimited { get; set; }

        /// <summary>Total spent since the start.</summary>
        public long Spent { get; private set; }

        public IReadOnlyList<FundsEntry> Entries => _entries;

        /// <summary>Raised after any change of the balance.</summary>
        public event Action<Funds> Changed;

        public bool CanAfford(long amount) => amount <= 0 || Unlimited || amount <= Balance;

        /// <summary>Spends <paramref name="amount"/> if affordable; otherwise changes nothing and returns false.</summary>
        public bool TrySpend(long amount, string description)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), amount, "Use a positive amount.");
            if (!CanAfford(amount)) return false;
            Balance -= amount;
            Spent += amount;
            _entries.Add(new FundsEntry(description ?? "", amount, Balance));
            Changed?.Invoke(this);
            return true;
        }

        /// <summary>Total received since the start (Step 7.4: guests paying for services).</summary>
        public long Received { get; private set; }

        /// <summary>
        /// Pays a running cost that is owed whether or not there is cash (Step 7.4: a day's food, staff and energy): the balance
        /// may go below zero. Construction uses <see cref="TrySpend"/> instead.
        /// </summary>
        public void Charge(long amount, string description)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), amount, "Use a positive amount.");
            if (amount == 0) return;
            Balance -= amount;
            Spent += amount;
            _entries.Add(new FundsEntry(description ?? "", amount, Balance));
            Changed?.Invoke(this);
        }

        /// <summary>Takes in <paramref name="amount"/> (Step 7.4: a guest paying for a service); recorded as a negative amount.</summary>
        public void Receive(long amount, string description)
        {
            if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), amount, "Use a positive amount.");
            if (amount == 0) return;
            Balance += amount;
            Received += amount;
            _entries.Add(new FundsEntry(description ?? "", -amount, Balance));
            Changed?.Invoke(this);
        }

        /// <summary>"$50,000" (or "−$1,200").</summary>
        public static string Format(long dollars) =>
            (dollars < 0 ? "−$" : "$") + Math.Abs(dollars).ToString("#,0", System.Globalization.CultureInfo.InvariantCulture);
    }
}
