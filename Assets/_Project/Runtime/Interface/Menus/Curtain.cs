using System;
using ChairliftCo.Core.Saves;
using UnityEngine;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// What is seen while a mountain is made or a game is loaded (12B.9): a picture of the game, what is happening, and a word of advice. A chair
    /// rides up its cable as far as the work has come; when nobody knows how far that is, it rides on and on. It stands as long as the work takes
    /// and not a moment longer.
    /// </summary>
    public sealed class Curtain : VisualElement
    {
        const float FadeSeconds = 0.35f;

        /// <summary>True of the game as it is; the numbers behind them are in Core.</summary>
        public static string[] Tips => new[]
        {
            T("Snow guns need frost. On a day that stays below freezing they make the most."),
            T("A groomed trail is right for everybody. Bumps are for those who ask for them."),
            T("Long lines cost smiles. A faster chair or a second lift carries more guests up."),
            T("Click a guest to see what they think of your resort, and why."),
            T("The forecast for tomorrow is good. The one for next week is a guess, and says how sure it is."),
            T("Borrowed money costs interest every day. Build what brings guests first."),
            T("The winter begins on November 1. Get the trails white first, and open when you are ready."),
            T("A guest who finds no meal is a guest less happy. Look at the lodge around noon."),
            T("Fresh snow brings guests, and so does a holiday. Be ready for both."),
            T("In the evening the report shows where the money came from, and where it went."),
        };

        readonly VisualElement _picture;
        readonly Label _title, _percent, _tip;
        readonly LiftLine _line;
        Func<double> _progress;
        Action _then;
        SaveTask _task;
        float _shade;

        public Curtain()
        {
            this.Class("curtain");
            _title = Kit.Text("", "curtain__title");
            _percent = Kit.Text("", "curtain__percent");
            _tip = Kit.Text("", "night-soft wrap curtain__tip");
            _line = new LiftLine();
            _picture = Kit.Box("curtain__picture");
            var plate = new Plate(PlateLook.Night, 22f, true, 23).Class("curtain__plate");
            plate.pickingMode = PickingMode.Ignore;
            this.With(_picture, Kit.Box("curtain__place", plate.With(Kit.Row(_title, Kit.Spring(), _percent), _line, _tip)));
            this.Show(false);
        }

        public bool IsClosed { get; private set; }

        /// <summary>It can still be seen.</summary>
        public bool IsSeen => _shade > 0f;

        /// <summary>Nothing moves that need not.</summary>
        public bool Calm { get; set; }

        /// <summary>Something begun behind it has not ended yet.</summary>
        bool Leaving => Stays && (_then != null || _task is { IsDone: false });

        /// <summary>It was closed to leave this scene, and only <see cref="Open"/> or the next scene ends that.</summary>
        public bool Stays { get; private set; }

        /// <summary>Closes in front of everything.</summary>
        /// <param name="progress">How far the work is, 0–1; NaN or nothing when nobody knows.</param>
        /// <param name="then">Done when nothing is seen any more; it leaves this scene, so the curtain stays.</param>
        public void Close(string title, Func<double> progress = null, bool atOnce = false, Action then = null)
        {
            if (then != null && Leaving) return; // one way out at a time
            panel?.focusController?.focusedElement?.Blur(); // Enter would press again what is behind it
            _title.text = title;
            _progress = progress;
            _then = then;
            Stays = then != null;
            if (!IsClosed)
            {
                var tips = Tips;
                _tip.text = tips[(int)((uint)Environment.TickCount % tips.Length)];
            }
            IsClosed = true;
            if (atOnce || Calm) _shade = 1f;
            pickingMode = PickingMode.Position;
            this.Show(true);
            BringToFront();
            Draw(0f);
        }

        /// <summary>Closes, begins a task when nothing is seen any more, and hands it over when it has ended. It opens again only if the task failed.</summary>
        public void Follow(string title, Func<SaveTask> begin, Action<SaveTask> ended)
        {
            Close(title, () => _task?.Progress ?? double.NaN, then: () =>
            {
                _task = begin();
                _task.Finished += t =>
                {
                    if (!t.Succeeded) Open();
                    ended(t);
                };
            });
        }

        public void Open()
        {
            _then = null;
            Stays = false;
            IsClosed = false;
            pickingMode = PickingMode.Ignore;
        }

        /// <summary>Every frame, by real time.</summary>
        public void Step(float seconds)
        {
            if (!IsClosed && _shade <= 0f) return;
            _shade = Calm ? IsClosed ? 1f : 0f : Mathf.MoveTowards(_shade, IsClosed ? 1f : 0f, Mathf.Min(seconds, 0.05f) / FadeSeconds); // a long frame of loading does not swallow the fade
            Draw(seconds);
            if (_shade <= 0f) this.Show(false);
            if (_shade < 1f || _then == null) return;
            var then = _then;
            _then = null;
            then();
        }

        void Draw(float seconds)
        {
            style.opacity = Mathf.SmoothStep(0f, 1f, _shade);
            double done = _progress?.Invoke() ?? double.NaN;
            bool known = !double.IsNaN(done);
            _percent.Show(known);
            if (known) _percent.text = Kit.Percent(Math.Clamp(done, 0.0, 1.0));
            _line.Advance(known ? (float)done : float.NaN, Calm ? 0f : seconds);
        }

        /// <summary>A cable between two stations with a chair on it.</summary>
        sealed class LiftLine : VisualElement
        {
            const float RoundSeconds = 9f;
            float _at, _clock;

            public LiftLine()
            {
                pickingMode = PickingMode.Ignore;
                this.Class("curtain__line");
                generateVisualContent += Draw;
            }

            /// <param name="done">Where the chair belongs, or NaN to let it ride.</param>
            public void Advance(float done, float seconds)
            {
                float before = _at;
                _clock += seconds;
                _at = float.IsNaN(done) ? seconds > 0f ? Mathf.Repeat(_at + seconds / RoundSeconds, 1f) : _at : Mathf.Clamp01(done);
                if (_at != before || seconds > 0f) MarkDirtyRepaint();
            }

            void Draw(MeshGenerationContext c)
            {
                float w = layout.width, h = layout.height;
                if (!(w > 40f)) return;
                var p = c.painter2D;
                Vector2 low = new Vector2(26f, h - 22f), high = new Vector2(w - 26f, 16f);
                Vector2 On(float t) => Vector2.Lerp(low, high, t) + new Vector2(0f, 13f * 4f * t * (1f - t)); // it hangs through a little
                foreach (float t in new[] { 0.25f, 0.5f, 0.75f })
                {
                    var top = On(t);
                    Paint.Line(p, new Vector2(top.x, top.y + 1f), new Vector2(top.x, h - 2f), 5f, Palette.NightLine);
                    Paint.Line(p, new Vector2(top.x - 9f, top.y), new Vector2(top.x + 9f, top.y), 4f, Palette.NightLine);
                }

                for (int i = 0; i < 32; i++) Paint.Line(p, On(i / 32f), On((i + 1) / 32f), 3f, (i + 0.5f) / 32f <= _at ? Palette.Amber.Main : Palette.Hex(0x6F92C0));
                foreach (var end in new[] { low, high })
                {
                    Paint.Disc(p, end, 11f, Palette.Amber.Dark);
                    Paint.Disc(p, end, 5f, Palette.NightWell);
                }

                // The chair hangs straight down and swings a little.
                var grip = On(_at);
                float swing = 2.2f * Mathf.Sin(2.1f * _clock);
                Vector2 seat = grip + new Vector2(swing, 26f);
                Paint.Disc(p, grip, 4.5f, Color.white);
                Paint.Line(p, grip, seat - new Vector2(0f, 6f), 3f, Color.white);
                Paint.Line(p, seat + new Vector2(-11f, 6f), seat + new Vector2(11f, 6f), 5f, Palette.Amber.Light);
                Paint.Line(p, seat + new Vector2(-11f, -6f), seat + new Vector2(11f, -6f), 4f, Palette.Amber.Light);
                Paint.Disc(p, seat + new Vector2(-5f, -7f), 5f, Palette.Coral.Main);
                Paint.Disc(p, seat + new Vector2(6f, -7f), 5f, Palette.Teal.Main);
            }
        }
    }
}
