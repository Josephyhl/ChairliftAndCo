using System;
using System.Collections.Generic;

namespace ChairliftCo.Core.Economy
{
    /// <summary>What one part of the resort earned and cost over a period (Step 8.9), cents.</summary>
    public sealed class SegmentResult
    {
        internal SegmentResult(string name, LedgerSource? facility)
        {
            Name = name;
            Facility = facility;
        }

        public string Name { get; }

        /// <summary>The building it is, or null for the skiing itself and the resort's overhead.</summary>
        public LedgerSource? Facility { get; }

        public long RevenueCents { get; internal set; }
        public long ExpenseCents { get; internal set; }
        public long ResultCents => RevenueCents - ExpenseCents;

        /// <summary>Day tickets sold at this building: they pay for the skiing, and count there.</summary>
        public long TicketCents { get; internal set; }

        /// <summary>The name, with the tickets sold there.</summary>
        public string Label => TicketCents > 0 ? Name + " (besides " + Money.Format(TicketCents) + " of day tickets)" : Name;
    }

    /// <summary>What a row of a report is, so a screen can set it out.</summary>
    public enum ReportRowKind
    {
        Heading,
        Item,
        Total,
    }

    /// <summary>One row of a report: a name and an amount (cents; none for a heading).</summary>
    public readonly struct ReportRow
    {
        public ReportRow(ReportRowKind kind, string label, long cents = 0)
        {
            Kind = kind;
            Label = label;
            Cents = cents;
        }

        public ReportRowKind Kind { get; }
        public string Label { get; }
        public long Cents { get; }
        public override string ToString() => Kind == ReportRowKind.Heading ? Label : Label + " " + Money.Format(Cents);
    }

    /// <summary>
    /// The accounts of one or more operating days (Step 8.9, D92), read from the ledger and kept nowhere else: what was earned and
    /// spent by category and by part of the resort, what cash moved, and why the two differ. Operating profit is revenue less
    /// operating expenses; interest comes below it; building, food in stock, passes sold ahead and loans move cash only.
    /// </summary>
    public sealed class FinancialReport
    {
        readonly long[] _sums = new long[LedgerCategories.Count];
        readonly List<SegmentResult> _segments = new List<SegmentResult>();

        FinancialReport(int fromDay, int toDay)
        {
            FromDay = fromDay;
            ToDay = toDay;
        }

        public int FromDay { get; }
        public int ToDay { get; }

        /// <summary>Cash before the first and after the last posting of the period.</summary>
        public long OpeningCashCents { get; private set; }

        public long ClosingCashCents { get; private set; }

        /// <summary>All cash received and paid out.</summary>
        public long CashInCents { get; private set; }

        public long CashOutCents { get; private set; }
        public long NetCashCents => ClosingCashCents - OpeningCashCents;

        /// <summary>What was posted under a category, always positive but for reversals.</summary>
        public long Of(LedgerCategory category) => _sums[(int)category];

        public long Of(LedgerSection section)
        {
            long sum = 0;
            for (int i = 0; i < _sums.Length; i++)
                if (LedgerCategories.Section((LedgerCategory)i) == section)
                    sum += _sums[i];
            return sum;
        }

        public long RevenueCents => Of(LedgerSection.Revenue);
        public long ExpenseCents => Of(LedgerSection.OperatingExpense);
        public long OperatingProfitCents => RevenueCents - ExpenseCents;
        public long InterestCents => Of(LedgerSection.Financing);

        /// <summary>Operating profit less interest.</summary>
        public long NetResultCents => OperatingProfitCents - InterestCents;

        /// <summary>Spent on building and enlarging: no expense, it wears off as depreciation.</summary>
        public long CapitalCents => Of(LedgerSection.Capital);

        /// <summary>
        /// The skiing (tickets and passes less lifts, trails and their snow), each building (what it sold less what it cost), and the
        /// resort's overhead. Their results add up to the operating profit.
        /// </summary>
        public IReadOnlyList<SegmentResult> Segments => _segments;

        public const string SkiingName = "Skiing: tickets, passes, lifts and trails", OverheadName = "Resort overhead";

        /// <summary>Reads days <paramref name="fromDay"/> to <paramref name="toDay"/> from the ledger; a day still running as far as it has come.</summary>
        /// <param name="resort">One resort of the company alone (Step 12.10): its cash is then what it brought in and spent, from 0. Null for them all.</param>
        public static FinancialReport Of(Ledger ledger, int fromDay, int toDay, int? resort = null)
        {
            if (ledger == null) throw new ArgumentNullException(nameof(ledger));
            if (fromDay < 1 || toDay < fromDay) throw new ArgumentOutOfRangeException(nameof(toDay), toDay, "A report needs days from 1, in order.");
            var r = new FinancialReport(fromDay, toDay);
            var entries = ledger.Entries;
            int i = First(entries, fromDay);
            r.OpeningCashCents = r.ClosingCashCents = resort != null ? 0 : i > 0 ? entries[i - 1].BalanceAfterCents : ledger.OpeningCents;
            var skiing = new SegmentResult(SkiingName, null);
            var overhead = new SegmentResult(OverheadName, null);
            var buildings = new SortedDictionary<int, SegmentResult>();
            for (; i < entries.Count && entries[i].Day <= toDay; i++)
            {
                var e = entries[i];
                if (resort != null && e.Resort != resort) continue;
                r._sums[(int)e.Category] += e.Cents;
                if (e.CashCents > 0) r.CashInCents += e.CashCents;
                else r.CashOutCents -= e.CashCents;
                r.ClosingCashCents += e.CashCents;
                var section = LedgerCategories.Section(e.Category);
                if (section != LedgerSection.Revenue && section != LedgerSection.OperatingExpense) continue;
                SegmentResult part, building = null;
                if (e.Source.Kind == LedgerSourceKind.Facility && !buildings.TryGetValue(e.Source.Id, out building)) buildings[e.Source.Id] = building = new SegmentResult(e.Source.Name, e.Source);
                if (e.Category == LedgerCategory.Tickets && building != null) building.TicketCents += e.Cents;
                if (e.Category == LedgerCategory.Tickets || e.Category == LedgerCategory.Grooming || IsSkiing(e.Source.Kind)) part = skiing;
                else part = building ?? overhead;
                if (section == LedgerSection.Revenue) part.RevenueCents += e.Cents;
                else part.ExpenseCents += e.Cents;
            }

            r._segments.Add(skiing);
            r._segments.AddRange(buildings.Values);
            r._segments.Add(overhead);
            return r;
        }

        static bool IsSkiing(LedgerSourceKind kind) => kind == LedgerSourceKind.Passes || kind == LedgerSourceKind.Lift || kind == LedgerSourceKind.Trail || kind == LedgerSourceKind.Snowmaking || kind == LedgerSourceKind.Reservoir || kind == LedgerSourceKind.Snowcat;

        /// <summary>The first entry of <paramref name="day"/> or later (entries are in day order).</summary>
        static int First(IReadOnlyList<LedgerEntry> entries, int day)
        {
            int lo = 0, hi = entries.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (entries[mid].Day < day) lo = mid + 1;
                else hi = mid;
            }

            return lo;
        }

        /// <summary>Income and expenses by category, zero ones left out, down to the operating profit and the result after interest.</summary>
        public List<ReportRow> ProfitRows()
        {
            var rows = new List<ReportRow>();
            Section(rows, LedgerSection.Revenue, "Revenue", "Total revenue");
            Section(rows, LedgerSection.OperatingExpense, "Operating expenses", "Total operating expenses");
            rows.Add(new ReportRow(ReportRowKind.Total, "Operating profit", OperatingProfitCents));
            if (InterestCents != 0)
            {
                rows.Add(new ReportRow(ReportRowKind.Item, LedgerCategories.Name(LedgerCategory.Interest), InterestCents));
                rows.Add(new ReportRow(ReportRowKind.Total, "Result after interest", NetResultCents));
            }

            return rows;
        }

        void Section(List<ReportRow> rows, LedgerSection section, string heading, string total)
        {
            rows.Add(new ReportRow(ReportRowKind.Heading, heading));
            for (int i = 0; i < _sums.Length; i++)
                if (LedgerCategories.Section((LedgerCategory)i) == section && _sums[i] != 0)
                    rows.Add(new ReportRow(ReportRowKind.Item, LedgerCategories.Name((LedgerCategory)i), _sums[i]));
            rows.Add(new ReportRow(ReportRowKind.Total, total, Of(section)));
        }

        /// <summary>
        /// From profit to cash: what was earned or spent without cash moving, and what cash moved without being earned or spent.
        /// The items add up to the net cash flow.
        /// </summary>
        public List<ReportRow> CashRows()
        {
            var rows = new List<ReportRow>
            {
                new ReportRow(ReportRowKind.Heading, "From profit to cash"),
                new ReportRow(ReportRowKind.Item, "Operating profit", OperatingProfitCents),
            };
            void Item(string label, long cents)
            {
                if (cents != 0) rows.Add(new ReportRow(ReportRowKind.Item, label, cents));
            }

            Item("Depreciation: an expense, but no cash", Of(LedgerCategory.Depreciation));
            Item("Food used but bought before, or the reverse", Of(LedgerCategory.Ingredients) + Of(LedgerCategory.FoodWaste) - Of(LedgerCategory.FoodPurchase));
            Item("Season passes sold, earned later", Of(LedgerCategory.PassSales));
            Item("Season passes earned, paid before", -Of(LedgerCategory.PassRevenue));
            Item("Loan interest", -InterestCents);
            Item("Spent on building", -Of(LedgerCategory.Construction));
            Item("Spent on enlarging", -Of(LedgerCategory.Upgrades));
            Item("Buildings sold", Of(LedgerCategory.AssetSales));
            Item("Borrowed", Of(LedgerCategory.LoanDrawn));
            Item("Paid back", -Of(LedgerCategory.LoanRepaid));
            rows.Add(new ReportRow(ReportRowKind.Total, "Net cash flow", NetCashCents));
            return rows;
        }

        /// <summary>Whether the report agrees with itself: rows add up to totals, parts to the profit, profit and the other movements to the cash. Null, or what does not.</summary>
        public string Check()
        {
            long parts = 0, cash = 0;
            foreach (var s in _segments) parts += s.ResultCents;
            if (parts != OperatingProfitCents) return "the parts of the resort earned " + Money.Format(parts) + ", not " + Money.Format(OperatingProfitCents);
            foreach (var row in CashRows())
                if (row.Kind == ReportRowKind.Item)
                    cash += row.Cents;
            if (cash != NetCashCents) return "profit and cash movements add up to " + Money.Format(cash) + ", cash changed by " + Money.Format(NetCashCents);
            if (CashInCents - CashOutCents != NetCashCents) return "receipts less payments are not the change of cash";
            return null;
        }
    }
}
