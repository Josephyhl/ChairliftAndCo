using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using static ChairliftCo.Core.Languages.Speech;

namespace ChairliftCo.Core.Saves
{
    /// <summary>
    /// The saves for the game's main thread (M12.6): every call begins a <see cref="SaveTask"/>, the files are worked on by one worker, one thing after
    /// another, and what came of it is told in <see cref="Step"/>. So no save ever overlaps another, and nothing waits for the disk.
    /// </summary>
    public sealed class SaveLibrary
    {
        readonly SaveStore _store;
        readonly ConcurrentQueue<Action> _told = new ConcurrentQueue<Action>();
        Task _last = Task.CompletedTask;
        int _open;

        /// <param name="problem">Why a game cannot be played, or null; see <see cref="SaveStore"/>.</param>
        public SaveLibrary(string folder, string sharedFolder, Func<byte[], int, string> problem = null)
        {
            _store = new SaveStore(folder, problem);
            SharedFolder = sharedFolder;
            Reading = true;
            Begin(_store.List, saves =>
            {
                Reading = false;
                Show(saves);
            }, (_, message) =>
            {
                Reading = false;
                Changed?.Invoke();
            });
        }

        public string SharedFolder { get; }
        public IReadOnlyList<SaveSummary> Saves { get; private set; } = Array.Empty<SaveSummary>();
        public SaveSummary Latest => Saves.FirstOrDefault(s => s.Condition == SaveCondition.Good);
        public bool Reading { get; private set; }

        /// <summary>Something is still being read or written.</summary>
        public bool Busy => _open > 0;

        public event Action Changed;

        /// <summary>Tells what has been finished. Called on the main thread, once a frame.</summary>
        public void Step()
        {
            while (_told.TryDequeue(out var tell)) tell();
        }

        /// <summary>Waits until the disk has everything, and tells it. For the moment before the program ends.</summary>
        public void Finish()
        {
            while (Busy)
            {
                _last.Wait();
                Step();
            }
        }

        void Show(List<SaveSummary> saves)
        {
            Saves = saves;
            Changed?.Invoke();
        }

        /// <summary>Does <paramref name="work"/> on the worker when all before it is done, then one of the others on the main thread.</summary>
        void Begin<TResult>(Func<TResult> work, Action<TResult> then, Action<SaveProblem, string> failed)
        {
            _open++;
            _last = _last.ContinueWith(_ =>
            {
                Action tell;
                try
                {
                    TResult result = work();
                    tell = () => then(result);
                }
                catch (SaveException e)
                {
                    tell = () => failed(e.Problem, e.Message);
                }
                catch (Exception e)
                {
                    tell = () => failed(SaveProblem.Failed, T("Something went wrong in the game itself ({0}).", e.Message));
                }

                _told.Enqueue(() =>
                {
                    _open--;
                    tell();
                });
            }, TaskScheduler.Default);
        }

        /// <summary>A task that changes the saves: the list is read again before it is told.</summary>
        SaveTask Change(SaveTask task, Func<SaveSummary> work, Action<SaveSummary> then = null)
        {
            Begin(() => (Save: work(), All: _store.List()), done =>
            {
                try
                {
                    then?.Invoke(done.Save);
                    Show(done.All);
                }
                finally
                {
                    task.Succeed(done.Save); // whatever a listener does: it is on the disk, and somebody waits for this
                }
            }, (problem, message) => task.Fail(problem, message));
            return task;
        }

        /// <param name="game">Makes the bytes of the game; called on the worker.</param>
        /// <param name="id">The save whose place it takes; null for a new one.</param>
        /// <param name="then">Called before <see cref="SaveTask.Finished"/> when it is safely on the disk.</param>
        public SaveTask Save(SaveTask task, SaveSummary summary, byte[] picture, Func<byte[]> game, string id, Action<SaveSummary> then) => Change(task, () => _store.Save(summary, picture, game(), id), then);

        /// <summary>Reads a game and makes something of it on the worker. The task is not ended when that went well: <paramref name="then"/> goes on with it.</summary>
        public SaveTask Load<T>(SaveTask task, string id, Func<SaveSummary, byte[], T> read, Action<SaveSummary, T> then)
        {
            Begin(() =>
            {
                var (summary, game) = _store.Load(id);
                return (summary, made: read(summary, game));
            }, done => then(done.summary, done.made), (problem, message) => task.Fail(problem, message));
            return task;
        }

        public SaveTask Rename(string id, string name) => Change(new SaveTask(SaveTaskKind.Rename), () => _store.Rename(id, name));

        /// <param name="then">Called before the others hear of it.</param>
        public SaveTask Delete(string id, Action then = null) => Change(new SaveTask(SaveTaskKind.Delete), () =>
        {
            _store.Delete(id);
            return null;
        }, _ => then?.Invoke());

        public SaveTask Recover(string id) => Change(new SaveTask(SaveTaskKind.Recover), () => _store.Recover(id));
        public SaveTask Import(string path) => Change(new SaveTask(SaveTaskKind.Import), () => _store.Import(path));

        public SaveTask Export(string id, string path)
        {
            var task = new SaveTask(SaveTaskKind.Export);
            Begin(() => _store.Export(id, path, SharedFolder), written => task.Succeed(Saves.FirstOrDefault(s => s.Id == id), written), (problem, message) => task.Fail(problem, message));
            return task;
        }

        public IReadOnlyList<string> FilesToImport()
        {
            try
            {
                return Directory.Exists(SharedFolder) ? Directory.GetFiles(SharedFolder, "*" + SaveStore.Extension).OrderByDescending(File.GetLastWriteTimeUtc).ToArray() : Array.Empty<string>();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return Array.Empty<string>();
            }
        }

        public byte[] PictureOf(string id)
        {
            try
            {
                return _store.PictureOf(id);
            }
            catch (SaveException)
            {
                return null;
            }
        }
    }
}
