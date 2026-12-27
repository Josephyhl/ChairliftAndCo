using System;
using System.Collections.Generic;
using System.Globalization;
using ChairliftCo.Core.Economy;
using ChairliftCo.Core.Lifts;
using ChairliftCo.Runtime.Construction;
using UnityEngine;
using UnityEngine.UI;

namespace ChairliftCo.Runtime.Inspection
{
    /// <summary>
    /// The row of cards along the bottom of the screen where the player chooses a lift model while the lift tool is on
    /// (D73, owner A11): each with its profile picture, name, where it belongs, seats, speed and riders per hour, and what
    /// it would cost on the line drawn. A click chooses; C still steps through them. Owned by the inspection panel until
    /// M11 brings the real interface. Drawn on a canvas, not with IMGUI like the panel: IMGUI shows pictures washed out in
    /// linear color. Clicks are read by the owner (<see cref="CardAt"/>), so no event system is needed.
    /// </summary>
    public sealed class LiftPicker : IDisposable
    {
        const float Gap = 8f, Margin = 12f, Header = 24f, TextHeight = 76f;
        const float SmallestCard = 100f, LargestCard = 212f;

        static readonly Color BoardColor = new Color(0.07f, 0.09f, 0.13f, 0.88f);
        static readonly Color CardColor = new Color(0.13f, 0.16f, 0.22f, 1f);
        static readonly Color OverColor = new Color(0.19f, 0.23f, 0.31f, 1f);
        static readonly Color ChosenColor = new Color(0.22f, 0.29f, 0.41f, 1f);
        static readonly Color SoftText = new Color(0.76f, 0.81f, 0.89f, 1f);

        readonly LiftPictures _pictures = new LiftPictures();
        readonly List<CardView> _cards = new List<CardView>();
        GameObject _root;
        RectTransform _board;
        Vector2 _laidOutFor;

        sealed class CardView
        {
            public LiftPreset Preset;
            public Image Back;
            public Image Edge;
            public RawImage Picture;
            public Text Price;
        }

        public LiftPictures Pictures => _pictures;

        /// <summary>The canvas while the cards have been up at least once; null before.</summary>
        public GameObject Root => _root;

        /// <summary>Whether the cards belong on the screen: the lift tool is on.</summary>
        public static bool IsShown(LiftPlacementTool tool) => tool != null && tool.isActiveAndEnabled && tool.IsActive;

        /// <summary>The row on a screen of this size (pixels, origin top-left): right of the inspection panel, at the bottom.</summary>
        public static Rect Area(float screenWidth, float screenHeight)
        {
            float left = TerrainInspectionPanel.PanelArea.xMax + Margin;
            int n = LiftPreset.All.Count;
            float card = CardWidth(screenWidth);
            float width = n * card + (n + 1) * Gap, height = Header + PictureHeight(card) + TextHeight + Gap;
            return new Rect(left, screenHeight - Margin - height, width, height);
        }

        /// <summary>The card of the <paramref name="index"/>-th model in table order.</summary>
        public static Rect Card(int index, float screenWidth, float screenHeight)
        {
            var area = Area(screenWidth, screenHeight);
            float card = CardWidth(screenWidth);
            return new Rect(area.x + Gap + index * (card + Gap), area.y + Header, card, PictureHeight(card) + TextHeight);
        }

        /// <summary>The model whose card is at a point (pixels, origin top-left), or null.</summary>
        public static LiftPreset CardAt(Vector2 point, float screenWidth, float screenHeight)
        {
            for (int i = 0; i < LiftPreset.All.Count; i++)
                if (Card(i, screenWidth, screenHeight).Contains(point)) return LiftPreset.All[i];
            return null;
        }

        static float CardWidth(float screenWidth)
        {
            int n = LiftPreset.All.Count;
            float room = screenWidth - TerrainInspectionPanel.PanelArea.xMax - 2f * Margin - (n + 1) * Gap;
            return Mathf.Floor(Mathf.Clamp(room / n, SmallestCard, LargestCard));
        }

        static float PictureHeight(float card) => Mathf.Round(card * LiftPictures.Height / LiftPictures.Width);

        /// <summary>The lines under a model's picture: name, place, figures, cost on the current line.</summary>
        public static string[] Lines(LiftPreset preset, LiftQuote? quote)
        {
            var c = CultureInfo.InvariantCulture;
            return new[]
            {
                preset.Name,
                preset.RoleLabel,
                string.Format(c, "{0} seats · {1:0.0} m/s", preset.Seats, preset.LineSpeedMetersPerSecond),
                string.Format(c, "{0:#,0} riders/h", preset.IdealRidersPerHour),
                quote.HasValue ? Funds.Format(quote.Value.Total) : "",
            };
        }

        /// <summary>
        /// Brings the cards up to date (once a frame, outside rendering): hidden unless <paramref name="shown"/>; takes one
        /// missing picture; marks the chosen card and the one under the pointer (pixels, origin top-left).
        /// </summary>
        public void Refresh(LiftPlacementTool tool, bool shown, Transform parent, float screenWidth, float screenHeight, Vector2 pointer)
        {
            shown &= IsShown(tool);
            if (_root == null && !shown) return;
            if (_root == null) Build(parent);
            if (_root.activeSelf != shown) _root.SetActive(shown);
            if (!shown) return;

            _pictures.TakeNext(tool.LiftMaterial);
            var size = new Vector2(screenWidth, screenHeight);
            if (size != _laidOutFor) LayOut(size);
            var over = CardAt(pointer, screenWidth, screenHeight);
            foreach (var card in _cards)
            {
                bool chosen = ReferenceEquals(tool.Preset, card.Preset);
                card.Edge.enabled = chosen;
                card.Back.color = chosen ? ChosenColor : ReferenceEquals(over, card.Preset) ? OverColor : CardColor;
                var picture = _pictures.Find(card.Preset);
                if (card.Picture.texture != picture) card.Picture.texture = picture;
                card.Picture.color = picture != null ? Color.white : CardColor;
                string price = Lines(card.Preset, tool.QuoteFor(card.Preset))[4];
                if (card.Price.text != price) card.Price.text = price;
            }
        }

        void Build(Transform parent)
        {
            _root = new GameObject("Lift picker") { hideFlags = HideFlags.DontSave };
            _root.transform.SetParent(parent, false);
            var canvas = _root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.pixelPerfect = true;
            _board = Part<Image>("Board", _root.transform, BoardColor).rectTransform;
            var hint = Label(_board, "Choose a lift: click a picture, or [C] for the next", 12, FontStyle.Normal, SoftText, TextAnchor.MiddleLeft);
            hint.name = "Hint";
            foreach (var preset in LiftPreset.All)
            {
                var lines = Lines(preset, null);
                var card = new CardView { Preset = preset };
                card.Edge = Part<Image>("Chosen " + preset.Name, _board, Color.white);
                card.Back = Part<Image>("Card " + preset.Name, _board, CardColor);
                var t = card.Back.transform;
                card.Picture = Part<RawImage>("Picture", t, CardColor);
                Part<Image>("Accent", t, LiftModel.AccentOf(preset).gamma);
                Label(t, lines[0], 14, FontStyle.Bold, Color.white, TextAnchor.UpperLeft);
                for (int k = 1; k <= 3; k++) Label(t, lines[k], 12, FontStyle.Normal, SoftText, TextAnchor.UpperLeft);
                card.Price = Label(t, "", 13, FontStyle.Bold, Color.white, TextAnchor.UpperRight);
                _cards.Add(card);
            }

            _laidOutFor = Vector2.zero;
        }

        void LayOut(Vector2 screen)
        {
            _laidOutFor = screen;
            var area = Area(screen.x, screen.y);
            Place(_board, area, Vector2.zero);
            Place((RectTransform)_board.Find("Hint"), new Rect(Gap, 0f, area.width - 2f * Gap, Header), Vector2.zero);
            for (int i = 0; i < _cards.Count; i++)
            {
                var card = Card(i, screen.x, screen.y);
                var view = _cards[i];
                Place(view.Back.rectTransform, card, area.position);
                Place(view.Edge.rectTransform, new Rect(card.x - 2f, card.y - 2f, card.width + 4f, card.height + 4f), area.position);
                float height = PictureHeight(card.width), y = height + 8f, w = card.width - 14f;
                Place(view.Picture.rectTransform, new Rect(0f, 0f, card.width, height), Vector2.zero);
                var t = view.Back.transform;
                Place((RectTransform)t.GetChild(1), new Rect(0f, height, card.width, 4f), Vector2.zero);
                Place((RectTransform)t.GetChild(2), new Rect(7f, y, w, 20f), Vector2.zero);
                for (int k = 0; k < 3; k++) Place((RectTransform)t.GetChild(3 + k), new Rect(7f, y + 19f + 15f * k, w, 18f), Vector2.zero);
                // On narrow cards the price would run into the name; it goes down beside the riders per hour.
                Place(view.Price.rectTransform, new Rect(7f, card.width < 170f ? y + 34f : y, w, 20f), Vector2.zero);
            }
        }

        /// <summary>Puts a part at a rectangle given in pixels from the top left of <paramref name="origin"/>.</summary>
        static void Place(RectTransform part, Rect rect, Vector2 origin)
        {
            part.anchorMin = part.anchorMax = part.pivot = new Vector2(0f, 1f);
            part.anchoredPosition = new Vector2(rect.x - origin.x, -(rect.y - origin.y));
            part.sizeDelta = rect.size;
        }

        static T Part<T>(string name, Transform parent, Color color) where T : Graphic
        {
            var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            var graphic = go.AddComponent<T>();
            graphic.color = color;
            graphic.raycastTarget = false;
            return graphic;
        }

        static Text Label(Transform parent, string words, int size, FontStyle style, Color color, TextAnchor anchor)
        {
            var text = Part<Text>("Label", parent, color);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = words;
            text.fontSize = size;
            text.fontStyle = style;
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }

        public void Dispose()
        {
            _pictures.Dispose();
            _cards.Clear();
            if (_root == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(_root);
            else UnityEngine.Object.DestroyImmediate(_root);
            _root = null;
        }
    }
}
