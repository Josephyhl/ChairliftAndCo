using System;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Overview;
using ChairliftCo.Core.Trails;
using ChairliftCo.Runtime.Winter;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>One trail: how hard, how long, how full, where it leads and what it costs; it can be renamed and removed.</summary>
    public sealed class TrailCard : InspectorCard
    {
        readonly DifficultyMark _mark = new DifficultyMark(50f);
        readonly HeightChart _chart = new HeightChart();
        readonly Label _rating, _why, _crowd;
        readonly Fact _length, _drop, _width, _steepest, _skiers, _cost, _snow, _surface;
        readonly Meter _full = new Meter(14f);
        readonly Notes _notes = new Notes();
        readonly TextField _name;
        readonly VisualElement _rename;
        readonly PuffButton _remove, _close;
        BuiltTrail _trail, _drawn;

        public TrailCard(UiContext ui) : base(ui, Palette.Blue)
        {
            LeadWith(_mark);
            _name = new TextField { maxLength = 24 }.Class("field");
            Typing.Watch(_name, Rename, () => _rename.Show(false));
            _rename = Kit.Row(_name.Grow(), new PuffButton(Palette.Green, Rename, 12f, 4f).Size(44f, 42f).Margin(left: 8f).Holding(new Icon("check", 26f))).Margin(bottom: 14f);
            _rename.Show(false);
            Tools.Insert(0, ui.Tips.On(Small("pencil", () =>
            {
                _rename.Show(!_rename.Shown());
                if (!_rename.Shown()) return;
                _name.SetValueWithoutNotify(_trail.Name);
                _name.schedule.Execute(() => { _name.Focus(); _name.SelectAll(); });
            }), T("Give it another name")));
            if (ui.Business.SimulateSnow) Tools.Insert(0, ui.Tips.On(Small("snow", () => ui.OpenSnow(_trail)), T("Its snow"), T("Make snow on it, groom it, see what it needs to open.")));
            _rating = Kit.Text("", "bold draft__rating");
            _why = Kit.Text("", "wrap soft small");
            _crowd = Kit.Text("", "bold");
            var grid = Kit.Box("facts",
                _length = new Fact("length", T("Length")), _drop = new Fact("drop", T("Drop")),
                _width = new Fact("width", T("Width")), _steepest = new Fact("steep", T("Steepest")),
                _surface = new Fact("snow", T("Surface")), _snow = new Fact("snow-depth", T("Snow|its depth")),
                _skiers = new Fact("ski", T("On it now")), _cost = new Fact("money", T("Costs a day"))).Margin(top: 4f);
            Body.With(_rename, Kit.Column(_rating, _why).Margin(bottom: 12f), _chart, grid, Kit.Row(Kit.Text(T("How crowded it is"), "soft"), Kit.Spring(), _crowd).Margin(bottom: 5f), _full, Heading(T("WHERE IT LEADS")), _notes);
            ui.Tips.On(_full, T("Crowding"), T("Guests by the hectare of its own snow. From {0:0} on they have to look out for each other, from {1:0} on they are in each other's way.", TrailCrowds.BusyPerHectare, TrailCrowds.CrowdedPerHectare));
            _remove = Kit.Push(Palette.Red, "trash", T("Remove"), Remove, 42f);
            _close = Kit.Push(Palette.Blue, "lock", T("Keep closed"), () =>
            {
                var care = Ui.Operations.Snow.Of(_trail.Id).Care;
                care.Closed = !care.Closed;
                Refresh();
            }, 42f);
            Footer.With(ui.Tips.On(_close, () => SnowWords.Closing(Ui.Operations?.Snow.Of(_trail.Id))), Kit.Spring(), ui.Tips.On(_remove, T("Give the trail up"), T("Nothing is paid back.")));
        }

        protected override object Subject => _trail;

        public override bool Take(Selection selection)
        {
            if (!ReferenceEquals(_trail, selection.Trail)) _rename.Show(false);
            _trail = selection.Trail;
            if (_trail == null) return false;
            Refresh();
            return true;
        }

        void Rename()
        {
            if (_trail == null) return;
            string problem = Ui.Trails.RenameTrail(_trail.Id, _name.value);
            if (problem != null) Ui.Say(T("{0}.", Words.Sentence(problem)), ToastKind.Bad);
            else _rename.Show(false);
            Refresh();
        }

        void Remove()
        {
            var trail = _trail;
            bool guns = Ui.Operations?.Snow.Of(trail.Id)?.Care.HasGuns ?? false;
            Ui.Ask(new Question
            {
                Icon = "trash", Title = T("Give {0} up?", trail.Name), Yes = T("Give it up"), Text = guns ? T("It cost {0} and nothing is paid back, for its snow guns neither: they go with it. Its clearing stays.", Funds.Format(trail.Quote.Total))
                    : T("It cost {0} and nothing is paid back. Its clearing stays.", Funds.Format(trail.Quote.Total)),
                Do = () =>
                {
                    string problem = Ui.Trails.RemoveTrail(trail.Id);
                    Ui.Say(problem == null ? T("{0} is gone.", trail.Name) : T("{0}.", Words.Sentence(problem)), problem == null ? ToastKind.Good : ToastKind.Bad);
                },
            });
        }

        /// <summary>Why a trail is as hard as it is: the color with the largest share of its length decides (D122), and a narrow one is harder.</summary>
        public static string Why(DifficultyRating rating)
        {
            string color = T(TrailDifficulty.ShortName(rating.PitchLevel));
            bool narrow = rating.Factor == DifficultyFactor.NarrowCorridor;
            if (rating.Share >= 0.995) return narrow ? T("All of it is {0}, and it is narrow.", color) : T("All of it is {0}.", color);
            return narrow ? T("{0:0}% of it is {1}, the largest share, and it is narrow.", 100.0 * rating.Share, color) : T("{0:0}% of it is {1}, the largest share.", 100.0 * rating.Share, color);
        }

        /// <summary>What a day costs: without snow a trail that is open is groomed for its area; with it the snowcats are paid by the night, whatever the trail.</summary>
        public static long DayCost(UiContext ui, BuiltTrail trail, bool open) => trail.Quote.DailyMaintenance + (open && ui.Operations == null ? trail.Quote.NightlyGrooming : 0);

        public override void Refresh()
        {
            if (_trail == null) return;
            var t = _trail;
            var rating = t.Difficulty;
            Name("trail", Palette.Blue, t.Name, null);
            _mark.Set(rating.Level);
            _rating.text = DifficultyMark.NameOf(rating.Level);
            _why.text = Why(rating);
            if (!ReferenceEquals(_drawn, t))
            {
                _chart.Trail(t.Centerline, t.Profile.Pitches, Ui.Terrain.Query);
                _drawn = t;
            }

            _length.Set(Kit.Meters(t.Profile.SurfaceLengthMeters));
            _drop.Set(Kit.Meters(t.Profile.VerticalDropMeters));
            _width.Set(T("{0} m", Kit.Number(t.WidthMeters)));
            _steepest.Set(Kit.Of("{0:0}°", t.Profile.SteepestSustainedDegrees));
            var snow = Ui.Operations?.Snow.Of(t.Id);
            _surface.Show(snow != null);
            _snow.Show(snow != null);
            _close.Show(snow != null);
            if (snow != null)
            {
                var surface = snow.MainCondition(Ui.Operations.Snow.Settings);
                _surface.Named(T("Surface"), SnowStyle.IconOf(surface)).Set(Words.Condition(surface));
                _snow.Set(T("{0:0}–{1:0} cm", snow.ThinnestCm, snow.DeepestCm));
                _close.Say(snow.Care.Closed ? T("Let it open") : T("Keep closed"));
            }

            var open = Ui.Traffic.OpenTrails();
            _cost.Set(Funds.Format(DayCost(Ui, t, open.Contains(t.Id))));
            MapViews.Skiers(Ui).TryGetValue(t.Id, out int skiers);
            double hectares = TrailCrowds.Hectares(t);
            var level = TrailCrowds.Level(skiers, hectares);
            _skiers.Set(Kit.Number(skiers));
            _crowd.text = level == CrowdLevel.Empty ? T("Nobody") : level == CrowdLevel.Quiet ? T("Plenty of room") : level == CrowdLevel.Busy ? T("Busy") : T("Crowded");
            _crowd.style.color = level == CrowdLevel.Crowded ? Palette.Bad : level == CrowdLevel.Busy ? Palette.Warn : Palette.Ink;
            _full.Set(TrailCrowds.PerHectare(skiers, hectares) / (1.25 * TrailCrowds.CrowdedPerHectare), MapViews.ColorOf(level));
            _notes.Begin();
            End(t.Start, true);
            End(t.End, false);
            if (snow != null) SnowWords.Opening(_notes, Ui.Operations, snow);
            if (!open.Contains(t.Id) && snow?.IsOpen != false) _notes.Say(NoteKind.Warning, T("Nobody skis here: no open lift brings guests to its start."));
            if (t.Profile.HasSustainedUphill) _notes.Say(NoteKind.Warning, T("Guests have to push uphill on the way."));
            _notes.End();
            string blocker = Ui.Trails.RemovalBlocker(t.Id);
            _remove.Blocked = blocker == null ? null : T("{0}.", Words.Sentence(blocker));
        }

        void End(TrailEnd end, bool start)
        {
            string onTrail = end.Kind == TrailEndKind.Trail ? Ui.Trails.Network.Find(end.TrailId)?.Name ?? T("another trail") : null;
            if (end.Kind == TrailEndKind.Open) _notes.Say(NoteKind.Error, start ? T("Starts in the open.") : T("Ends in the open: guests are left standing there."));
            else if (end.Kind == TrailEndKind.Trail) _notes.Say(NoteKind.Good, start ? T("Starts on {0}.", onTrail) : T("Ends on {0}.", onTrail));
            else _notes.Say(NoteKind.Good, start ? T("Starts at {0}.", Retell(end.StationName)) : T("Ends at {0}.", Retell(end.StationName)));
        }
    }
}
