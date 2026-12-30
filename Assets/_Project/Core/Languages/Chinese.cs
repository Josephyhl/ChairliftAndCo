using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ChairliftCo.Core.Snow;

namespace ChairliftCo.Core.Languages
{
    /// <summary>
    /// The game in Simplified Chinese (D128): written as a Chinese game would say it, not word by word. The texts stand in pairs,
    /// the English one and the Chinese one, in a file for each part of the game.
    /// <para>
    /// In a Chinese sentence no space is written beside a place to be filled ("关闭{0}后"): <see cref="Speech.Fill"/> puts one
    /// where it belongs. A place that only holds an English ending ("guest{1}") is left out.
    /// </para>
    /// <para>
    /// The names of trails and what stands on their signs stay English, as the owner wishes; the names the game gives to lifts and
    /// buildings are Chinese where they are shown.
    /// </para>
    /// <para>
    /// What the simulation writes down is known by the shape of its sentences, and what stands in their places is put into Chinese in
    /// the same way. A place says what may stand in it when that matters: {0:n} a number; {0:name} the name of a trail, which stays
    /// as it is, and {0:names} the same with as much of the sentence as fits (several of them, or one with "to" in it); {0:word} a
    /// word of the game's own, like the kind of a lift.
    /// </para>
    /// </summary>
    public static class Chinese
    {
        /// <summary>Every table of texts, by the part of the game it belongs to.</summary>
        public static IReadOnlyList<(string Part, string[] Pairs)> Tables { get; } = new[]
        {
            ("common words", ChineseCommon.Pairs),
            ("title and menus", ChineseMenus.Pairs),
            ("head-up display", ChineseHud.Pairs),
            ("kinds and conditions", ChineseWords.Pairs),
            ("cards", ChineseCards.Pairs),
            ("guests and days", ChineseGuests.Pairs),
            ("money", ChineseMoney.Pairs),
            ("resort", ChineseResort.Pairs),
            ("winter", ChineseWinter.Pairs),
            ("snow", ChineseSnow.Pairs),
            ("map", ChineseMap.Pairs),
            ("building checks", ChineseChecks.Pairs),
            ("whereabouts", ChineseWhereabouts.Pairs),
            ("broken saves", ChineseSaves.Pairs),
        };

        /// <summary>What the simulation writes down in English and <see cref="Speech.Retell"/> says in Chinese: whole sentences, and those with places in the order in which they are tried.</summary>
        public static IReadOnlyList<(string Part, string[] Pairs)> Written { get; } = new[]
        {
            ("memories", ChineseMemories.Pairs),
            ("files", ChineseFiles.Pairs),
        };

        static readonly Lazy<Dictionary<string, string>> s_words = new Lazy<Dictionary<string, string>>(() => Gather(Tables, _ => true));
        static readonly Lazy<Dictionary<string, string>> s_whole = new Lazy<Dictionary<string, string>>(() => Gather(Written, english => english.IndexOf('{') < 0));
        static readonly Lazy<List<Pattern>> s_patterns = new Lazy<List<Pattern>>(Patterns);
        static readonly ConcurrentDictionary<string, string> s_retold = new ConcurrentDictionary<string, string>();

        /// <summary>So many different sentences are kept once they have been put into Chinese; guests remember many more than are ever looked at.</summary>
        const int MostRetold = 4000;

        internal static Dictionary<string, string> Words => s_words.Value;

        static Dictionary<string, string> Gather(IReadOnlyList<(string Part, string[] Pairs)> tables, Predicate<string> belongs)
        {
            var words = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (part, pairs) in tables)
                for (int i = 0; i + 1 < pairs.Length; i += 2)
                    if (belongs(pairs[i]) && !words.TryAdd(pairs[i], Speech.Tied(pairs[i + 1]))) throw new InvalidOperationException("Said twice, the second time among the " + part + ": " + pairs[i]);
            return words;
        }

        /// <summary>Every Chinese sign that stands in the game's own texts, once: for the font to make ready.</summary>
        public static string Signs()
        {
            var signs = new HashSet<char>();
            void Gather(IEnumerable<string> texts)
            {
                foreach (string text in texts)
                    foreach (char c in text)
                        if (c > '\u2E7F') signs.Add(c);
            }

            foreach (var (_, pairs) in Tables) Gather(pairs);
            foreach (var (_, pairs) in Written) Gather(pairs);
            foreach (var names in new[] { ChineseNames.Given, ChineseNames.Numbered, ChineseNames.First, ChineseNames.Last }) Gather(names);
            Gather(new[] { Dates.Signs });
            var all = new char[signs.Count];
            signs.CopyTo(all);
            Array.Sort(all);
            return new string(all);
        }

        // ---- Names ----

        /// <summary>The Chinese name of a lift or a building that has the name the game gave it, or null.</summary>
        internal static string NameOf(string name)
        {
            var given = ChineseNames.Given;
            for (int i = 0; i < given.Length; i += 2)
                if (given[i] == name) return given[i + 1];

            int space = name.LastIndexOf(' ');
            if (space <= 0 || !int.TryParse(name.Substring(space + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int number)) return null;
            var numbered = ChineseNames.Numbered;
            for (int i = 0; i < numbered.Length; i += 2)
                if (string.CompareOrdinal(numbered[i], 0, name, 0, space) == 0 && numbered[i].Length == space) return Speech.Fill(numbered[i + 1], number);
            return null;
        }

        // ---- What the simulation wrote down ----

        /// <summary>What may stand in a place of a written sentence.</summary>
        enum Place
        {
            Anything,
            Number,
            Name,
            Word,
        }

        /// <summary>A sentence the simulation writes, with the places it fills in, and the Chinese for it.</summary>
        readonly struct Pattern
        {
            public readonly string Beginning, Said;
            public readonly Regex Shape;
            public readonly (int Index, Place Kind)[] Places;

            public Pattern(string english, string said)
            {
                Said = said;
                var shape = new StringBuilder("^");
                var places = new List<(int, Place)>();
                int at = 0, first = english.IndexOf('{');
                Beginning = english.Substring(0, first);
                while (at < english.Length)
                {
                    int open = english.IndexOf('{', at);
                    shape.Append(Regex.Escape(open < 0 ? english.Substring(at) : english.Substring(at, open - at)));
                    if (open < 0) break;
                    int close = english.IndexOf('}', open);
                    string place = english.Substring(open + 1, close - open - 1);
                    int colon = place.IndexOf(':');
                    string kind = colon < 0 ? "" : place.Substring(colon + 1);
                    places.Add((int.Parse(colon < 0 ? place : place.Substring(0, colon), CultureInfo.InvariantCulture),
                        kind == "n" ? Place.Number : kind == "word" ? Place.Word : kind.Length > 0 ? Place.Name : Place.Anything));
                    shape.Append(kind == "n" ? @"([\d.,]+)" : kind == "names" ? "(.+)" : "(.+?)");
                    at = close + 1;
                }

                Shape = new Regex(shape.Append('$').ToString(), RegexOptions.CultureInvariant);
                Places = places.ToArray();
            }
        }

        static List<Pattern> Patterns()
        {
            var patterns = new List<Pattern>();
            foreach (var (_, pairs) in Written)
                for (int i = 0; i + 1 < pairs.Length; i += 2)
                    if (pairs[i].IndexOf('{') >= 0) patterns.Add(new Pattern(pairs[i], pairs[i + 1]));
            return patterns;
        }

        /// <summary>
        /// A sentence of the simulation in Chinese: it is known as it stands, it is a name, or it has the shape of one that is known
        /// and what stands in its places is put into Chinese in the same way. Otherwise it comes back as it is.
        /// </summary>
        internal static string Retell(string written)
        {
            if (s_retold.TryGetValue(written, out string known)) return known;
            string said = s_whole.Value.TryGetValue(written, out string whole) ? whole : NameOf(written) ?? Shaped(written) ?? written;
            if (s_retold.Count >= MostRetold) s_retold.Clear();
            s_retold[written] = said;
            return said;
        }

        static string Shaped(string written)
        {
            foreach (var pattern in s_patterns.Value)
            {
                if (!written.StartsWith(pattern.Beginning, StringComparison.Ordinal)) continue;
                var match = pattern.Shape.Match(written);
                if (!match.Success) continue;
                int most = 0;
                foreach (var place in pattern.Places) most = Math.Max(most, place.Index);
                var parts = new object[most + 1];
                for (int i = 0; i < pattern.Places.Length; i++) parts[pattern.Places[i].Index] = Part(match.Groups[i + 1].Value, pattern.Places[i].Kind);
                return Speech.Fill(pattern.Said, parts);
            }

            return null;
        }

        static string Part(string written, Place kind) => kind switch
        {
            Place.Number => written.Length > 1 && written[0] == '0' && char.IsDigit(written[1]) ? written.Substring(1) : written, // "1 h 05 min"
            Place.Name => written == Snowmaking.GivenUp ? Retell(written) : written,
            Place.Word => Speech.T(written),
            _ => Retell(written),
        };
    }
}
