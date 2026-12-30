#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ChairliftCo.Core.Companies;
using ChairliftCo.Core.Languages;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Interface;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace ChairliftCo.Tests.PlayMode
{
    /// <summary>The game in Simplified Chinese, read window by window: nothing is left in English, and everything has room (D128).</summary>
    public sealed class LanguagePlayModeTests
    {
        /// <summary>What is written with Latin letters in Chinese too: keys, units, the game's own name, and each language's name for itself.</summary>
        static readonly Regex Allowed = new Regex(@"Chairlift & Co\.|\bEnglish\b|\bLanguage\b|\bSnow\b(?=$)|Buttons, panels, guests and messages in English\.|\bkm/h\b|\bm/s\b|\bEsc\b|\bEnter\b|\bShift\b|\bTab\b|\bWASD\b|\bBackspace\b|\.chairlift\b|\d+\.\d+\.\d+(-\w+)?|F\d+", RegexOptions.CultureInvariant);

        readonly List<string> _found = new List<string>();
        readonly HashSet<string> _seen = new HashSet<string>();
        LanguageTour _tour;

        [TearDown]
        public void English()
        {
            LanguageTour.End();
            Typing.Letters = Typing.OfTheComputer;
        }

        [UnityTest, Timeout(300_000)]
        public IEnumerator TheTitle_IsInChinese_AndHasRoomForIt()
        {
            yield return In(Language.SimplifiedChinese).Title();
            Report();
        }

        [UnityTest, Timeout(600_000)]
        public IEnumerator TheGame_IsInChinese_AndHasRoomForIt()
        {
            yield return In(Language.SimplifiedChinese).Game(2);
            Report();
        }

        [UnityTest, Timeout(600_000)]
        public IEnumerator TheLargeResort_IsInChinese_AndHasRoomForIt()
        {
            yield return In(Language.SimplifiedChinese).Large();
            Report();
        }

        // ---- Changing it ----

        [UnityTest, Timeout(300_000)]
        public IEnumerator ChangingIt_AtTheTitle_KeepsWhatWasTyped()
        {
            _tour = new LanguageTour(Language.English, _ => null);
            yield return _tour.OpenTitle();
            var title = _tour.AtTitle;
            title.Show(0);
            yield return Laid();
            var fields = title.Open.Query<TextField>().ToList();
            (fields[0].value, fields[1].value) = ("雪山公司", "Eagle Peak");
            ((NewGameWindow)title.Open).Choice.Difficulty = GameDifficulty.Hard;
            title.Open.Turn(1);
            yield return Laid();
            Assert.IsTrue(Says("Start the game"), string.Join(" | ", Said()));
            foreach (int choice in new[] { 1, 0 })
            {
                bool chinese = choice == 1;
                Press(title.LanguageSwitch.Choices.Pill(choice));
                yield return Laid();
                Assert.AreEqual(chinese ? Language.SimplifiedChinese : Language.English, Speech.Spoken);
                Assert.AreEqual(choice, title.LanguageSwitch.Choices.Current, "marked in the switch");
                Assert.IsInstanceOf<NewGameWindow>(title.Open, "the window is still open");
                Assert.AreEqual(1, title.Open.Current, "at its second page");
                Assert.AreEqual((chinese, !chinese), (Says("开始游戏"), Says("Start the game")));
                var chosen = ((NewGameWindow)title.Open).Choice;
                Assert.AreEqual(("雪山公司", "Eagle Peak", GameDifficulty.Hard), (chosen.CompanyName, chosen.ResortName, chosen.Difficulty));
            }

            title.Open.Turn(0);
            yield return Laid();
            CollectionAssert.AreEqual(new[] { "雪山公司", "Eagle Peak" }, title.Open.Query<TextField>().ToList().Select(f => f.value));
        }

        [UnityTest, Timeout(300_000)]
        public IEnumerator ChangingIt_InAGame_ChangesOnlyTheWords()
        {
            _tour = new LanguageTour(Language.English, _ => null);
            yield return _tour.OpenGame();
            var ui = _tour.Ui;
            var business = ui.Context.Business;
            Assert.IsTrue(business.OpenSeason());
            for (int i = 0; i < 40; i++) business.Traffic.AdvanceTicks(1000);
            BuiltTrail trail = ui.Context.Trails.Network.Trails[0];
            BuiltLift lift = ui.Context.Lifts.Lifts.Lifts[0];
            ui.Context.Views.Show(MapView.Difficulty);
            ui.Context.Selection.Select(trail);
            ui.OpenAt(MainPanel.Settings, SettingsWindow.Language);
            yield return Laid();
            string Game() => string.Join("|", ui.Context.Trails.BuiltTrailSigns.Select(ui.Context.Trails.BuiltSigns.LabelOf).Concat(ui.Context.Trails.Network.Trails.Select(t => t.Name))
                .Concat(ui.Context.Lifts.Lifts.Lifts.Select(l => l.Name)).Append(ui.Context.Funds.Balance + " " + business.Day + " " + business.Traffic.LiftSeconds + " " + ui.Context.Guests.Roster.Guests.Count));
            string before = Game();
            StringAssert.Contains(trail.Name, before);
            StringAssert.StartsWith("Lift 1 · ", business.Traffic.WaitBoards.TextOf(lift));
            foreach (var language in new[] { Language.SimplifiedChinese, Language.English })
            {
                bool chinese = language == Language.SimplifiedChinese;
                Press(_tour.Root.Q<LanguageSettings>().CardOf(language));
                yield return Laid();
                Assert.AreEqual(language, Speech.Spoken);
                Assert.AreEqual((MainPanel.Settings, SettingsWindow.Language), (ui.Current, ui.Menus.Windows[MainPanel.Settings].Current), "the same page is open");
                Assert.IsTrue(_tour.Root.Q<LanguageSettings>().CardOf(language).Selected);
                Assert.AreSame(trail, ui.Context.Selection.Trail);
                Assert.AreEqual(MapView.Difficulty, ui.Context.Views.Current);
                Assert.AreEqual((chinese, !chinese), (Says("设置"), Says("Settings")));
                StringAssert.StartsWith(chinese ? "1\u00A0号缆车 · " : "Lift 1 · ", business.Traffic.WaitBoards.TextOf(lift));
                Assert.AreEqual(before, Game(), "names, signs, money and time are the game's own");
            }
        }

        // ---- Typing it ----

        [UnityTest, Timeout(300_000)]
        public IEnumerator WhileSignsArePutTogether_TheKeysAreForTheInputMethod()
        {
            _tour = new LanguageTour(Language.SimplifiedChinese, _ => null);
            yield return _tour.OpenGame();
            string letters = "";
            Typing.Letters = () => letters;
            var ui = _tour.Ui;
            ui.Open(MainPanel.SaveGame);
            yield return Laid();
            var field = ui.Menus.Windows[MainPanel.SaveGame].Q<TextField>();
            field.value = "雪山";
            int saves = _tour.Campaign.Saves.Count;
            bool InTheField() => _tour.Root.focusController.focusedElement is VisualElement on && (on == field || field.Contains(on));
            void StillTyping(string after)
            {
                Assert.IsTrue(InTheField(), after);
                Assert.AreEqual((MainPanel.SaveGame, saves, "雪山"), (ui.Current, _tour.Campaign.Saves.Count, field.value), after);
            }

            StillTyping("opened");
            letters = "xue";
            yield return Laid();
            Assert.IsTrue(Typing.Composes);
            foreach (var key in new[] { KeyCode.Return, KeyCode.KeypadEnter, KeyCode.Escape })
            {
                Hit(field, key);
                yield return Laid();
                StillTyping(key + " with letters in hand");
            }

            Walk(NavigationMoveEvent.Direction.Down);
            yield return Laid();
            StillTyping("Down, through what can be chosen");

            // The key that ends the letters comes with them or right behind them.
            letters = "";
            Hit(field, KeyCode.Return);
            yield return Laid();
            StillTyping("the Enter that ended them");
            Assert.IsFalse(Typing.Composes);

            // Now they are the game's own again.
            Walk(NavigationMoveEvent.Direction.Down);
            yield return Laid();
            Assert.IsFalse(InTheField(), "the ring walks on");
            field.Focus();
            yield return Laid();
            Hit(field, KeyCode.Return);
            yield return Laid();
            Assert.AreEqual(saves + 1, _tour.Campaign.Saves.Count);
            Assert.IsTrue(_tour.Campaign.Saves.Any(s => s.Name == "雪山"));
        }

        static void Hit(VisualElement on, KeyCode code)
        {
            using var key = KeyDownEvent.GetPooled('\0', code, EventModifiers.None);
            on.SendEvent(key);
        }

        void Walk(NavigationMoveEvent.Direction way)
        {
            using var move = NavigationMoveEvent.GetPooled(way);
            move.target = _tour.Root.focusController.focusedElement as VisualElement;
            _tour.Root.SendEvent(move);
        }

        /// <summary>What has just been opened is laid out, and has faded in.</summary>
        static IEnumerator Laid()
        {
            for (int i = 0; i < 4; i++) yield return null;
            yield return LanguageTour.For(0.2f);
        }

        bool Says(string words) => Said().Contains(words);

        List<string> Said() => _tour.Root.Query<TextElement>().ToList().Where(LanguageTour.Showing).Select(t => t.text).Where(t => !string.IsNullOrEmpty(t)).ToList();

        static void Press(VisualElement e)
        {
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = e;
            e.SendEvent(submit);
        }

        // ---- Reading ----

        LanguageTour In(Language language)
        {
            _found.Clear();
            _seen.Clear();
            _tour = new LanguageTour(language, Read);
            Speech.Missing = english => Find("no Chinese for", english);
            return _tour;
        }

        void Report()
        {
            string file = Environment.GetEnvironmentVariable("CHAIRLIFT_FOUND");
            if (file != null) File.AppendAllLines(file, _found);
            Assert.IsEmpty(_found, string.Join("\n", _found.Take(80)));
        }

        void Find(string what, string text, string where = "")
        {
            if (_seen.Add(what + text)) _found.Add(what + " \"" + text.Replace("\n", "\\n") + "\"" + where);
        }

        IEnumerator Read(string stop)
        {
            yield return Laid();
            var names = Names();
            foreach (var text in _tour.Root.Query<TextElement>().ToList())
            {
                if (string.IsNullOrWhiteSpace(text.text) || !LanguageTour.Showing(text)) continue;
                string where = "  (" + stop + ", " + Path(text) + ")";
                string rest = Allowed.Replace(text.text, "");
                foreach (string name in names) rest = rest.Replace(name, "");
                if (Regex.IsMatch(rest, "[A-Za-z]{2,}")) Find("in English", text.text, where);
                if (Regex.IsMatch(text.text, @"\p{IsCJKUnifiedIdeographs}")) Fits(text, where); // what is the same in English has the room it has there
            }
        }

        /// <summary>The names of trails, which stay English, and those that a player gave.</summary>
        List<string> Names()
        {
            var campaign = _tour.Campaign;
            var names = campaign.Saves.SelectMany(s => new[] { s.Name, s.CompanyName, s.ResortName }).Append(campaign.SharedFolder).ToList();
            if (_tour.Ui != null) names.AddRange(_tour.Ui.Context.Trails.Network.Trails.Select(t => t.Name).Concat(TrailNames.Suggestions));
            return names.Where(n => !string.IsNullOrEmpty(n)).OrderByDescending(n => n.Length).ToList();
        }

        void Fits(TextElement text, string where)
        {
            const float Tolerance = 1.5f;
            var style = text.resolvedStyle;
            var room = text.contentRect;
            if (style.whiteSpace == WhiteSpace.NoWrap || style.whiteSpace == WhiteSpace.Pre)
            {
                float width = text.MeasureTextSize(text.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x;
                if (width > room.width + Tolerance) Find("too wide by " + Mathf.CeilToInt(width - room.width), text.text, where);
            }
            else
            {
                float height = text.MeasureTextSize(text.text, room.width, VisualElement.MeasureMode.Exactly, 0f, VisualElement.MeasureMode.Undefined).y;
                if (height > room.height + Tolerance) Find("too high by " + Mathf.CeilToInt(height - room.height), text.text, where);
            }

            // Inside the plate it stands on, unless it was put in a place of its own.
            VisualElement plate = text;
            bool scrolls = false;
            for (; plate != null && !(plate is Plate || plate is BuildCard || plate is Window || plate is PuffButton); plate = plate.hierarchy.parent)
            {
                if (plate.resolvedStyle.position == Position.Absolute) return;
                scrolls |= plate is ScrollView;
            }

            if (plate == null) return;
            Rect at = text.worldBound, on = plate.worldBound;
            if (at.xMin < on.xMin - Tolerance || at.xMax > on.xMax + Tolerance || !scrolls && (at.yMin < on.yMin - Tolerance || at.yMax > on.yMax + Tolerance))
                Find("over the edge of " + plate.GetType().Name + " by " + Mathf.CeilToInt(Mathf.Max(on.xMin - at.xMin, at.xMax - on.xMax, on.yMin - at.yMin, at.yMax - on.yMax)), text.text, where);
        }

        static string Path(VisualElement e)
        {
            var path = new List<string>();
            for (var at = e; at != null && path.Count < 4; at = at.hierarchy.parent)
            {
                string name = !string.IsNullOrEmpty(at.name) ? "#" + at.name : at.GetClasses().LastOrDefault(c => !c.StartsWith("unity")) is string c0 ? "." + c0 : at.GetType().Name;
                path.Add(name);
            }

            path.Reverse();
            return string.Join(" ", path);
        }
    }
}
#endif
