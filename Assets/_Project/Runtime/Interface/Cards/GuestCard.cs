using System;
using System.Collections.Generic;
using ChairliftCo.Core.Guests;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>One guest: portrait, what goes through their head, what they are doing, how they feel and what made them feel so.</summary>
    public sealed class GuestCard : InspectorCard
    {
        const int Memories = 6;

        readonly VisualElement _portrait = Kit.Box("portrait");
        readonly Dial _ring = new Dial(62f, 5f, new Color(1f, 1f, 1f, 0.35f));
        readonly Label _thought, _now, _heading, _noMemories, _why;
        readonly Icon _doing;
        readonly Gauge _mood, _energy, _food;
        readonly Fact _runs, _waited, _money, _since;
        readonly PuffButton _follow;
        readonly List<Memory> _memories = new List<Memory>();
        Guest _guest;

        public GuestCard(UiContext ui) : base(ui, Palette.Green)
        {
            _ring.Add(_portrait);
            LeadWith(_ring);
            _follow = Small("follow", Follow);
            _thought = Kit.Text("", "wrap thought__text");
            var thought = new ThoughtBubble().Class("thought").With(_thought);
            _doing = new Icon("ski", 30f, Palette.Green.Dark);
            _now = Kit.Text("", "wrap bold");
            _heading = Kit.Text("", "wrap soft small");
            var now = new Plate(PlateLook.Ice, 13f).Class("row now").With(_doing, Kit.Column(_now, _heading).Grow().Margin(left: 12f, right: 8f),
                ui.Tips.On(_follow, T("Stay with them"), T("The camera goes along until you move it.")));
            _mood = new Gauge(null, T("Mood"));
            _energy = new Gauge("energy", T("Energy"));
            _food = new Gauge("meal", T("Food|a need"));
            var grid = Kit.Box("facts",
                _runs = new Fact("ski", T("Runs today")), _waited = new Fact("wait", T("Time in lines")),
                _money = new Fact("wallet", T("Money left")), _since = new Fact("clock", T("Here since"))).Margin(top: 14f);
            Body.With(thought, now, _mood, _energy, _food, grid, Heading(T("WHAT MADE THEIR DAY")));
            for (int i = 0; i < Memories; i++)
            {
                var memory = new Memory();
                _memories.Add(memory);
                Body.Add(memory);
            }

            _noMemories = Kit.Text(T("Nothing yet. The day is young."), "soft");
            _why = Kit.Text("", "wrap soft small");
            Body.With(_noMemories, Heading(T("LAST DECISION")), _why);
            Footer.With(
                ui.Tips.On(Kit.Push(Palette.Snow, "left", T("Last|a guest"), () => Turn(-1), 42f), T("The guest before")), Kit.Spring(),
                ui.Tips.On(Kit.Push(Palette.Snow, "guests", T("All guests"), () => ui.Open(MainPanel.Guests), 42f), T("Everybody at the resort")), Kit.Spring(),
                ui.Tips.On(Kit.Push(Palette.Snow, "right", T("Next|a guest"), () => Turn(1), 42f), T("The guest after")));
        }

        protected override object Subject => _guest;

        public override bool Take(Selection selection)
        {
            _guest = selection.Guest;
            if (_guest == null) return false;
            Refresh();
            return true;
        }

        void Follow()
        {
            if (_guest == null) return;
            if (Ui.Moves.Following)
            {
                Ui.Moves.Stop();
                Refresh();
                return;
            }

            var guest = _guest;
            Ui.Moves.Follow(() => Ui.Places.Of(guest), Places.GuestDistance);
            Refresh();
        }

        /// <summary>To the next guest at the resort, by number, wherever that one is.</summary>
        void Turn(int step)
        {
            var guests = Ui.Guests.Roster.Guests;
            int at = -1;
            for (int i = 0; i < guests.Count; i++) if (ReferenceEquals(guests[i], _guest)) at = i;
            for (int k = 1; k <= guests.Count; k++)
            {
                var next = guests[((at + step * k) % guests.Count + guests.Count) % guests.Count];
                if (next.State == GuestState.Expected || next.State == GuestState.Departed) continue;
                Ui.Selection.Select(next);
                Ui.Moves.Stop();
                Follow();
                return;
            }
        }

        public override void Refresh()
        {
            if (_guest == null) return;
            var g = _guest;
            Name("guests", Palette.Green, Ui.NameOf(g), Words.Profile(g.Profile) + " · " + Words.Skill(g.Skill));
            var picture = Ui.Pictures.Of(g);
            if (picture != null && _portrait.style.backgroundImage.value.texture != picture) _portrait.style.backgroundImage = new StyleBackground(picture);
            double mood = g.Satisfaction.Score / 100.0;
            _ring.Set(mood, Color.white);
            _thought.text = "“" + Thoughts.Of(g, Ui) + "”";
            var (now, heading) = Words.Doing(Ui, g);
            _doing.Show(IconOf(g.State));
            _now.text = now;
            string leaving = g.State == GuestState.Departed ? null : Ui.Traffic.LeavingReason(g.Id);
            _heading.text = leaving != null ? T("Going home: {0}", Retell(leaving)) : heading.Length == 0 ? "" : T("Next: {0}", heading);
            _heading.Show(_heading.text.Length > 0);
            _mood.Set(mood, Kit.Number(g.Satisfaction.Score), MoodFace.ColorOf((float)mood));
            _energy.Set(g.Needs.Energy, Kit.Percent(g.Needs.Energy), Level(g.Needs.Energy, g.Needs.Tired));
            _food.Set(1.0 - g.Needs.Hunger, g.Needs.Hungry ? T("Hungry") : Kit.Percent(1.0 - g.Needs.Hunger), Level(1.0 - g.Needs.Hunger, g.Needs.Hungry));
            _runs.Set(Kit.Number(g.History.Descents));
            _waited.Set(Kit.Span(g.History.WaitedSeconds));
            _money.Set(Funds(g.Needs.BudgetLeft));
            _since.Set(g.Needs.Arrived ? Ui.Traffic.Day.TimeOfDay(g.Needs.ArrivedSeconds) : T("Not here yet"));
            bool following = Ui.Moves.Following;
            _follow.Tone = following ? Palette.Green : Palette.Snow;
            _follow.Q<Icon>().Tint(following ? Color.white : Palette.Ink);
            var events = g.Satisfaction.Events;
            int shown = 0;
            for (int at = events.Count - 1; at >= 0 && shown < _memories.Count; at--)
                if (Math.Abs(events[at].Points) >= 0.05) _memories[shown++].Set(events[at], Ui.Traffic.Day.TimeOfDay(events[at].Seconds)); // what rounds to nothing is not told
            for (int i = 0; i < _memories.Count; i++) _memories[i].Show(i < shown);
            _noMemories.Show(shown == 0);
            _why.text = Decision(g);
        }

        static string Funds(long dollars) => Core.Economy.Funds.Format(dollars);

        static Color Level(double share, bool low) => low ? Palette.Red.Main : share < 0.45 ? Palette.Amber.Main : Palette.Green.Main;

        /// <summary>Why the guest took the lift or the run it is on, as the simulation weighed it.</summary>
        string Decision(Guest g)
        {
            var history = g.History;
            if (history.LastDecision == GuestDecision.Run && history.LastChoice != null) return T("Chose {0}.", Retell(history.LastChoice.Describe(Ui.Trails.Network)));
            if (history.LastLiftChoice != null) return history.LastLiftChoice.Chosen != null ? T("Chose {0}.", Retell(history.LastLiftChoice.Describe())) : T("{0}.", Retell(history.LastLiftChoice.Describe()));
            return history.LastChoice != null ? T("Chose {0}.", Retell(history.LastChoice.Describe(Ui.Trails.Network))) : T("None yet.");
        }

        public static string IconOf(GuestState state) => state switch
        {
            GuestState.Expected => "car",
            GuestState.Queueing => "wait",
            GuestState.Riding => "lift",
            GuestState.Skiing => "ski",
            GuestState.Walking => "walk",
            GuestState.InService => "building",
            GuestState.Departed => "home",
            _ => "guests",
        };

        /// <summary>A named bar with its value.</summary>
        sealed class Gauge : VisualElement
        {
            readonly MoodFace _face;
            readonly Icon _icon;
            readonly Label _value;
            readonly Meter _meter = new Meter(12f);

            public Gauge(string icon, string name)
            {
                this.Class("row gauge").pickingMode = PickingMode.Ignore;
                if (icon == null) Add(_face = new MoodFace(26f));
                else Add(_icon = new Icon(icon, 26f, Palette.SoftInk));
                _value = Kit.Text("", "bold right").Wide(74f);
                this.With(Kit.Text(name, "soft").Wide(66f).Margin(left: 10f), _meter.Grow(), _value);
            }

            public void Set(double share, string value, Color color)
            {
                _face?.Set(share);
                _meter.Set(share, color);
                _value.text = value;
            }
        }

        /// <summary>Something that moved a guest's mood: when, what and how much.</summary>
        sealed class Memory : VisualElement
        {
            readonly Label _time, _what, _points;

            public Memory()
            {
                this.Class("row memory").pickingMode = PickingMode.Ignore;
                _time = Kit.Text("", "soft small").Wide(54f);
                _what = Kit.Text("", "wrap memory__what");
                _points = Kit.Text("", "bold right").Wide(50f);
                this.With(_time, _what, _points);
            }

            public void Set(SatisfactionEvent e, string time)
            {
                _time.text = time;
                _what.text = Words.Memory(e.Reason);
                _points.text = GuestSatisfaction.Points(e.Points);
                _points.style.color = e.Points >= 0.0 ? Palette.Good : Palette.Bad;
            }
        }
    }

    /// <summary>A white bubble with a small tail towards the portrait.</summary>
    public sealed class ThoughtBubble : VisualElement
    {
        public ThoughtBubble()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += c =>
            {
                var r = new Rect(0f, 0f, layout.width, layout.height);
                if (r.width < 40f) return;
                var p = c.painter2D;
                Paint.Shadow(p, r, 16f, 4f, 2f, 0.16f);
                Paint.Polygon(p, Color.white, new Vector2(22f, 1f), new Vector2(31f, -11f), new Vector2(44f, 1f));
                Paint.Fill(p, r, 16f, Color.white);
            };
        }
    }
}
