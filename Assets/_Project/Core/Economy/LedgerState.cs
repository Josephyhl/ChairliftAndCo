using System;
using System.Text;

namespace ChairliftCo.Core.Economy
{
    /// <summary>
    /// The whole ledger in columns, one row an entry (Step 12.4). Balances, sums and book values are not here: they follow from the
    /// entries.
    /// </summary>
    [Serializable]
    public sealed class LedgerState
    {
        public long OpeningCents;
        public int Day;
        public double Seconds;
        public int DuplicatesRefused;

        public int[] Days, Sources, Reverses, Resorts;
        public string[] SourceNames, Descriptions;
        public byte[] Categories, SourceKinds;
        public double[] At;
        public long[] Cents;

        /// <summary>The keys one after another, each ended by a zero; empty where the entry has none but its number.</summary>
        public byte[] Keys;
    }

    /// <summary>What a ledger is at one moment. Entries never change, so taking them is one copied list; the columns can be made on any thread.</summary>
    public sealed class LedgerSnapshot
    {
        internal long OpeningCents;
        internal int Day, DuplicatesRefused;
        internal double Seconds;
        internal LedgerEntry[] Entries;

        public LedgerState ToState()
        {
            int n = Entries.Length;
            var s = new LedgerState
            {
                OpeningCents = OpeningCents,
                Day = Day,
                Seconds = Seconds,
                DuplicatesRefused = DuplicatesRefused,
                Days = new int[n], Sources = new int[n], Reverses = new int[n], Resorts = new int[n], SourceNames = new string[n], Descriptions = new string[n],
                Categories = new byte[n], SourceKinds = new byte[n], At = new double[n], Cents = new long[n],
            };

            var keys = new StringBuilder(n * 16);
            for (int i = 0; i < n; i++)
            {
                var e = Entries[i];
                s.Days[i] = e.Day;
                s.At[i] = e.Seconds;
                s.Categories[i] = (byte)e.Category;
                s.SourceKinds[i] = (byte)e.Source.Kind;
                s.Sources[i] = e.Source.Id;
                s.SourceNames[i] = e.Source.Name;
                s.Descriptions[i] = e.Description;
                s.Cents[i] = e.Cents;
                s.Reverses[i] = e.Reverses;
                s.Resorts[i] = e.Resort;
                if (e.Key[0] != '#') keys.Append(e.Key);
                keys.Append('\0');
            }

            s.Keys = Encoding.UTF8.GetBytes(keys.ToString());
            return s;
        }
    }

    public sealed partial class Ledger
    {
        public LedgerSnapshot Capture() => new LedgerSnapshot { OpeningCents = OpeningCents, Day = Day, Seconds = Seconds, DuplicatesRefused = DuplicatesRefused, Entries = _entries.ToArray() };

        /// <summary>
        /// Writes the saved entries into this ledger, which must not have any yet, with nothing posted to anyone: they were paid when they
        /// happened. Throws when they could not have come from a ledger.
        /// </summary>
        public void Restore(LedgerState s)
        {
            if (_entries.Count > 0) throw new InvalidOperationException("The ledger has entries already.");
            int n = s.Days.Length;
            foreach (int length in new[] { s.Sources.Length, s.SourceNames.Length, s.Descriptions.Length, s.Reverses.Length, s.Resorts.Length, s.Categories.Length, s.SourceKinds.Length, s.At.Length, s.Cents.Length })
                if (length != n) throw new ArgumentException("The ledger's columns differ in length.");

            CashCents = OpeningCents = s.OpeningCents;
            int from = 0, day = 1;
            for (int i = 0; i < n; i++)
            {
                int to = Array.IndexOf(s.Keys, (byte)0, from);
                if (to < 0) throw new ArgumentException("Entry " + (i + 1) + " has no key.");
                string key = to > from ? Encoding.UTF8.GetString(s.Keys, from, to - from) : null;
                from = to + 1;
                if (s.Categories[i] >= LedgerCategories.Count || s.SourceKinds[i] > (int)LedgerSourceKind.Snowcat) throw new ArgumentException("Entry " + (i + 1) + " is of no known kind.");
                if (s.Days[i] < day || s.Days[i] > s.Day || s.Resorts[i] < 0 || s.Cents[i] == 0) throw new ArgumentException("Entry " + (i + 1) + " cannot follow the one before.");
                if (key != null && _byKey.ContainsKey(key)) throw new ArgumentException("Entry " + (i + 1) + " is in the ledger twice.");
                day = s.Days[i];
                var source = new LedgerSource((LedgerSourceKind)s.SourceKinds[i], s.Sources[i], s.SourceNames[i]);
                Add((LedgerCategory)s.Categories[i], s.Cents[i], source, s.Descriptions[i], key, day, s.At[i], s.Reverses[i], s.Resorts[i]);
            }

            Day = s.Day;
            Seconds = s.Seconds;
            DuplicatesRefused = s.DuplicatesRefused;
        }
    }
}
