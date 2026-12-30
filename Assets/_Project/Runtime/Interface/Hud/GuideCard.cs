using System;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Overview;
using ChairliftCo.Runtime.Audio;
using ChairliftCo.Runtime.Simulation;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// The first session at the player's side (Step 14.7): one thing to try at a time, ticked off when it was really done, with a ring around the
    /// button it is about. A panel or page that is new is asked for first and explained once it is there. It stands under the sign, and cards and
    /// windows keep clear of it. It never stops anything, and every step can be passed.
    /// </summary>
    public sealed class GuideCard : VisualElement
    {
        const string StepKey = "guide.step.";

        /// <summary>How far the camera has to go, in meters and as a factor, to count as moved and zoomed.</summary>
        const double MovedMeters = 60.0, ZoomedFactor = 1.12;

        readonly UiContext _ui;
        readonly Badge _badge;
        readonly Label _count, _title, _text;
        readonly Meter _way = new Meter(8f);
        readonly PuffButton _show, _pass, _read;
        readonly IPlaces _places;
        readonly Beacon _beacon;
        FirstSteps _steps;
        FirstStepFacts _facts;
        Core.Viewing.CameraPose _from;
        double _speed;
        int _seen; // entries of the ledger looked through
        bool _there; // the place this step is about is open
        string _company = "";

        /// <summary>All steps are done or left.</summary>
        public event Action<bool> Ended;

        /// <summary>Where the things are that the steps are about.</summary>
        public interface IPlaces
        {
            /// <summary>The button a step is about as things stand, or null.</summary>
            VisualElement ButtonOf(FirstStep step);

            /// <summary>Whether the panel or page a step is about is open.</summary>
            bool IsOpen(FirstStep step);

            void Open(FirstStep step);

            /// <summary>Closes what is open.</summary>
            void Leave();
        }

        /// <param name="beacon">The ring to put around the button a step is about.</param>
        public GuideCard(UiContext ui, IPlaces places, Beacon beacon)
        {
            _ui = ui;
            _places = places;
            _beacon = beacon;
            this.Class("guide pop");
            var plate = new Plate(PlateLook.Snow, 18f, true, 47).Header(Palette.Teal, 46f).Class("guide__plate").Solid();
            Add(plate);
            _count = Kit.Text("", "guide__count");
            var away = new Button(() => End(false)) { focusable = false, name = "guide-end" };
            away.ClearClassList();
            away.Class("guide__away").Add(new Icon("cross", 16f, Color.white));
            ui.Tips.On(away, T("End the tour"), T("You find it again in the menu, under How to Play."));
            plate.Add(Kit.Box("guide__head", new Icon("goal", 26f, Color.white), Kit.Text(T("First steps"), "guide__name"), Kit.Spring(), _count, away));
            _badge = new Badge("info", Palette.Teal, 46f, 15f);
            _title = Kit.Text("", "bold wrap guide__title");
            _text = Kit.Text("", "wrap soft guide__text");
            _show = Kit.Push(Palette.Teal, "eye", T("Show me"), Help, 38f);
            _pass = Kit.Push(Palette.Snow, null, T("Skip this"), Pass, 38f);
            _read = Kit.Push(Palette.Green, "check", T("Got it"), Read, 38f);
            _pass.name = "guide-pass";
            _show.name = "guide-show";
            _read.name = "guide-read";
            plate.Add(Kit.Box("guide__body", Kit.Row(_badge, _title.Grow().Margin(left: 12f)), _text, _way.Margin(top: 12f), Kit.Row(Kit.Spring(), _show.Margin(right: 8f), _pass, _read).Margin(top: 11f)));
            this.Show(false);
        }

        /// <summary>The steps while they are under way; null before and after.</summary>
        public FirstSteps Steps => _steps;

        public bool IsOpen => _steps != null;

        /// <summary>Goes on where this company left off, if it had begun.</summary>
        public void Resume()
        {
            _company = _ui.Campaign?.Current?.CompanyId ?? "";
            string kept = _company.Length > 0 ? PlayerPrefs.GetString(StepKey + _company, "") : "";
            if (Enum.TryParse(kept, out FirstStep step) && Enum.IsDefined(typeof(FirstStep), step) && step != FirstStep.Finished) Begin(step);
        }

        public void Begin(FirstStep from = FirstStep.LookAround)
        {
            _steps = new FirstSteps(from);
            _facts = new FirstStepFacts();
            _from = _ui.Controller.Rig.Pose;
            _speed = _ui.Clock.Speed;
            _seen = _ui.Funds.Ledger.Entries.Count;
            _there = false;
            this.Show(true);
            Tell();
            schedule.Execute(() => AddToClassList("pop--in"));
            Refresh();
        }

        /// <summary>What the player has clicked.</summary>
        public void Saw(Selection picked)
        {
            _facts.LiftSeen |= picked.Lift != null;
            _facts.GuestSeen |= picked.Guest != null;
        }

        /// <summary>The report of a day with guests was put away.</summary>
        public void SawReport() => _facts.ReportSeen = true;

        /// <summary>The player chose a speed or skipped ahead.</summary>
        public void ChosePace()
        {
            if (_facts.SeasonOpen) _facts.PaceSet = true;
        }

        public void Refresh()
        {
            if (_steps == null) return;
            var business = _ui.Business;
            var pose = _ui.Controller.Rig.Pose;
            double east = pose.Focus.X - _from.Focus.X, north = pose.Focus.Z - _from.Focus.Z;
            _facts.Moved |= east * east + north * north > MovedMeters * MovedMeters;
            _facts.Zoomed |= pose.Distance > _from.Distance * ZoomedFactor || pose.Distance < _from.Distance / ZoomedFactor;
            _facts.SeasonOpen = !business.Preparing;
            _facts.GunsOn = !SnowWords.GunsAreOff(_ui.Operations);
            _facts.SnowReady = _facts.SeasonOpen || business.CanOpenSeason;
            _facts.DayOver = business.Days.Count > 0 && LastDayWithGuests(business);
            _facts.Improved |= Bought();
            if (_facts.SeasonOpen && _ui.Clock.Speed != _speed) _facts.PaceSet = true;
            if (!_facts.SeasonOpen) _speed = _ui.Clock.Speed;
            var step = _steps.Current;
            bool there = _places.IsOpen(step);
            if (FirstSteps.IsPlace(step) && _there && !there) _facts.Read(step); // looked at and left
            if (_steps.Look(_facts))
            {
                this.Sound(Cue.Good);
                Turned();
                return;
            }

            if (there != _there) Tell();
            else Ring(step); // it may be another one now: a page of a window that has just been opened
        }

        /// <summary>The player has read what the open place is for.</summary>
        void Read()
        {
            if (_steps == null) return;
            _facts.Read(_steps.Current);
            Refresh();
            if (_steps != null && !FirstSteps.IsInWindow(_steps.Current)) _places.Leave(); // on to the mountain itself
        }

        static bool LastDayWithGuests(ResortBusiness business)
        {
            for (int i = business.Days.Count - 1; i >= 0; i--)
                if (business.Days[i].Visitors.Admitted > 0) return true;
            return false;
        }

        /// <summary>Whether something was built, enlarged or bought since it was last asked.</summary>
        bool Bought()
        {
            var entries = _ui.Funds.Ledger.Entries;
            bool bought = false;
            for (; _seen < entries.Count; _seen++) bought |= entries[_seen].Category == LedgerCategory.Construction || entries[_seen].Category == LedgerCategory.Upgrades;
            return bought;
        }

        void Pass()
        {
            _steps?.Pass();
            Turned();
        }

        void Turned()
        {
            if (_steps == null) return;
            if (_steps.IsFinished) End(true);
            else Tell();
        }

        /// <summary>Ends the tour, all the way through or by the cross.</summary>
        public void End(bool through)
        {
            if (_steps == null) return;
            _steps.End();
            Keep();
            _steps = null;
            _beacon.Leave();
            RemoveFromClassList("pop--in");
            this.Show(false);
            Ended?.Invoke(through);
        }

        void Keep()
        {
            if (_company.Length > 0) PlayerPrefs.SetString(StepKey + _company, _steps.Current.ToString());
        }

        void Tell()
        {
            Keep();
            var step = _steps.Current;
            _there = _places.IsOpen(step);
            var (icon, tone, title, text) = Words(step);
            _badge.Show(icon, tone);
            _title.text = title;
            _text.text = _there && FirstSteps.IsPlace(step) ? About(step) : text;
            _count.text = T("{0} of {1}", _steps.Number, FirstSteps.Count);
            _way.Set((_steps.Number - 1.0) / FirstSteps.Count, Palette.Teal.Main);
            bool place = FirstSteps.IsPlace(step);
            _show.Show(!_there && (FirstSteps.IsInWindow(step) || step == FirstStep.MeetTheLift || step == FirstStep.MeetAGuest));
            _pass.Show(!_there || !place);
            _read.Show(_there && place);
            Ring(step);
        }

        /// <summary>Points at what the step is about; at nothing once a place is open and only to be read.</summary>
        void Ring(FirstStep step) => _beacon.Around(_there && FirstSteps.IsPlace(step) ? null : _places.ButtonOf(step));

        (string icon, Tone tone, string title, string text) Words(FirstStep step) => step switch
        {
            FirstStep.LookAround => ("eye", Palette.Blue, T("Look around"), T("Drag the mountain to move it and scroll to come closer. The round buttons above the clock do it too.")),
            FirstStep.MeetTheLift => ("lift", Palette.Amber, T("Say hello to your lift"), T("Click the chairlift. Its card shows how it is doing, and the same goes for every trail, building and guest.")),
            FirstStep.LookAtLifts => ("lift", Palette.Amber, T("Building a lift"), T("Open Lifts at the bottom left. We only look: nothing is built yet.")),
            FirstStep.LookAtTrails => ("trail", Palette.Blue, T("Drawing a trail"), T("Now open Trails. A lift is no use without a way down.")),
            FirstStep.LookAtBuildings => ("building", Palette.Coral, T("Placing a building"), T("Open Buildings, next to it.")),
            FirstStep.LookAtMoney => ("money", Palette.Gold, T("Where the money goes"), T("Open Money to see what comes in and what goes out.")),
            FirstStep.LookAtTheTrailsSnow => ("snow", Palette.Ice, T("No snow, no guests"), T("Open Snow to see how your trails are.")),
            FirstStep.LookAtSnowGuns => ("snowgun", Palette.Ice, T("Snow guns"), T("Turn to Snowmaking, the second page of Snow.")),
            FirstStep.TurnOnTheSnowGuns => ("snowgun", Palette.Green, T("Turn them on"), T("On the Snowmaking page pick a trail that has guns and click how deep its snow should get. 50 cm is a good start.")),
            FirstStep.LookAtSnowcats => ("snowcat", Palette.Ice, T("Snowcats"), T("Turn to Snowcats, the third page.")),
            FirstStep.LookAtTheReservoir => ("water", Palette.Blue, T("The reservoir"), T("Turn to Reservoir, the last page.")),
            FirstStep.WaitForSnow => ("moon", Palette.Slate, T("Let the snow guns work"), T("They run when it freezes. Go on to the next morning with the large blue button until a trail is white enough. Waiting costs a little every day.")),
            FirstStep.OpenTheSeason => ("sun", Palette.Green, T("Open for the season!"), T("There is enough snow on a trail. Press the large green button when you like: the guests are waiting.")),
            FirstStep.SetThePace => ("fast3", Palette.Blue, T("Set the pace"), T("Time is yours. Pause to plan in peace, or let the day run faster with the arrows.")),
            FirstStep.MeetAGuest => ("guests", Palette.Teal, T("Meet a guest"), T("Click somebody on the snow. You see their mood, what they think and where they are off to.")),
            FirstStep.ReadTheEvening => ("money", Palette.Gold, T("Read the evening"), T("When the last guest has gone, a report tells what the day earned and what went wrong. Read it and close it. In a hurry? Skip to the evening.")),
            FirstStep.MakeItBetter => ("wrench", Palette.Amber, T("Make one thing better"), T("The notes on the left say what guests missed. Enlarge a building, add a snow gun or draw a trail: whatever you think helps most.")),
            _ => ("check", Palette.Green, "", ""),
        };

        /// <summary>What a place is for, told while it is open.</summary>
        static string About(FirstStep step) => step switch
        {
            FirstStep.LookAtLifts => T("Pick a kind, click where guests get on and then, higher up, where they get off. The card on the right tells the price. Nothing is paid until you press Build."),
            FirstStep.LookAtTrails => T("Pick a width, start at the top of a lift and click your way down to its bottom. The card tells how hard it will be: green is easy, blue is steeper, black is steep. Then press Build."),
            FirstStep.LookAtBuildings => T("Guests need tickets, gear, a meal and a place to park. Pick a building and click level ground near the base. Careful: that click builds it."),
            FirstStep.LookAtMoney => T("Overview tells how your days went. Set tickets and meals under Prices, see every cost under Accounts, and borrow from the Bank when you are short."),
            FirstStep.LookAtTheTrailsSnow => T("A trail opens when its snow is deep enough. The list tells what each one has and what it still needs. Guests mind a thin cover, so aim for more than the least."),
            FirstStep.LookAtSnowGuns => T("They make snow when it freezes, but only where you have switched them on. Here you say how deep each trail should get and which comes first. You can put up more guns as well."),
            FirstStep.LookAtSnowcats => T("They smooth the trails at night, for a smoother ride in the morning. Choose how often each trail is groomed, and buy more snowcats when the night gets too short."),
            FirstStep.LookAtTheReservoir => T("All snow guns share this water. When it is empty they stand still, however cold it is. A larger reservoir keeps them going."),
            _ => "",
        };

        /// <summary>Takes the player to what the step is about.</summary>
        void Help()
        {
            if (_steps == null) return;
            if (FirstSteps.IsInWindow(_steps.Current))
            {
                _places.Open(_steps.Current);
                Refresh();
                return;
            }

            if (_steps.Current == FirstStep.MeetTheLift && _ui.Lifts.Lifts.Count > 0) _ui.Visit(_ui.Lifts.Lifts.Lifts[0]);
            if (_steps.Current != FirstStep.MeetAGuest) return;
            foreach (var guest in _ui.Guests.Roster.Guests)
            {
                if (guest.State != Core.Guests.GuestState.Skiing || !_ui.Places.Of(guest).HasValue) continue;
                _ui.Visit(guest);
                return;
            }

            _ui.Say(T("Nobody is on the snow yet. The first guests come at nine and need a ticket before they ski."), ToastKind.Info);
        }
    }

    /// <summary>A soft ring that breathes around a button; it follows the button and lets every click through.</summary>
    public sealed class Beacon : VisualElement
    {
        const float Room = 7f;
        const long EveryMilliseconds = 33;

        readonly Func<bool> _still;
        VisualElement _around;
        float _breath;

        /// <param name="still">Whether nothing should move that need not.</param>
        public Beacon(Func<bool> still)
        {
            _still = still;
            pickingMode = PickingMode.Ignore;
            style.position = Position.Absolute;
            generateVisualContent += Draw;
            this.Show(false);
            schedule.Execute(Step).Every(EveryMilliseconds);
        }

        /// <summary>The element it is around now, or null.</summary>
        public VisualElement Target => _around;

        public void Around(VisualElement target)
        {
            _around = target;
            Step();
        }

        public void Leave() => Around(null);

        void Step()
        {
            bool shows = _around != null && _around.panel != null && parent != null && Visible(_around);
            this.Show(shows);
            if (!shows) return;
            var r = parent.WorldToLocal(_around.worldBound);
            style.left = r.x - Room;
            style.top = r.y - Room;
            style.width = r.width + 2f * Room;
            style.height = r.height + 2f * Room;
            _breath = _still() ? 0.5f : 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 4.2f);
            MarkDirtyRepaint();
        }

        static bool Visible(VisualElement e)
        {
            for (var at = e; at != null; at = at.hierarchy.parent)
                if (at.resolvedStyle.display == DisplayStyle.None) return false;
            return e.worldBound.width > 1f;
        }

        void Draw(MeshGenerationContext c)
        {
            float grow = 3f * _breath;
            var r = new Rect(3f - grow, 3f - grow, layout.width - 6f + 2f * grow, layout.height - 6f + 2f * grow);
            if (r.width < 8f || r.height < 8f) return;
            var gold = Palette.Hex(0xFFD35C);
            Paint.Ring(c.painter2D, r, 22f, 7f, new Color(gold.r, gold.g, gold.b, 0.25f + 0.2f * _breath));
            Paint.Ring(c.painter2D, r, 22f, 3.5f, new Color(gold.r, gold.g, gold.b, 0.75f + 0.25f * _breath));
        }
    }
}
