using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ChairliftCo.Core.Languages
{
    /// <summary>
    /// What the game says, in the language the player has chosen (D128). The English words stand in the code where they are said,
    /// and in another language they are looked up by them: <c>T("Reset all")</c>, <c>T("{0} for {1}", lift, price)</c>.
    /// <para>
    /// The language is a matter of showing things only. Nothing that is computed or saved depends on it: what the simulation writes
    /// down for later (what guests remember, the entries of the books, the names of lifts and buildings) stays English in the game
    /// and in its saves, and is put into the player's language where it is shown, by <see cref="Retell"/> and <see cref="Named"/>.
    /// So a save can be played in either language, and changing it changes no result.
    /// </para>
    /// </summary>
    public static class Speech
    {
        /// <summary>What stands behind this sign in an English text tells two meanings of the same words apart, and is never shown: <c>T("Open|a lift")</c>.</summary>
        const char Hint = '|';

        /// <summary>The words of the language, by the English ones; null while the game speaks English.</summary>
        static volatile Dictionary<string, string> s_words;

        static readonly ConcurrentDictionary<string, Piece[]> s_templates = new ConcurrentDictionary<string, Piece[]>();

        /// <summary>Called with an English text that has no words in the language of the moment: for the tests that look for gaps.</summary>
        public static Action<string> Missing;

        /// <summary>The language of the moment.</summary>
        public static Language Spoken { get; private set; }

        public static bool IsChinese => Spoken == Language.SimplifiedChinese;

        /// <summary>From now on everything is said in this language. What stands on the screen already has to be put there again.</summary>
        public static void Speak(Language language)
        {
            Spoken = language;
            s_words = language == Language.SimplifiedChinese ? Chinese.Words : null;
        }

        /// <summary>These words in the player's language.</summary>
        public static string T(string english)
        {
            var words = s_words;
            if (words == null || string.IsNullOrEmpty(english)) return Plain(english);
            if (words.TryGetValue(english, out string said)) return said;
            Missing?.Invoke(english);
            return Plain(english);
        }

        /// <summary>This sentence in the player's language, with something in the places of {0}, {1} and so on. Numbers are written the same way on every computer.</summary>
        public static string T(string english, params object[] args)
        {
            string template = T(english);
            return s_words == null ? string.Format(CultureInfo.InvariantCulture, template, args) : Fill(template, args);
        }

        /// <summary>
        /// "3 guests" in the player's language, from the English for one and for many ("run|skied": a hint as in <see cref="T(string)"/>).
        /// <paramref name="number"/> is the number as it is written.
        /// </summary>
        public static string Counted(long n, string number, string one, string many = null) =>
            s_words == null ? number + " " + (n == 1 ? Plain(one) : many ?? Plain(one) + "s") : T("{0} " + one, number);

        /// <summary>The name of a lift or a building in the player's language when it is one the game gave it; a name of the player's own stays as it is.</summary>
        public static string Named(string name) => s_words == null || string.IsNullOrEmpty(name) ? name : Chinese.NameOf(name) ?? name;

        /// <summary>
        /// Something the simulation has written down, in the player's language: what a guest remembers, why somebody left, an entry
        /// of the books. What is not known comes back as it is.
        /// </summary>
        public static string Retell(string written) => s_words == null || string.IsNullOrEmpty(written) ? written : Chinese.Retell(written);

        /// <summary>Sentences one after the other, those that are empty left out: with a space between them, but not in Chinese.</summary>
        public static string Together(params string[] sentences)
        {
            string text = "";
            foreach (string sentence in sentences)
                if (!string.IsNullOrEmpty(sentence)) text += text.Length == 0 || IsChinese ? sentence : " " + sentence;
            return text;
        }

        /// <summary>"Fox Run, Lookout": things of a kind one after the other.</summary>
        public static string InARow(IEnumerable<string> things) => string.Join(IsChinese ? "、" : ", ", things);

        /// <summary>"No line for tickets, 40 meals left": parts of one sentence.</summary>
        public static string Clauses(IEnumerable<string> parts) => string.Join(IsChinese ? "，" : ", ", parts);

        static string Plain(string english)
        {
            int hint = english == null ? -1 : english.IndexOf(Hint);
            return hint < 0 ? english : english.Substring(0, hint);
        }

        // ---- Filling a sentence ----

        /// <summary>A piece of a sentence: words, or the place of something.</summary>
        readonly struct Piece
        {
            public readonly string Words, Format;
            public readonly int Index;

            public Piece(string words)
            {
                (Words, Format, Index) = (words, null, -1);
            }

            public Piece(int index, string format)
            {
                (Words, Format, Index) = (null, format, index);
            }
        }

        /// <summary>The space between a number and what it counts: no line ends there.</summary>
        internal const char Tie = '\u00A0';

        /// <summary>
        /// Puts things in their places in a Chinese sentence, and a space where Chinese signs would touch letters or digits, as is
        /// usual on a screen: the sentences are written without them, because what comes into them can be either. A date in the middle
        /// of a sentence is written without its own ("11月28日周六开门").
        /// </summary>
        internal static string Fill(string template, params object[] args)
        {
            var text = new StringBuilder();
            bool filled = false;
            var pieces = s_templates.GetOrAdd(template, Cut);
            for (int i = 0; i < pieces.Length; i++)
            {
                var piece = pieces[i];
                bool fills = piece.Index >= 0;
                string part = piece.Words;
                if (fills)
                {
                    object arg = piece.Index < args.Length ? args[piece.Index] : null;
                    part = arg is IFormattable f ? f.ToString(piece.Format, CultureInfo.InvariantCulture) : arg?.ToString();
                }

                if (string.IsNullOrEmpty(part)) continue;
                char before = text.Length > 0 ? text[text.Length - 1] : ' ', after = i + 1 < pieces.Length && pieces[i + 1].Index < 0 ? pieces[i + 1].Words[0] : ' ';
                if (fills && (IsHan(before) || IsHan(after))) part = part.Replace(Dates.Gap, Dates.Gap.Replace(" ", ""));
                if ((fills || filled) && text.Length > 0 && NeedsSpace(before, part)) text.Append(IsHan(part[0]) ? Tie : ' ');
                text.Append(part);
                filled = fills;
            }

            return text.ToString();
        }

        /// <summary>A Chinese text of the tables with what a number counts tied to it ("24 小时").</summary>
        internal static string Tied(string text)
        {
            StringBuilder tied = null;
            for (int i = 1; i + 1 < text.Length; i++)
                if (text[i] == ' ' && IsHan(text[i + 1]) && !IsHan(text[i - 1])) (tied ??= new StringBuilder(text))[i] = Tie;
            return tied?.ToString() ?? text;
        }

        static Piece[] Cut(string template)
        {
            var pieces = new List<Piece>();
            var words = new StringBuilder();
            for (int i = 0; i < template.Length; i++)
            {
                char c = template[i];
                bool twice = i + 1 < template.Length && template[i + 1] == c;
                if ((c == '{' || c == '}') && twice)
                {
                    words.Append(c);
                    i++;
                    continue;
                }

                int end = c == '{' ? template.IndexOf('}', i) : -1;
                if (end < 0)
                {
                    words.Append(c);
                    continue;
                }

                if (words.Length > 0) pieces.Add(new Piece(words.ToString()));
                words.Clear();
                string place = template.Substring(i + 1, end - i - 1);
                int colon = place.IndexOf(':');
                pieces.Add(new Piece(int.Parse(colon < 0 ? place : place.Substring(0, colon), CultureInfo.InvariantCulture), colon < 0 ? null : place.Substring(colon + 1)));
                i = end;
            }

            if (words.Length > 0) pieces.Add(new Piece(words.ToString()));
            return pieces.ToArray();
        }

        /// <summary>Whether a space belongs between what ends with <paramref name="left"/> and <paramref name="right"/>. None before a date or an amount written in one ("11月28日").</summary>
        internal static bool NeedsSpace(char left, string right)
        {
            char first = right[0];
            if (IsHan(first)) return char.IsLetterOrDigit(left) && !IsHan(left) || left == '%' || left == '°' || left == '²' || left == '³';
            if (!IsHan(left)) return false;
            if (!char.IsDigit(first)) return char.IsLetter(first) || first == '$' || first == '+' || first == '−' || first == '~' || first == '×';
            int i = 0;
            while (i < right.Length && (char.IsDigit(right[i]) || right[i] == '.' || right[i] == ',')) i++;
            return i == right.Length || !IsHan(right[i]);
        }

        internal static bool IsHan(char c) => c >= '\u4E00' && c <= '\u9FFF' || c >= '\u3400' && c <= '\u4DBF';
    }
}
