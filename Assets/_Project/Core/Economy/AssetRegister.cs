using System;
using System.Collections.Generic;
using System.Globalization;

namespace ChairliftCo.Core.Economy
{
    /// <summary>
    /// What the resort built and what it is still worth (Step 8.8): every construction and upgrade in the ledger loses an equal
    /// part of its price each day over its useful life, an expense without cash (the cash went out when it was built). What is
    /// demolished is written off at once, less what it was sold for (Step 8.10). Inherited assets came free, so they are not here and lose nothing. The register
    /// reads the ledger, so an investment is in it exactly when it was paid.
    /// </summary>
    public sealed partial class AssetRegister
    {
        sealed class Asset
        {
            public LedgerSource Source;
            public int Entry;
            public long Cost, Written;
            public int LifeDays, Days;
        }

        readonly List<Asset> _assets = new List<Asset>();
        int _read, _day;

        /// <summary>Investments still standing or not yet written off.</summary>
        public int Count => _assets.Count;

        /// <summary>What everything built is still worth, cents: always the ledger's <see cref="Ledger.AssetsCents"/>.</summary>
        public long BookCents
        {
            get
            {
                long sum = 0;
                foreach (var a in _assets) sum += a.Cost - a.Written;
                return sum;
            }
        }

        /// <summary>Takes in what the ledger recorded since the last time.</summary>
        public void Read(Ledger ledger, EconomySettings economy)
        {
            for (; _read < ledger.Entries.Count; _read++)
            {
                var e = ledger.Entries[_read];
                if (e.Resort != ledger.Resort) continue; // another resort's keep its own register
                if (e.Category == LedgerCategory.AssetSales)
                {
                    long left = e.Cents;
                    foreach (var a in _assets)
                        if (a.Source.Equals(e.Source))
                        {
                            long part = Math.Min(left, a.Cost - a.Written);
                            a.Written += part;
                            left -= part;
                        }

                    continue;
                }

                if (e.Category != LedgerCategory.Construction && e.Category != LedgerCategory.Upgrades) continue;
                if (e.Reverses != 0) _assets.RemoveAll(a => a.Entry == e.Reverses);
                else _assets.Add(new Asset { Source = e.Source, Entry = e.Number, Cost = e.Cents, LifeDays = economy.LifeDaysOf(e.Source.Kind) });
            }
        }

        /// <summary>
        /// Ends a day: posts the day's depreciation of each building, lift and trail, one entry each, and writes off those that
        /// no longer stand. Once a day; a second call the same day does nothing.
        /// </summary>
        public void CloseDay(Ledger ledger, EconomySettings economy, Func<LedgerSource, bool> stands, double seconds)
        {
            Read(ledger, economy);
            if (_day >= ledger.Day) return;
            _day = ledger.Day;
            var worn = new List<(LedgerSource source, long cents, bool gone)>();
            foreach (var a in _assets)
            {
                bool gone = !stands(a.Source);
                a.Days = gone ? a.LifeDays : Math.Min(a.Days + 1, a.LifeDays);
                long part = checked(a.Cost * a.Days / a.LifeDays) - a.Written; // cumulative, so the parts add up to the price
                a.Written += part;
                int i = worn.FindIndex(w => w.source.Equals(a.Source));
                if (i < 0) worn.Add((a.Source, part, gone));
                else worn[i] = (a.Source, worn[i].cents + part, gone);
            }

            _assets.RemoveAll(a => a.Written >= a.Cost);
            foreach (var w in worn)
                ledger.Post(LedgerCategory.Depreciation, w.cents, w.source, w.source.Name + (w.gone ? ": demolished, written off" : ": the day's wear"),
                    ledger.Today(string.Format(CultureInfo.InvariantCulture, "depreciation:{0}:{1}", w.source.Kind, w.source.Id)), seconds);
        }
    }
}
