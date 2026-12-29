using System;
using System.Linq;
using ChairliftCo.Core.Saves;

namespace ChairliftCo.Runtime.Interface
{
    /// <summary>
    /// Leaving the running game: for the title, for another save or for good. It asks when something would be lost, saves first if that is
    /// wanted, and goes only when that save has succeeded.
    /// </summary>
    public sealed class Departure
    {
        readonly UiContext _ui;
        readonly Curtain _curtain;

        public Departure(UiContext ui, Curtain curtain)
        {
            _ui = ui;
            _curtain = curtain;
        }

        ICampaign Campaign => _ui.Campaign;

        public void ToTitle() => Ask("Return to the main menu?", "Save and exit", "Exit without saving", () => _curtain.Close("Back to the main menu", then: Campaign.ReturnToTitle));

        /// <param name="failed">The save on leaving that did not work, when the window is being closed.</param>
        public void Quit(SaveTask failed = null) => Ask("Quit the game?", "Save and exit", "Exit without saving", Campaign.Quit, failed);

        public void Load(SaveSummary save) => Ask("Load “" + save.Name + "”?", "Save and load", "Load without saving",
            () => _curtain.Follow("Loading " + save.ResortName, () => Campaign.Load(save.Id), Told));

        void Ask(string title, string saveFirst, string without, Action go, SaveTask failed = null)
        {
            if (!Campaign.HasUnsavedProgress)
            {
                go();
                return;
            }

            _ui.Ask(new Question
            {
                Icon = "save", Tone = Palette.Green, Title = title, Text = (failed?.Message != null ? "The game could not be saved: " + failed.Message + " " : "") + Since(),
                Yes = saveFirst, No = "Cancel", Other = without, DoOther = go,
                Do = () => _curtain.Follow("Saving " + Campaign.Current.ResortName, Campaign.SaveAutomatically, t =>
                {
                    Told(t);
                    if (t.Succeeded) go();
                }),
            });
        }

        void Told(SaveTask task)
        {
            if (!task.Succeeded) _ui.Say(SaveWords.Done(task), ToastKind.Bad);
        }

        string Since() => LastOf(Campaign) is SaveSummary last
            ? "The last save was made " + SaveWords.Ago(last.SavedAtUtc, DateTime.UtcNow) + ". What happened since then would be lost."
            : "This game has not been saved yet. Everything would be lost.";

        /// <summary>The latest save of the company that is played, or null.</summary>
        public static SaveSummary LastOf(ICampaign campaign)
        {
            string company = campaign.Current?.CompanyId;
            return company == null ? null : campaign.Saves.FirstOrDefault(s => s.CompanyId == company);
        }
    }
}
