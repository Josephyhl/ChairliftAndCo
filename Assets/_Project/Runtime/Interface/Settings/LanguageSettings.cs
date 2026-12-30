using System.Collections.Generic;
using ChairliftCo.Core.Languages;
using UnityEngine.UIElements;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// What the game speaks: a large card for each language, in that language, so that it is found by somebody who cannot read the one that is on.
    /// The screen that shows this puts itself up anew when another is chosen (<see cref="TitleScreen"/>, <see cref="ResortUi"/>).
    /// </summary>
    public sealed class LanguageSettings : SettingsPage
    {
        /// <summary>The Chinese signs that stand in bold here and on the way here, whatever language is on.</summary>
        internal const string Signs = "简体中文雪语言";

        /// <summary>The tab that leads here says it in both languages.</summary>
        public static string Tab => IsChinese ? "语言 Language" : "Language 语言";

        readonly List<(Language Language, BuildCard Card)> _cards = new List<(Language, BuildCard)>();

        public LanguageSettings(UiContext ui) : base(ui)
        {
            var row = Kit.Row().Class("languages");
            foreach (var (language, name, _) in UiOptions.Languages)
            {
                bool chinese = language == Language.SimplifiedChinese;
                var card = new BuildCard(chinese ? Palette.Red : Palette.Blue, name, Kit.Text(chinese ? "按钮、面板、游客和提示全部使用中文。" : "Buttons, panels, guests and messages in English.", "soft wrap languages__about"),
                    () => Options.Language = language).Class("languages__card");
                card.Picture.Class("center").Add(Kit.Text(chinese ? "雪" : "Snow", "languages__sample"));
                _cards.Add((language, card));
                row.Add(card);
            }

            this.With(row, new Plate(PlateLook.Ice, 15f).Class("languages__note").With(Kit.Row(new Icon("info", 28f, Palette.Blue.Main),
                Kit.Column(Kit.Text(T("It changes at once, in the middle of a game too, and every save can be played in either language."), "wrap"),
                    Kit.Text(T("The names of trails and the signs beside them stay in English, and what you named yourself stays as you wrote it."), "soft small wrap").Margin(top: 3f)).Grow().Margin(left: 14f))));
        }

        /// <summary>The card of a language.</summary>
        public BuildCard CardOf(Language language) => _cards.Find(c => c.Language == language).Card;

        public override void Refresh()
        {
            foreach (var (language, card) in _cards) card.Selected = language == Options.Language;
        }
    }

    /// <summary>The languages side by side in a corner of the title, each by its own name: the first thing somebody looks for who cannot read the rest.</summary>
    public sealed class LanguageSwitch : Plate
    {
        public LanguageSwitch(UiOptions options) : base(PlateLook.Night, 20f, false, 5)
        {
            var names = new string[UiOptions.Languages.Count];
            int now = 0;
            for (int i = 0; i < names.Length; i++)
            {
                names[i] = UiOptions.Languages[i].Name;
                if (UiOptions.Languages[i].Language == options.Language) now = i;
            }

            this.Class("row title__language").With(new Icon("language", 36f), Choices = new Pills(i => options.Language = UiOptions.Languages[i].Language, names).Set(now));
        }

        public Pills Choices { get; }
    }
}
