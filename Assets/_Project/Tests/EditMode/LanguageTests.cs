using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ChairliftCo.Core.Buildings;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Guests;
using ChairliftCo.Core.Languages;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Seasons;
using ChairliftCo.Core.Snow;
using ChairliftCo.Core.Trails;
using ChairliftCo.Core.Weather;
using ChairliftCo.Runtime.Interface;
using NUnit.Framework;
using UnityEngine;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Tests.EditMode
{
    /// <summary>
    /// The game in Simplified Chinese (D128): every text it says has its Chinese, with the same things in it, and none is left over; what the simulation
    /// writes down in English is told in Chinese; and the language changes nothing that is computed or saved.
    /// </summary>
    public sealed class LanguageTests
    {
        const string Han = @"[\u4E00-\u9FFF]";

        /// <summary>The space between a number and what it counts, where no line ends.</summary>
        const char Tie = '\u00A0';

        /// <summary>A Chinese sentence with these things in it: one that is in no table is filled as it stands.</summary>
        static string Fill(string sentence, params object[] things) => T(sentence, things);

        [SetUp]
        public void Chinese() => Speak(Language.SimplifiedChinese);

        [TearDown]
        public void English() => Speak(Language.English);

        static IEnumerable<(string Part, string English, string Chinese)> Texts(IReadOnlyList<(string Part, string[] Pairs)> tables)
        {
            foreach (var (part, pairs) in tables)
                for (int i = 0; i < pairs.Length; i += 2) yield return (part, pairs[i], pairs[i + 1]);
        }

        static void None(IEnumerable<string> wrong, string what)
        {
            var all = wrong.ToList();
            Assert.IsEmpty(all, what + ":\n" + string.Join("\n", all.Take(60)));
        }

        // ---- The texts in the code ----

        /// <summary>What the game says by a name that comes from its data, not from a text in the code.</summary>
        static IEnumerable<string> FromData()
        {
            foreach (var lift in LiftPreset.All)
            {
                yield return lift.Name;
                yield return lift.RoleLabel;
                yield return "{0} " + lift.CarrierName;
            }

            foreach (var building in FacilityCatalog.All) yield return building.Name;
            foreach (var building in new EconomySettings().Facilities)
                foreach (var level in building.Levels) yield return level.Name + "|a building";
            foreach (var size in new SnowmakingSettings().Reservoirs) yield return size.Name + "|a building";
            foreach (DifficultyLevel level in Enum.GetValues(typeof(DifficultyLevel))) yield return TrailDifficulty.ShortName(level);
            foreach (var difficulty in DifficultyPreset.All)
            {
                yield return difficulty.Name;
                yield return difficulty.About;
            }

            foreach (var region in WorldRegion.All)
            {
                yield return region.Name;
                yield return region.WorldName;
                yield return region.About;
                foreach (string line in region.StartsWith) yield return line;
            }

            yield return new ResortRegion().Name;
            foreach (var holiday in new DemandCalendar().Holidays) yield return holiday.Name;
            foreach (DayOfWeek day in Enum.GetValues(typeof(DayOfWeek))) yield return day.ToString();
            foreach (LedgerCategory category in Enum.GetValues(typeof(LedgerCategory))) yield return LedgerCategories.Name(category);
            foreach (GuestState state in Enum.GetValues(typeof(GuestState))) yield return state.ToString().ToLowerInvariant() + "|a guest";
            for (int degrees = 0; degrees < 360; degrees += 45) yield return FacilityFootprint.Compass(degrees) + "|a direction";
        }

        /// <summary>Every text the code says: T("…") and what is counted, "{0} guest".</summary>
        static Dictionary<string, string> FromCode()
        {
            var said = new Dictionary<string, string>();
            var literal = new Regex("\"((?:[^\"\\\\]|\\\\.)*)\"");
            foreach (var (file, code) in Code())
            {
                foreach (Match m in Regex.Matches(code, @"(?<![\w.])T\(" + literal)) said.TryAdd(Read(m.Groups[1].Value), file);
                foreach (Match m in Regex.Matches(code, @"(?<!\w)(?:Kit\.Count|Counted)\("))
                {
                    // The first text among the arguments themselves is the English for one of them.
                    int depth = 1;
                    for (int i = m.Index + m.Length; i < code.Length && depth > 0; i++)
                    {
                        if (code[i] == '"')
                        {
                            var text = literal.Match(code, i);
                            i += text.Length - 1;
                            if (depth != 1) continue;
                            if (char.IsLower(text.Groups[1].Value[0])) said.TryAdd("{0} " + text.Groups[1].Value, file);
                            break;
                        }

                        if (code[i] == '\'') i += code[i + 1] == '\\' ? 3 : 2;
                        else if (code[i] == '(' || code[i] == '[' || code[i] == '{') depth++;
                        else if (code[i] == ')' || code[i] == ']' || code[i] == '}') depth--;
                    }
                }
            }

            return said;
        }

        static IEnumerable<(string File, string Code)> Code()
        {
            string project = Path.Combine(Application.dataPath, "_Project");
            foreach (string part in new[] { "Core", "Runtime" })
                foreach (string file in Directory.GetFiles(Path.Combine(project, part), "*.cs", SearchOption.AllDirectories))
                {
                    string name = file.Substring(project.Length + 1).Replace('\\', '/');
                    if (!name.StartsWith("Core/Languages/")) yield return (name, Regex.Replace(File.ReadAllText(file), @"(?m)^\s*///.*$", ""));
                }
        }

        static string Read(string literal) => Regex.Replace(literal, @"\\(.)", m => m.Groups[1].Value == "n" ? "\n" : m.Groups[1].Value);

        [Test]
        public void EveryText_HasItsChinese()
        {
            var chinese = new HashSet<string>(Texts(Core.Languages.Chinese.Tables).Select(t => t.English));
            None(FromCode().Where(s => !chinese.Contains(s.Key)).Select(s => s.Value + ": " + s.Key), "said in the code and not in Chinese");
            None(FromData().Where(s => !chinese.Contains(s)), "named in the data and not in Chinese");
        }

        [Test]
        public void NoChinese_IsLeftOver()
        {
            var said = new HashSet<string>(FromCode().Keys.Concat(FromData()));
            string code = string.Concat(Code().Select(c => c.Code));
            // Some are chosen among several before they are said: those stand in the code as they are.
            None(Texts(Core.Languages.Chinese.Tables).Where(t => !said.Contains(t.English) && !code.Contains("\"" + Regex.Replace(t.English, @"\|.*$", "").Replace("\n", "\\n") + "\"")).Select(t => t.Part + ": " + t.English), "in Chinese and never said");
        }

        // ---- The texts themselves ----

        [Test]
        public void AChineseText_HasTheSameInIt()
        {
            var wrong = new List<string>();
            foreach (var (part, english, chinese) in Texts(Core.Languages.Chinese.Tables).Concat(Texts(Core.Languages.Chinese.Written)))
            {
                bool written = Core.Languages.Chinese.Written.Any(w => w.Part == part);
                Dictionary<string, string> there = Places(english), here = Places(chinese);
                foreach (var place in here)
                    if (!there.TryGetValue(place.Key, out string form) || !written && form != place.Value) wrong.Add(part + ": " + english + " => " + chinese);
                // Left out are an English ending ("guest{1}"), where a run that was too hard led to, and that the only one was the best of 1.
                foreach (string place in there.Keys.Except(here.Keys))
                    if (!Regex.IsMatch(english, @"[a-z]\{" + place + @"\}") && !english.StartsWith("forced down ") && !Regex.IsMatch(english, @"^best of \{0:n\} lift\b")) wrong.Add(part + ", without {" + place + "}: " + english + " => " + chinese);
            }

            None(wrong, "not the same in it");

            Dictionary<string, string> Places(string text)
            {
                var places = new Dictionary<string, string>();
                foreach (Match m in Regex.Matches(text, @"\{(\d+)(:[^}]*)?\}")) places[m.Groups[1].Value] = m.Groups[2].Value;
                return places;
            }
        }

        [Test]
        public void AChineseText_IsWrittenAsChineseIs()
        {
            var wrong = new List<string>();
            foreach (var (part, english, chinese) in Texts(Core.Languages.Chinese.Tables).Concat(Texts(Core.Languages.Chinese.Written)))
            {
                if (string.IsNullOrWhiteSpace(chinese)) wrong.Add("empty: " + english);
                if (Regex.IsMatch(chinese, Han + "[,.!?:;]|[,.!?:;]" + Han)) wrong.Add("Latin punctuation: " + chinese);
                if (Regex.IsMatch(chinese, Han + "[A-Za-z0-9$]|[A-Za-z0-9%°²³]" + Han) && !Regex.IsMatch(chinese, @"\d+[年月日]")) wrong.Add("no space beside letters or digits: " + chinese);
                if (Regex.IsMatch(chinese, @" [，。！？：；、]|[，。！？：；、] ") || chinese.Contains("  ") && !english.Contains("  ")) wrong.Add("a space too many: " + chinese);
                if (Regex.IsMatch(chinese, @"[a-z]\{\d")) wrong.Add("an English ending: " + chinese);
            }

            None(wrong, "not written as Chinese is");
        }

        [Test]
        public void Things_StandInAChineseSentence_WithTheSpacesTheyNeed()
        {
            Assert.AreEqual("关闭 Fox Run" + Tie + "后", Fill("关闭{0}后", "Fox Run"));
            Assert.AreEqual("关闭 1" + Tie + "号缆车后", Fill("关闭{0}后", Named("Lift 1")));
            Assert.AreEqual("关闭山脚大厅后", Fill("关闭{0}后", Named("Base Lodge")));
            Assert.AreEqual("共 12" + Tie + "天", Fill("共{0}天", 12));
            Assert.AreEqual("花费 $1,200。", Fill("花费{0}。", "$1,200"));
            Assert.AreEqual("已滑 40%", Fill("已滑{0}%", 40));
            Assert.AreEqual("从11月28日起", Fill("从{0}起", "11月28日"));
            Assert.AreEqual("{0}", Fill("{{0}}"));
            StringAssert.Contains("24" + Tie + "小时", T("Snow guns and snowcats, next 24 hours"));
        }

        [Test]
        public void Dates_AreWrittenInTheLanguage()
        {
            var day = new DateTime(2026, 11, 28);
            Assert.AreEqual("11月28日", Dates.Day(day));
            Assert.AreEqual("2026年11月28日", Dates.DayAndYear(day));
            Assert.AreEqual("11月28日 周六", Dates.WeekdayAndDay(day));
            Assert.AreEqual("2026年11月28日 周六", Dates.WeekdayAndDay(day, true));
            Assert.AreEqual("11月28日周六停业：没有雪。", Fill("{0}停业：{1}。", Dates.WeekdayAndDay(day), "没有雪"), "closed up in a sentence");
            Assert.AreEqual("11月28日 周六，到目前为止", Fill("{0}，到目前为止", Dates.WeekdayAndDay(day)), "but not on its own");
            Speak(Language.English);
            Assert.AreEqual("Nov 28", Dates.Day(day));
            Assert.AreEqual("Nov 28, 2026", Dates.DayAndYear(day));
            Assert.AreEqual("Sat, Nov 28", Dates.WeekdayAndDay(day));
            Assert.AreEqual("Saturday", Dates.LongWeekday(day));
        }

        [Test]
        public void EveryEnglishText_StaysAsItIs()
        {
            Speak(Language.English);
            Assert.AreEqual("Snow", T("Snow|the weather"), "a hint is never seen");
            Assert.AreEqual("Closed: 3 lifts.", T("Closed: {0}.", Counted(3, "3", "lift")));
            Assert.AreEqual("1 day", Counted(1, "1", "day"));
            Assert.AreEqual("2 entries", Counted(2, "2", "entry", "entries"));
            foreach (string written in new[] { "Lift 3", "waited 12 min for Lift 3 (comfortable up to 8 min)", "" }) Assert.AreEqual(written, Retell(written));
            Assert.AreEqual("Lift 3", Named("Lift 3"));
            Assert.AreEqual("One. Two.", Together("One.", "", "Two."));
        }

        // ---- Names ----

        [Test]
        public void NamesTheGameGave_AreChinese_AndThoseOfTrailsAndPlayersStay()
        {
            Assert.AreEqual("3" + Tie + "号缆车", Named("Lift 3"));
            Assert.AreEqual("2" + Tie + "号餐厅", Named("Restaurant 2"));
            Assert.AreEqual("山脚大厅", Named("Base Lodge"));
            foreach (string own in new[] { "Lift", "Lift three", "My Lift 3", "翠云峰", "Base Camp", "Fox Run" }) Assert.AreEqual(own, Named(own));
            foreach (string trail in TrailNames.Suggestions) Assert.AreEqual(trail, Retell(trail), "the names of trails stay English");
        }

        [Test]
        public void AGuest_HasTheSameNameInBothLanguages()
        {
            for (int id = 1; id <= 400; id++)
            {
                Speak(Language.SimplifiedChinese);
                string chinese = GuestNames.Of(7, id);
                Assert.IsTrue(Regex.IsMatch(chinese, "^" + Han + "+·" + Han + "+$"), chinese);
                Speak(Language.English);
                Assert.IsTrue(Regex.IsMatch(GuestNames.Of(7, id), @"^\S+ \S+$"));
            }

            Speak(Language.SimplifiedChinese);
            var both = Enumerable.Range(1, 3000).Select(id => { Speak(Language.English); string e = GuestNames.Of(7, id); Speak(Language.SimplifiedChinese); return (e, c: GuestNames.Of(7, id)); }).ToList();
            Assert.IsTrue(both.GroupBy(n => n.e).All(g => g.Select(n => n.c).Distinct().Count() == 1), "one Chinese name for an English one");
            Assert.AreEqual(both.Select(n => n.e).Distinct().Count(), both.Select(n => n.c).Distinct().Count(), "and the other way round");
        }

        // ---- What the simulation writes down ----

        [TestCase("waited 12 min for Lift 3 (comfortable up to 8 min)", "坐 3 号缆车排了 12 分钟（8 分钟以内还能接受）")]
        [TestCase("ice on Fox Run", "Fox Run 结了冰")]
        [TestCase("nothing to ski from Lift 1 (no way down from the top)", "从 1 号缆车没有能滑的雪道（山顶没有路下来）")]
        [TestCase("Closed for good", "Closed for good")]
        [TestCase("Fox Run to Lift 1 bottom station (best of 3 suitable; 1 too hard)", "Fox Run，终点 1 号缆车下站（3 条合适路线里的首选，另有 1 条太难）")]
        [TestCase("Fox Run to Lift 1 bottom station (best of 1 suitable)", "Fox Run，终点 1 号缆车下站（唯一合适的路线）")]
        [TestCase("Interest on $20,000 borrowed", "$20,000 贷款的利息")]
        public void WhatIsWrittenDown_IsToldInChinese(string written, string told) => Assert.AreEqual(told, Retell(written).Replace(Tie, ' '));

        /// <summary>
        /// The same resort played in each language, from bare ground through the opening to the evening. It comes out the same to the last bit, with all that is
        /// written down in it; and everything that guests remember and the books say can be told in Chinese.
        /// </summary>
        [Test]
        public void AWinter_IsTheSameInBothLanguages_AndAllOfItCanBeTold()
        {
            Speak(Language.English);
            using var english = Played();
            Speak(Language.SimplifiedChinese);
            using var chinese = Played();
            Assert.IsNull(StateDiff.First(english.Business.Capture(), chinese.Business.Capture(), "Resort"));
            Assert.IsNull(StateDiff.First(english.Funds.Ledger.Capture().ToState(), chinese.Funds.Ledger.Capture().ToState(), "Ledger"));

            EconomyLab Played()
            {
                var lab = new EconomyLab(7, winter: true);
                lab.Business.FixedWeather = day => new DayWeather(-9, -4, snowCm: day % 3 == 0 ? 12 : 0);
                for (int day = 0; day < 80 && !lab.Business.CanOpenSeason; day++) Assert.IsTrue(lab.Business.WaitADay());
                Assert.IsTrue(lab.Business.OpenSeason());
                lab.Business.RunDay();
                return lab;
            }

            var told = new SortedDictionary<string, string>();
            void Tell(string written)
            {
                if (written != null) told[written] = Retell(written);
            }

            foreach (var guest in chinese.Resort.Guests.Roster.Guests)
            {
                foreach (var change in guest.Satisfaction.Events) told[change.Reason] = Words.Memory(change.Reason);
                Tell(guest.History.LastChoice?.Describe(chinese.Resort.Trails.Network));
                Tell(guest.History.LastLiftChoice?.Describe());
                Tell(chinese.Resort.Traffic.LeavingReason(guest.Id));
            }

            foreach (var reason in chinese.Business.LastDay.Visitors.Lost) Tell(reason.Key);
            foreach (var entry in chinese.Funds.Ledger.Entries)
            {
                Tell(entry.Description);
                if (entry.Source.Kind != LedgerSourceKind.Trail) Tell(entry.Source.Name);
            }

            Assert.Greater(told.Count, 60, "there was something to tell");
            var trails = chinese.Resort.Trails.Network.Trails.Select(t => t.Name).ToList();
            None(told.Where(t => Regex.IsMatch(trails.Aggregate(t.Value, (text, trail) => text.Replace(trail, "")), "[A-Za-z]{2,}")).Select(t => t.Key + " => " + t.Value), "written down and not told in Chinese");
        }
    }
}
