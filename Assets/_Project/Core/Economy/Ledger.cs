using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Buildings;

namespace ChairliftCo.Core.Economy
{
    /// <summary>Money helpers: the ledger keeps integer cents; prices and costs are quoted in whole dollars.</summary>
    public static class Money
    {
        public const int CentsPerDollar = 100;

        public static long Cents(long dollars) => checked(dollars * CentsPerDollar);

        /// <summary>Whole dollars, rounded down (so a balance never looks larger than it is).</summary>
        public static long Dollars(long cents) => cents >= 0 ? cents / CentsPerDollar : -((-cents + CentsPerDollar - 1) / CentsPerDollar);

        /// <summary>"$50,000", "−$1,200" or, with odd cents, "$12.35".</summary>
        public static string Format(long cents)
        {
            long abs = Math.Abs(cents);
            string whole = (abs / CentsPerDollar).ToString("#,0", CultureInfo.InvariantCulture);
            string odd = abs % CentsPerDollar == 0 ? "" : "." + (abs % CentsPerDollar).ToString("00", CultureInfo.InvariantCulture);
            return (cents < 0 ? "−$" : "$") + whole + odd;
        }
    }

    /// <summary>What a posting is for (Step 8.1). <see cref="LedgerCategories"/> says how each one moves cash and profit.</summary>
    public enum LedgerCategory
    {
        /// <summary>Day tickets, when issued.</summary>
        Tickets,

        /// <summary>The part of season passes earned today (sold earlier: no cash now).</summary>
        PassRevenue,

        /// <summary>Meals, when handed over.</summary>
        Food,

        /// <summary>Ski and board sets, when fitted.</summary>
        Rentals,

        /// <summary>Parking fees, per car parked.</summary>
        Parking,

        /// <summary>Ingredients of the meals eaten (bought earlier: no cash now).</summary>
        Ingredients,

        /// <summary>Ingredients of the meals thrown away at closing.</summary>
        FoodWaste,

        /// <summary>A facility's day: wages, energy and routine expenses together.</summary>
        FacilityOperations,

        /// <summary>Servicing the rental sets used.</summary>
        RentalMaintenance,

        /// <summary>Lift electricity and running supplies, by hours run.</summary>
        LiftEnergy,

        /// <summary>Lift upkeep: inspections, crew and parts, whether it runs or not.</summary>
        LiftMaintenance,

        /// <summary>Grooming the trails overnight: every snowcat that goes out, with fuel, driver and service.</summary>
        Grooming,

        /// <summary>Making snow (Step 10.5): electricity, water, maintenance and labour together, by the cubic meter.</summary>
        Snowmaking,

        /// <summary>Trail upkeep: fences, signs, patrol and clearing.</summary>
        TrailMaintenance,

        /// <summary>The resort's own fixed costs: insurance, administration, access road.</summary>
        Overhead,

        /// <summary>The day's share of what the resort built (paid when built: no cash now).</summary>
        Depreciation,

        /// <summary>Interest on borrowing (below operating profit).</summary>
        Interest,

        /// <summary>Building a trail, lift or facility: an investment, not an expense.</summary>
        Construction,

        /// <summary>Enlarging a facility: an investment, not an expense.</summary>
        Upgrades,

        /// <summary>Season passes sold: cash now, earned over the season.</summary>
        PassSales,

        /// <summary>The day's ingredients bought: an expense only when eaten or wasted.</summary>
        FoodPurchase,

        /// <summary>Money borrowed.</summary>
        LoanDrawn,

        /// <summary>Borrowed money paid back.</summary>
        LoanRepaid,

        /// <summary>A building sold (Step 8.10): cash for part of what it was still worth, neither income nor profit.</summary>
        AssetSales,
    }

    /// <summary>The part of the accounts a category belongs to.</summary>
    public enum LedgerSection
    {
        Revenue,
        OperatingExpense,

        /// <summary>Cost of borrowing: after operating profit.</summary>
        Financing,

        /// <summary>Capital spending: assets that wear out over their life.</summary>
        Capital,

        /// <summary>Cash that is neither income nor expense: pass sales, food stock, loan principal.</summary>
        Balance,
    }

    /// <summary>What the resort holds or owes besides cash: where the difference between cash and profit sits.</summary>
    public enum LedgerAccount
    {
        None,

        /// <summary>Buildings, lifts and trails at what they cost less depreciation.</summary>
        Assets,

        /// <summary>Ingredients bought and not yet eaten or thrown away.</summary>
        FoodStock,

        /// <summary>Passes sold but not yet earned.</summary>
        DeferredPasses,

        /// <summary>Loans still to repay.</summary>
        Debt,
    }

    /// <summary>How each <see cref="LedgerCategory"/> moves cash and profit: the one definition every posting and report uses.</summary>
    public static class LedgerCategories
    {
        public const int Count = (int)LedgerCategory.AssetSales + 1;

        readonly struct Info
        {
            public Info(string name, LedgerSection section, int cash, int profit, LedgerAccount account = LedgerAccount.None)
            {
                Name = name;
                Section = section;
                Cash = cash;
                Profit = profit;
                Account = account;
            }

            public readonly string Name;
            public readonly LedgerSection Section;
            public readonly int Cash, Profit;
            public readonly LedgerAccount Account;
        }

        static readonly Info[] Table =
        {
            new Info("Day tickets", LedgerSection.Revenue, 1, 1),
            new Info("Season passes earned", LedgerSection.Revenue, 0, 1, LedgerAccount.DeferredPasses),
            new Info("Food", LedgerSection.Revenue, 1, 1),
            new Info("Rentals", LedgerSection.Revenue, 1, 1),
            new Info("Parking", LedgerSection.Revenue, 1, 1),
            new Info("Ingredients used", LedgerSection.OperatingExpense, 0, -1, LedgerAccount.FoodStock),
            new Info("Food wasted", LedgerSection.OperatingExpense, 0, -1, LedgerAccount.FoodStock),
            new Info("Facility operations (wages included)", LedgerSection.OperatingExpense, -1, -1),
            new Info("Rental gear upkeep", LedgerSection.OperatingExpense, -1, -1),
            new Info("Lift energy and running", LedgerSection.OperatingExpense, -1, -1),
            new Info("Lift maintenance", LedgerSection.OperatingExpense, -1, -1),
            new Info("Grooming", LedgerSection.OperatingExpense, -1, -1),
            new Info("Snowmaking", LedgerSection.OperatingExpense, -1, -1),
            new Info("Trail maintenance", LedgerSection.OperatingExpense, -1, -1),
            new Info("Resort overhead", LedgerSection.OperatingExpense, -1, -1),
            new Info("Depreciation", LedgerSection.OperatingExpense, 0, -1, LedgerAccount.Assets),
            new Info("Loan interest", LedgerSection.Financing, -1, -1),
            new Info("Construction", LedgerSection.Capital, -1, 0, LedgerAccount.Assets),
            new Info("Upgrades", LedgerSection.Capital, -1, 0, LedgerAccount.Assets),
            new Info("Season passes sold", LedgerSection.Balance, 1, 0, LedgerAccount.DeferredPasses),
            new Info("Ingredients bought", LedgerSection.Balance, -1, 0, LedgerAccount.FoodStock),
            new Info("Loan drawn", LedgerSection.Balance, 1, 0, LedgerAccount.Debt),
            new Info("Loan repaid", LedgerSection.Balance, -1, 0, LedgerAccount.Debt),
            new Info("Buildings sold", LedgerSection.Balance, 1, 0, LedgerAccount.Assets),
        };

        public static string Name(LedgerCategory c) => Table[(int)c].Name;
        public static LedgerSection Section(LedgerCategory c) => Table[(int)c].Section;

        /// <summary>1 when it brings cash in, −1 when it pays cash out, 0 when no cash moves.</summary>
        public static int CashSign(LedgerCategory c) => Table[(int)c].Cash;

        /// <summary>1 when it adds to profit, −1 when it takes from it, 0 when it does neither.</summary>
        public static int ProfitSign(LedgerCategory c) => Table[(int)c].Profit;

        /// <summary>What is held or owed because cash and profit differ.</summary>
        public static LedgerAccount Account(LedgerCategory c) => Table[(int)c].Account;
    }

    /// <summary>What kind of thing earned or cost the money.</summary>
    public enum LedgerSourceKind
    {
        Resort,
        Facility,
        Lift,
        Trail,
        Passes,
        Bank,

        /// <summary>The snow guns of the trail with this id (Step 10.5).</summary>
        Snowmaking,

        /// <summary>The reservoir (Step 10.6); there is one.</summary>
        Reservoir,

        /// <summary>A snowcat (Step 10.7).</summary>
        Snowcat,
    }

    /// <summary>Who earned or cost the money (Step 8.1): a building, lift or trail by id, or the resort itself.</summary>
    public readonly struct LedgerSource : IEquatable<LedgerSource>
    {
        public LedgerSource(LedgerSourceKind kind, int id, string name)
        {
            Kind = kind;
            Id = id;
            Name = name ?? "";
        }

        public LedgerSourceKind Kind { get; }
        public int Id { get; }
        public string Name { get; }

        public static readonly LedgerSource Resort = new LedgerSource(LedgerSourceKind.Resort, 0, "Resort");
        public static readonly LedgerSource Passes = new LedgerSource(LedgerSourceKind.Passes, 0, "Season passes");
        public static readonly LedgerSource Bank = new LedgerSource(LedgerSourceKind.Bank, 0, "Bank");
        public static readonly LedgerSource Reservoir = new LedgerSource(LedgerSourceKind.Reservoir, 0, "Reservoir");
        public static LedgerSource Of(FacilitySite site) => site == null ? Resort : new LedgerSource(LedgerSourceKind.Facility, site.Id, site.Name);
        public static LedgerSource Lift(int id, string name) => new LedgerSource(LedgerSourceKind.Lift, id, name);
        public static LedgerSource Trail(int id, string name) => new LedgerSource(LedgerSourceKind.Trail, id, name);

        /// <summary>The same thing, whatever it is called now.</summary>
        public bool Equals(LedgerSource other) => Kind == other.Kind && Id == other.Id;

        public override bool Equals(object obj) => obj is LedgerSource s && Equals(s);
        public override int GetHashCode() => ((int)Kind * 397) ^ Id;
        public override string ToString() => Name;
    }

    /// <summary>One posting (Step 8.1): never changed once made.</summary>
    public sealed class LedgerEntry
    {
        internal LedgerEntry(int number, string key, int day, double seconds, LedgerCategory category, LedgerSource source, string description, long cents, long balanceAfterCents, int reverses, int resort)
        {
            Number = number;
            Key = key;
            Day = day;
            Seconds = seconds;
            Category = category;
            Source = source;
            Description = description;
            Cents = cents;
            BalanceAfterCents = balanceAfterCents;
            Reverses = reverses;
            Resort = resort;
        }

        /// <summary>From 1, in posting order.</summary>
        public int Number { get; }

        /// <summary>The event it records, unique in the ledger: the same event posted again is refused.</summary>
        public string Key { get; }

        /// <summary>The operating day, from 1.</summary>
        public int Day { get; }

        /// <summary>Simulation seconds after that day's opening.</summary>
        public double Seconds { get; }

        public LedgerCategory Category { get; }
        public LedgerSource Source { get; }
        public string Description { get; }

        /// <summary>The amount, integer cents: positive, or negative for a reversal.</summary>
        public long Cents { get; }

        /// <summary>The change of cash, integer cents.</summary>
        public long CashCents => Cents * LedgerCategories.CashSign(Category);

        /// <summary>The change of profit, integer cents (interest included; see <see cref="LedgerSection.Financing"/>).</summary>
        public long ProfitCents => Cents * LedgerCategories.ProfitSign(Category);

        public long BalanceAfterCents { get; }

        /// <summary>The number of the entry this one takes back, or 0.</summary>
        public int Reverses { get; }

        /// <summary>The resort it belongs to, or 0 for the company's own (its loans and their interest). See <see cref="Ledger.Resort"/>.</summary>
        public int Resort { get; }

        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "#{0} day {1} {2}: {3} {4}", Number, Day, LedgerCategories.Name(Category), Description, Money.Format(Cents));
    }

    /// <summary>
    /// The company's one financial record (Step 8.1, D84): every amount in integer cents, once. An entry names its event by a
    /// unique key, so posting the same event again changes nothing; its category alone decides whether cash moves, profit
    /// moves, or both (a new lift is cash now and no expense; food is an expense when eaten, not when bought). Cash and what is
    /// held or owed (assets, food in stock, passes not yet earned, loans) are kept from the same entries, so
    /// opening cash + profit = cash + assets + food − passes owed − debt always holds (<see cref="Check"/>). All resorts of a company
    /// share it (Step 12.10): each entry says whose it is, and a report can read one resort's alone.
    /// </summary>
    public sealed partial class Ledger
    {
        /// <summary>The resort a company starts with.</summary>
        public const int FirstResort = 1;

        readonly List<LedgerEntry> _entries = new List<LedgerEntry>();
        readonly Dictionary<(int resort, LedgerSource source), long> _book = new Dictionary<(int, LedgerSource), long>();
        readonly Dictionary<string, LedgerEntry> _byKey = new Dictionary<string, LedgerEntry>();
        readonly long[] _accounts = new long[(int)LedgerAccount.Debt + 1];

        public Ledger(long openingCents = 0)
        {
            OpeningCents = openingCents;
            CashCents = openingCents;
        }

        /// <summary>Cash the game started with: not income.</summary>
        public long OpeningCents { get; private set; }

        /// <summary>The resort that is posting now, from 1. Its events have keys of their own, and so do its buildings, lifts and trails.</summary>
        public int Resort { get; set; } = FirstResort;

        public long CashCents { get; private set; }

        /// <summary>Profit since the start, after interest.</summary>
        public long ProfitCents { get; private set; }

        /// <summary>All cash ever received and paid out.</summary>
        public long CashInCents { get; private set; }

        public long CashOutCents { get; private set; }

        /// <summary>What the resort built, less depreciation (starter assets came free: they are not here).</summary>
        public long AssetsCents => -_accounts[(int)LedgerAccount.Assets];

        /// <summary>What one building, lift or trail is still worth; 0 for an inherited one.</summary>
        public long BookOf(LedgerSource source) => _book.TryGetValue((OwnerOf(source), source), out long cents) ? cents : 0;

        /// <summary>Ingredients bought and not yet used.</summary>
        public long FoodStockCents => -_accounts[(int)LedgerAccount.FoodStock];

        /// <summary>Season passes paid for but not yet earned.</summary>
        public long DeferredPassCents => _accounts[(int)LedgerAccount.DeferredPasses];

        /// <summary>Loans to repay.</summary>
        public long DebtCents => _accounts[(int)LedgerAccount.Debt];

        /// <summary>The operating day postings belong to now, from 1.</summary>
        public int Day { get; private set; } = 1;

        /// <summary>Simulation seconds after the day's opening, for postings that do not say when they happened.</summary>
        public double Seconds { get; private set; }

        public IReadOnlyList<LedgerEntry> Entries => _entries;

        /// <summary>Postings refused because their event had been posted already.</summary>
        public int DuplicatesRefused { get; private set; }

        /// <summary>Raised after every posting.</summary>
        public event Action<LedgerEntry> Posted;

        /// <summary>Moves the ledger's time on within the day (earlier times are ignored).</summary>
        public void At(double seconds)
        {
            if (seconds > Seconds) Seconds = seconds;
        }

        /// <summary>Starts day <paramref name="day"/> at its opening; days only go forward.</summary>
        public void StartDay(int day)
        {
            if (day <= Day) throw new ArgumentOutOfRangeException(nameof(day), day, "The ledger is on day " + Day + "; days only go forward.");
            Day = day;
            Seconds = 0.0;
        }

        /// <summary>The key of an event that happens at most once a day: "d3:ticket:17".</summary>
        public string Today(string key) => OnDay(Day, key);

        /// <summary>The same for any day.</summary>
        public static string OnDay(int day, string key) => "d" + day.ToString(CultureInfo.InvariantCulture) + ":" + key;

        /// <summary>The company's own business is with its bank; everything else is a resort's.</summary>
        int OwnerOf(LedgerSource source) => source.Kind == LedgerSourceKind.Bank ? 0 : Resort;

        /// <summary>The first resort's keys stay as they are, so that they read "d3:ticket:17"; a second one's become "r2:d3:ticket:17".</summary>
        static string KeyOf(int resort, string key) => resort <= FirstResort ? key : "r" + resort.ToString(CultureInfo.InvariantCulture) + ":" + key;

        /// <summary>The posting of an event of this resort, or of the company.</summary>
        public LedgerEntry Find(string key)
        {
            if (key == null) return null;
            if (_byKey.TryGetValue(KeyOf(Resort, key), out var e)) return e;
            return Resort > FirstResort && _byKey.TryGetValue(key, out e) && e.Resort == 0 ? e : null;
        }

        /// <summary>
        /// Records <paramref name="cents"/> under <paramref name="category"/>. With a <paramref name="key"/> already in the ledger
        /// nothing changes and the result is false; without one the entry gets its own. Nothing is recorded for zero cents (true:
        /// there is nothing to post).
        /// </summary>
        public bool Post(LedgerCategory category, long cents, LedgerSource source, string description, string key = null, double? seconds = null)
        {
            if (cents < 0) throw new ArgumentOutOfRangeException(nameof(cents), cents, "Use a positive amount: the category says which way it goes.");
            int resort = OwnerOf(source);
            if (key != null && _byKey.ContainsKey(KeyOf(resort, key)))
            {
                DuplicatesRefused++;
                return false;
            }

            if (cents == 0) return true;
            var entry = Add(category, cents, source, description, key != null ? KeyOf(resort, key) : null, Day, seconds ?? Seconds, 0, resort);
            Posted?.Invoke(entry); // not in one: without a listener nothing would be added
            return true;
        }

        /// <summary>Takes back the entry posted as <paramref name="key"/> with an equal and opposite one linked to it; false when there is none or it was taken back already.</summary>
        public bool Reverse(string key, string reason)
        {
            var entry = Find(key);
            if (entry == null || entry.Reverses != 0) return false;
            string back = KeyOf(entry.Resort, "reverse:" + key);
            if (_byKey.ContainsKey(back))
            {
                DuplicatesRefused++;
                return false;
            }

            var taken = Add(entry.Category, -entry.Cents, entry.Source, "Reversal of #" + entry.Number.ToString(CultureInfo.InvariantCulture) + ": " + reason, back, Day, Seconds, entry.Number, entry.Resort);
            Posted?.Invoke(taken);
            return true;
        }

        LedgerEntry Add(LedgerCategory category, long cents, LedgerSource source, string description, string key, int day, double seconds, int reverses, int resort)
        {
            int number = _entries.Count + 1;
            key ??= "#" + number.ToString(CultureInfo.InvariantCulture);
            long cash = cents * LedgerCategories.CashSign(category), profit = cents * LedgerCategories.ProfitSign(category);
            CashCents = checked(CashCents + cash);
            ProfitCents = checked(ProfitCents + profit);
            if (cash > 0) CashInCents += cash;
            else CashOutCents -= cash;
            _accounts[(int)LedgerCategories.Account(category)] += cash - profit;
            if (LedgerCategories.Account(category) == LedgerAccount.Assets)
            {
                _book.TryGetValue((resort, source), out long book);
                _book[(resort, source)] = book - (cash - profit);
            }

            var entry = new LedgerEntry(number, key, day, seconds, category, source, description ?? "", cents, CashCents, reverses, resort);
            _entries.Add(entry);
            _byKey.Add(key, entry);
            return entry;
        }

        /// <summary>
        /// Reconciles the ledger from its entries alone: cash = opening cash + every cash change, the balances after each entry
        /// follow one another, keys are unique, and opening cash + profit = cash + assets + food − passes owed − debt. Null when
        /// all holds, else what does not.
        /// </summary>
        public string Check()
        {
            long cash = OpeningCents, profit = 0, accounts = 0;
            var keys = new HashSet<string>();
            int day = 1;
            foreach (var e in _entries)
            {
                cash += e.CashCents;
                profit += e.ProfitCents;
                accounts += e.CashCents - e.ProfitCents;
                if (!keys.Add(e.Key)) return "key " + e.Key + " is in the ledger twice";
                if (e.BalanceAfterCents != cash) return "the balance after #" + e.Number + " is " + Money.Format(e.BalanceAfterCents) + ", its entries add up to " + Money.Format(cash);
                if (e.Day < day) return "#" + e.Number + " goes back to day " + e.Day;
                day = e.Day;
            }

            if (cash != CashCents) return "cash is " + Money.Format(CashCents) + ", the entries add up to " + Money.Format(cash);
            if (profit != ProfitCents) return "profit is " + Money.Format(ProfitCents) + ", the entries add up to " + Money.Format(profit);
            if (_accounts[(int)LedgerAccount.None] != 0) return "cash and profit differ by " + Money.Format(_accounts[0]) + " with nothing held or owed for it";
            if (accounts != -AssetsCents - FoodStockCents + DeferredPassCents + DebtCents) return "what is held and owed does not explain the difference between cash and profit";
            if (OpeningCents + ProfitCents != CashCents + AssetsCents + FoodStockCents - DeferredPassCents - DebtCents) return "the balance sheet does not balance";
            return null;
        }
    }
}
