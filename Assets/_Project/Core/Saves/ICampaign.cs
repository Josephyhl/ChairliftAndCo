using System;
using System.Collections.Generic;
using ChairliftCo.Core.Companies;

namespace ChairliftCo.Core.Saves
{
    /// <summary>
    /// Starting, saving and loading games (M12, D112): the one contract between the menus and the saves. Everything is called and answered on the
    /// main thread. How it is used is in docs/ARCHITECTURE.md, "Saves and the menus".
    /// </summary>
    public interface ICampaign
    {
        /// <summary>
        /// The program has started and no company was chosen yet: the title screen. The mountain behind it stands still. It ends with
        /// <see cref="StartNew"/> or <see cref="Load"/>, both of which load the scene again.
        /// </summary>
        bool AtTitle { get; }

        /// <summary>The running game as a save of this moment would tell it; its Id is null. Null at the title.</summary>
        SaveSummary Current { get; }

        /// <summary>The player has something to lose: something happened since the last save that worked.</summary>
        bool HasUnsavedProgress { get; }

        /// <summary>
        /// The load that is under way, or null. It outlives the scene: in the new scene it is still here until the resort stands as it was, so a
        /// curtain can stay closed from one to the other. When it fails after that the game is back at the title.
        /// </summary>
        SaveTask Loading { get; }

        /// <summary>Starts the company and loads the scene. Throws if <see cref="NewCompany.Problem"/> has one. Unsaved progress is the caller's question to ask.</summary>
        void StartNew(NewCompany company);

        /// <summary>Leaves the company without saving it.</summary>
        void ReturnToTitle();

        /// <summary>Quits without saving.</summary>
        void Quit();

        /// <summary>
        /// The window is being closed with unsaved progress that could not be saved by itself: automatic saves are off, or the one for leaving
        /// failed (it is given, otherwise null). The game stays open; ask, and call <see cref="Quit"/>. Without a listener it closes.
        /// </summary>
        event Action<SaveTask> QuitAsked;

        /// <summary>All saves of all companies, the latest first. The list is a new one after every <see cref="SavesChanged"/>.</summary>
        IReadOnlyList<SaveSummary> Saves { get; }

        /// <summary>The saves on the disk are still being read (at the start): more will come.</summary>
        bool ReadingSaves { get; }

        event Action SavesChanged;

        /// <summary>The save to continue with: the latest that is good, or null.</summary>
        SaveSummary Latest { get; }

        /// <summary>Saves the running game under a new name. Two saves may have the same name.</summary>
        SaveTask Save(string name);

        /// <summary>Saves the running game in place of a manual save, which keeps its name. Asking first is the caller's.</summary>
        SaveTask Overwrite(string id);

        /// <summary>An automatic save now, as before leaving; it works with automatic saves switched off too.</summary>
        SaveTask SaveAutomatically();

        /// <summary>
        /// Reads and checks a save, and only then gives up the running game and loads the scene. If it fails before that, the running game goes on
        /// untouched.
        /// </summary>
        SaveTask Load(string id);

        SaveTask Rename(string id, string name);
        SaveTask Delete(string id);

        /// <summary>Puts the good save that a <see cref="SaveCondition.Recoverable"/> one replaced back in its place.</summary>
        SaveTask Recover(string id);

        /// <summary>Where exported games go if the player says nothing else, and where <see cref="FilesToImport"/> looks.</summary>
        string SharedFolder { get; }

        /// <summary>Paths of the .chairlift files in <see cref="SharedFolder"/>, the latest first.</summary>
        IReadOnlyList<string> FilesToImport();

        /// <summary>Writes a save to one .chairlift file that can be taken to another computer.</summary>
        /// <param name="path">Null: named after the save, in <see cref="SharedFolder"/>. An existing file is only replaced when its path is given.</param>
        SaveTask Export(string id, string path = null);

        /// <summary>Brings a .chairlift file in as a save of its own. It replaces nothing: if its company is known already it becomes another one.</summary>
        SaveTask Import(string path);

        /// <summary>The picture of a save as PNG or JPEG, or null.</summary>
        byte[] PictureOf(string id);

        /// <summary>
        /// Asked for a picture of the game at every save, automatic ones too: PNG or JPEG, 16:9, at most 512 KB. Null or an exception make a save
        /// without one.
        /// </summary>
        Func<byte[]> TakePicture { get; set; }

        /// <summary>Set while time stands still only because a menu is open: a save then says that it goes on, as the player had it.</summary>
        bool TimeHeld { get; set; }

        /// <summary>Automatic saves: every morning, at the end of a day, after every <see cref="AutosaveMinutes"/> of play and on leaving. Kept for the player, not for the company.</summary>
        bool Autosave { get; set; }

        /// <summary>Minutes of real play between automatic saves; 10 unless changed, kept between <see cref="AutosaveLimits.Least"/> and <see cref="AutosaveLimits.Most"/>.</summary>
        int AutosaveMinutes { get; set; }

        /// <summary>A save has started, by the player or by itself. Its end is <see cref="SaveTask.Finished"/>.</summary>
        event Action<SaveTask> SaveStarted;
    }

    public static class AutosaveLimits
    {
        public const int Default = 10, Least = 5, Most = 60;
    }
}
