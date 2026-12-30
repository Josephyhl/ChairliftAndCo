using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ChairliftCo.Core.Companies;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Saves
{
    /// <summary>
    /// The folder with the saves (M12.6, M12.7). Every save is one file, named by its id. A new one is written beside its place, read back and only then
    /// moved there; the one it replaces stays as its backup. Whatever moment the power goes, a good file is left and <see cref="List"/> finds it.
    /// All of it blocks, so it belongs on a worker thread, one call at a time.
    /// </summary>
    public sealed class SaveStore
    {
        public const string Extension = ".chairlift", BackupExtension = ".backup", TempExtension = ".tmp";

        /// <summary>What a save is called whose own name cannot be read, or cannot be a name.</summary>
        public const string UnreadableName = "Unreadable save", ImportedName = "Imported";

        /// <summary>Automatic saves kept of a company; season ends are kept apart from them.</summary>
        public const int AutomaticKept = 5;

        readonly string _folder;
        readonly Func<byte[], int, string> _problem;
        readonly Dictionary<string, (long Length, DateTime Written, SaveSummary Summary)> _checked = new Dictionary<string, (long, DateTime, SaveSummary)>();

        /// <param name="problem">Why a game that was read (bytes and schema version) cannot be played, or null: asked before an import is taken in.</param>
        public SaveStore(string folder, Func<byte[], int, string> problem = null)
        {
            _folder = folder ?? throw new ArgumentNullException(nameof(folder));
            _problem = problem;
        }

        public string Folder => _folder;

        string PathOf(string id)
        {
            if (!IsId(id)) throw new SaveException(SaveProblem.Missing, T("This save is not there any more."));
            return Path.Combine(_folder, id + Extension);
        }

        /// <summary>Ids are file names too, so they are letters a–f and digits and nothing else.</summary>
        public static bool IsId(string id) => id != null && id.Length == 32 && id.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');

        public static string NewId() => Guid.NewGuid().ToString("N");

        /// <summary>All saves, the latest first, every file read to its end once. Puts right what an interrupted write has left.</summary>
        public List<SaveSummary> List()
        {
            var saves = new List<SaveSummary>();
            if (!Directory.Exists(_folder)) return saves;
            Tidy();
            foreach (string path in Directory.GetFiles(_folder, "*" + Extension))
            {
                string id = Path.GetFileNameWithoutExtension(path);
                if (IsId(id)) saves.Add(Look(id, path));
            }

            saves.Sort((a, b) => b.SavedAtUtc != a.SavedAtUtc ? b.SavedAtUtc.CompareTo(a.SavedAtUtc) : string.CompareOrdinal(a.Id, b.Id));
            return saves;
        }

        SaveSummary Look(string id, string path)
        {
            var file = new FileInfo(path);
            if (_checked.TryGetValue(id, out var known) && known.Length == file.Length && known.Written == file.LastWriteTimeUtc && known.Summary.Condition == SaveCondition.Good) return known.Summary;
            SaveSummary summary;
            try
            {
                using var stream = Open(path);
                summary = SaveFile.Check(stream).Summary;
                summary.Condition = summary.SchemaVersion > SaveSchema.Current ? SaveCondition.Newer : SaveCondition.Good;
            }
            catch (NewerSaveException e)
            {
                summary = new SaveSummary { SchemaVersion = e.SchemaVersion, Condition = SaveCondition.Newer };
            }
            catch (SaveFormatException)
            {
                summary = FrontOf(path) ?? new SaveSummary();
                summary.Condition = IsGood(BackupOf(path)) ? SaveCondition.Recoverable : SaveCondition.Damaged;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                summary = new SaveSummary { Condition = SaveCondition.Damaged };
            }

            summary.Id = id;
            summary.SizeBytes = file.Length;
            if (string.IsNullOrEmpty(summary.Name)) summary.Name = UnreadableName;
            if (summary.SavedAtUtc == default) summary.SavedAtUtc = file.LastWriteTimeUtc;
            _checked[id] = (file.Length, file.LastWriteTimeUtc, summary);
            return summary;
        }

        static SaveSummary FrontOf(string path)
        {
            try
            {
                using var stream = Open(path);
                return SaveFile.ReadFront(stream, picture: false).Summary;
            }
            catch (Exception e) when (e is SaveFormatException || e is NewerSaveException || e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
        }

        static bool IsGood(string path)
        {
            if (!File.Exists(path)) return false;
            try
            {
                using var stream = Open(path);
                SaveFile.Check(stream);
                return true;
            }
            catch (Exception e) when (e is SaveFormatException || e is NewerSaveException || e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        static FileStream Open(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        static string BackupOf(string path) => path + BackupExtension;
        static string TempOf(string path) => path + TempExtension;

        /// <summary>
        /// A write was interrupted if a temporary file is there, or a backup without its save. A good new file takes its place; otherwise the old one comes back.
        /// A file that another program holds on to waits for the next time.
        /// </summary>
        void Tidy()
        {
            foreach (string temp in Directory.GetFiles(_folder, "*" + Extension + TempExtension))
            {
                string path = temp.Substring(0, temp.Length - TempExtension.Length);
                Try(() =>
                {
                    if (!File.Exists(path) && IsGood(temp)) File.Move(temp, path);
                    else File.Delete(temp);
                });
            }

            foreach (string backup in Directory.GetFiles(_folder, "*" + Extension + BackupExtension))
            {
                string path = backup.Substring(0, backup.Length - BackupExtension.Length);
                if (!File.Exists(path)) Try(() => File.Move(backup, path));
            }
        }

        /// <summary>Something that can as well be done the next time.</summary>
        static void Try(Action act)
        {
            try
            {
                act();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
            }
        }

        /// <summary>
        /// Puts a file in its place: written beside it, forced to the disk, read back, and then moved. Until the last move the old file is whole, there or
        /// as its backup.
        /// </summary>
        void Place(string path, Action<Stream> write)
        {
            string temp = TempOf(path), backup = BackupOf(path);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    write(stream);
                    stream.Flush(flushToDisk: true);
                }

                if (!IsGood(temp)) throw new IOException("What was written cannot be read back.");
                if (File.Exists(path))
                {
                    if (IsGood(path) || !File.Exists(backup))
                    {
                        File.Delete(backup);
                        File.Move(path, backup);
                    }
                    else File.Delete(path); // damaged: its good backup is worth more
                }

                File.Move(temp, path);
            }
            catch
            {
                Try(() =>
                {
                    if (!File.Exists(path) && File.Exists(backup)) File.Move(backup, path);
                    File.Delete(temp);
                });
                throw;
            }
        }

        /// <summary>Saves a game. With an id it takes that save's place; without, it is a new one, and automatic saves beyond the latest five go.</summary>
        public SaveSummary Save(SaveSummary summary, byte[] picture, byte[] game, string id = null) => Guard(() =>
        {
            string target = id ?? NewId(), path = PathOf(target);
            if (id != null && !File.Exists(path)) throw Missing();
            Place(path, stream => SaveFile.Write(stream, summary, picture, game, SaveSchema.Current));
            var saved = Look(target, path);
            if (saved.Kind == SaveKind.Automatic) Prune(saved);
            return saved;
        });

        /// <summary>The one just made always stays, also when the computer's clock was set back and the others look later.</summary>
        void Prune(SaveSummary latest)
        {
            foreach (var old in List().Where(s => s.Kind == SaveKind.Automatic && s.CompanyId == latest.CompanyId && s.Condition == SaveCondition.Good && s.Id != latest.Id).Skip(AutomaticKept - 1)) Try(() => Remove(old.Id));
        }

        /// <summary>The game of a save and what is known of it. Checked to its last byte; it changes nothing on the disk.</summary>
        public (SaveSummary Summary, byte[] Game) Load(string id) => Guard(() =>
        {
            string path = PathOf(id);
            if (!File.Exists(path)) throw Missing();
            try
            {
                var (front, game) = Read(path);
                front.Summary.Id = id;
                return (front.Summary, game);
            }
            catch (SaveFormatException) when (IsGood(BackupOf(path)))
            {
                throw new SaveException(SaveProblem.Damaged, T("This save is damaged. The one it replaced is still good and can be brought back."));
            }
        });

        static (SaveFile.Front, byte[]) Read(string path)
        {
            using var stream = Open(path);
            var front = SaveFile.ReadFront(stream, picture: true);
            if (front.SchemaVersion > SaveSchema.Current) throw new NewerSaveException(front.SchemaVersion);
            return (front, SaveFile.ReadGame(stream, front));
        }

        public byte[] PictureOf(string id) => Guard(() =>
        {
            using var stream = Open(PathOf(id));
            var picture = SaveFile.ReadFront(stream, picture: true).Picture;
            return SaveFile.CanBeShown(picture) ? picture : null;
        });

        public SaveSummary Rename(string id, string name) => Guard(() =>
        {
            string path = PathOf(id);
            if (!File.Exists(path)) throw Missing();
            byte[] before = File.ReadAllBytes(path);
            Place(path, stream => SaveFile.Rewrite(new MemoryStream(before), stream, s =>
            {
                s.Name = name.Trim();
                return s;
            }));
            return Look(id, path);
        });

        public void Delete(string id) => Guard(() =>
        {
            if (!File.Exists(PathOf(id))) throw Missing();
            Remove(id);
            return true;
        });

        void Remove(string id)
        {
            string path = PathOf(id);
            File.Delete(BackupOf(path)); // first: a backup without its save would come back
            File.Delete(path);
            _checked.Remove(id);
        }

        /// <summary>The backup of a damaged save takes its place again.</summary>
        public SaveSummary Recover(string id) => Guard(() =>
        {
            string path = PathOf(id), backup = BackupOf(path);
            if (!IsGood(backup)) throw new SaveException(SaveProblem.Damaged, T("There is no good save to bring back."));
            if (!IsGood(path))
            {
                File.Delete(path);
                File.Move(backup, path);
            }

            return Look(id, path);
        });

        /// <summary>Copies a save to a file for elsewhere.</summary>
        /// <param name="path">Null: a new file in <paramref name="folder"/>, named after the save.</param>
        public string Export(string id, string path, string folder) => Guard(() =>
        {
            string from = PathOf(id);
            if (!File.Exists(from)) throw Missing();
            var summary = Read(from).Item1.Summary; // nothing damaged goes out
            if (path == null)
            {
                Directory.CreateDirectory(folder);
                string name = FileName(summary.CompanyName + " - " + summary.Name);
                path = Path.Combine(folder, name + Extension);
                for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, name + " " + i + Extension);
            }
            else if (!path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)) path += Extension;

            string temp = path + TempExtension;
            File.Copy(from, temp, overwrite: true);
            if (!IsGood(temp))
            {
                File.Delete(temp);
                throw new IOException("What was written cannot be read back.");
            }

            File.Delete(path);
            File.Move(temp, path);
            return path;
        });

        /// <summary>A name that is a file on every system: no separators, no signs Windows refuses, nothing hidden, not too long.</summary>
        public static string FileName(string name)
        {
            var letters = name.Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == '\'' || c == '&' ? c : ' ').ToArray();
            string clean = string.Join(" ", new string(letters).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            if (clean.Length > 80) clean = clean.Substring(0, 80).Trim();
            return clean.Length == 0 ? "Save" : clean;
        }

        /// <summary>
        /// Takes a file in as a save of its own. The file is believed in nothing: it is read within bounds, checked, unpacked, checked again as a game,
        /// and written anew. A company that is here already comes in as another one.
        /// </summary>
        public SaveSummary Import(string path) => Guard(() =>
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) throw new SaveException(SaveProblem.Missing, T("The file is not there."));
            SaveFile.Front front;
            byte[] game;
            try
            {
                (front, game) = Read(path);
            }
            catch (SaveFormatException e)
            {
                throw new SaveException(SaveProblem.NotASave, T("This file cannot be brought in. {0}", Retell(e.Message)), e);
            }

            string problem = _problem?.Invoke(game, front.SchemaVersion);
            if (problem != null) throw new SaveException(SaveProblem.NotASave, T("This file cannot be brought in. {0}", problem));
            var summary = front.Summary;
            summary.Name = NewCompany.ProblemWithName(summary.Name, "save") == null ? summary.Name : ImportedName;
            summary.Kind = SaveKind.Manual;
            if (!IsId(summary.CompanyId) || List().Any(s => s.CompanyId == summary.CompanyId)) summary.CompanyId = NewId();
            string id = NewId();
            Place(PathOf(id), stream => SaveFile.Write(stream, summary, front.Picture, game, front.SchemaVersion));
            return Look(id, PathOf(id));
        });

        static SaveException Missing() => new SaveException(SaveProblem.Missing, T("This save is not there any more."));

        /// <summary>Turns whatever goes wrong with a file into a problem and a sentence for the player.</summary>
        static TResult Guard<TResult>(Func<TResult> act)
        {
            try
            {
                return act();
            }
            catch (SaveFormatException e)
            {
                throw new SaveException(SaveProblem.Damaged, T("This save is damaged and cannot be read."), e);
            }
            catch (NewerSaveException e)
            {
                throw new SaveException(SaveProblem.NewerVersion, T("This save comes from a later version of the game. Update the game to play it."), e);
            }
            catch (UnauthorizedAccessException e)
            {
                throw new SaveException(SaveProblem.Disk, T("The game may not write there. Look at the permissions of the folder."), e);
            }
            catch (FileNotFoundException e)
            {
                throw new SaveException(SaveProblem.Missing, T("This save is not there any more."), e);
            }
            catch (IOException e)
            {
                throw new SaveException(SaveProblem.Disk, T("The disk could not be read or written. Is there enough space?"), e);
            }
        }
    }

    /// <summary>Something with a save did not work: what <see cref="SaveTask.Fail"/> is told.</summary>
    public sealed class SaveException : Exception
    {
        public SaveException(SaveProblem problem, string message, Exception inner = null) : base(message, inner) => Problem = problem;
        public SaveProblem Problem { get; }
    }
}
