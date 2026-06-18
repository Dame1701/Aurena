using System.Collections.ObjectModel;
using Album.Plugin.Tracks;
using Aurena.Core.Models;

namespace Album.Plugin.Tests;

// A stand-in for the track list the editor workflows reach back into. Holds the tracks and the selected
// collection; the rebuild/sort/move callbacks are no-ops the workflows simply invoke.
internal sealed class FakeEditorHost : IAlbumEditorHost
{
    public ObservableCollection<TrackViewModel> Tracks { get; } = [];

    public TrackCollection? SelectedTrackCollection { get; set; }

    public void RebuildItems()
    {
    }

    public void SyncCollectionHeader()
    {
    }

    public void ResortTracks()
    {
    }

    public void UpdateMoveability()
    {
    }
}

// A scriptable stand-in for the editor's dialogs. ConfirmAsync returns whatever OnConfirm decides (accept
// by default); the progress runners just invoke the supplied work synchronously with throwaway sinks.
internal sealed class FakeEditorDialogs : IEditorDialogs
{
    public Func<string, string, string, Task<bool>> OnConfirm { get; set; } = (_, _, _) => Task.FromResult(true);

    public Task<bool> ConfirmAsync(string title, string message, string confirmText)
    {
        return OnConfirm(title, message, confirmText);
    }

    public Task RunSaveAsync(bool includesFolderMove, Func<ISaveAlbumProgressReporter, Task> work)
    {
        return work(new NoopReporter());
    }

    public Task RunWriteTagsAsync(
        int total, Func<IProgress<(int Current, string TrackName)>, CancellationToken, Task> work)
    {
        return work(new Progress<(int, string)>(), CancellationToken.None);
    }

    private sealed class NoopReporter : ISaveAlbumProgressReporter
    {
        public void BeginStage(SaveAlbumStage stage)
        {
        }

        public void CompleteStage(SaveAlbumStage stage)
        {
        }

        public void FailStage(SaveAlbumStage stage, string error)
        {
        }

        public void ReportMoveProgress(int current, int total, string fileName)
        {
        }
    }
}
