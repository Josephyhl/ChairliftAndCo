using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Core.Spatial;
using ChairliftCo.Runtime.Construction;
using ChairliftCo.Runtime.Inspection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>A tag that goes along with the pointer while building: the price, and what is wrong with this place.</summary>
    public sealed class CursorTag : VisualElement
    {
        readonly UiContext _ui;
        readonly Plate _plate;
        readonly Label _price, _note;

        public CursorTag(UiContext ui)
        {
            _ui = ui;
            pickingMode = PickingMode.Ignore;
            this.Class("cursor");
            _plate = new Plate(PlateLook.Night, 12f, false, 8).Class("cursor__plate");
            _plate.pickingMode = PickingMode.Ignore;
            _price = Kit.Text("", "night cursor__price");
            _note = Kit.Text("", "wrap cursor__note");
            _plate.With(_price, _note);
            Add(_plate);
            this.Show(false);
        }

        /// <summary>Every frame: follows the pointer.</summary>
        public void Step()
        {
            var mouse = Mouse.current;
            if (mouse == null || !(_ui.Lifts.IsActive || _ui.Trails.IsActive || _ui.Buildings.IsActive)) this.Show(false);
            else Show(mouse.position.ReadValue());
        }

        public void Show(Vector2 screen)
        {
            var (price, note, bad) = Words();
            var pixels = _ui.View.pixelRect;
            if (price == null && note == null || parent == null || pixels.width <= 0f || UiFocus.IsOver(screen))
            {
                this.Show(false);
                return;
            }

            this.Show(true);
            _price.Show(price != null);
            _price.text = price ?? "";
            _price.style.color = bad && note == null ? Palette.BadOnNight : Color.white;
            _note.Show(note != null);
            _note.text = note ?? "";
            _note.style.color = bad ? Palette.BadOnNight : Palette.NightText;
            Follow(this, _ui, screen);
        }

        /// <summary>How far right of the place it points at a tag clears the pointer's hand and arrow (A14).</summary>
        const float PastTheHand = 36f;

        /// <summary>Puts a tag beside the pointer (pixels, origin bottom left), on the side where there is room and no panel over it.</summary>
        public static void Follow(VisualElement tag, UiContext ui, Vector2 screen)
        {
            var all = tag.parent.layout;
            var at = ui.OnInterface(screen, tag.parent);
            float x = at.x, y = at.y;
            float w = tag.layout.width, h = tag.layout.height;
            bool Taken(float atX, float atY) => tag.panel != null && tag.panel.Pick(new Vector2(atX, atY)) != null;
            bool below = float.IsNaN(h) || y + 22f + h < all.height && !Taken(x, y + 22f + h);
            float top = below ? y + 22f : y - 14f - h, middle = top + h * 0.5f, onRight = x + PastTheHand + w, onLeft = x - 18f - w;
            bool right = float.IsNaN(w) || onRight < all.width && (!Taken(onRight, middle) || onLeft < 0f || Taken(onLeft, middle));
            tag.style.left = right ? x + PastTheHand : onLeft;
            tag.style.top = top;
        }

        /// <summary>" · joins Fox Run", " · joins 2 trails" or nothing.</summary>
        static string Joins(LiftPlacementTool tool, TerminalEnd end)
        {
            var trails = tool.TrailsAt(end);
            return trails.Count == 0 ? "" : T(" · joins {0}", trails.Count == 1 ? trails[0].Name : T("{0} trails", trails.Count));
        }

        (string Price, string Note, bool Bad) Words()
        {
            if (_ui.Lifts.IsActive)
            {
                var tool = _ui.Lifts;
                if (!tool.Hover.IsValid && !tool.IsDragging || tool.Proposal == null) return default;
                var report = tool.Report;
                string error = report?.FirstError?.Message;
                if (tool.Proposal.IsEmpty) return (null, T("Lower station here") + Joins(tool, TerminalEnd.Lower), false);
                var quote = tool.Quote;
                return (quote.HasValue ? Funds.Format(quote.Value.Total) : null, error != null ? Interface.Words.Sentence(error) : tool.Proposal.IsComplete ? null : T("Upper station here") + Joins(tool, TerminalEnd.Upper),
                    error != null || quote.HasValue && !_ui.Funds.CanAfford(quote.Value.Total));
            }

            if (_ui.Trails.IsActive)
            {
                var tool = _ui.Trails;
                if (!tool.Hover.IsValid || tool.Draft == null) return default;
                var quote = tool.Quote;
                string joins = tool.HoveredPoint < 0 ? tool.JoinsAt(tool.Hover.Point, tool.Draft.IsEmpty) : null;
                return (quote.HasValue ? Funds.Format(quote.Value.Total) : null, joins != null ? tool.Draft.IsEmpty ? T("Starts at {0}", joins) : T("Joins {0}", joins) : tool.Draft.IsEmpty ? T("Start here") : null, quote.HasValue && !_ui.Funds.CanAfford(quote.Value.Total));
            }

            var site = _ui.Buildings;
            if (!site.Candidate.HasValue) return default;
            string problem = site.Report?.FirstError;
            return (Funds.Format(site.BuildDollars(site.Draft.Kind)), problem != null ? Interface.Words.Sentence(problem) : site.DraftAffordable ? null : T("Not enough cash"), problem != null || !site.DraftAffordable);
        }
    }
}
