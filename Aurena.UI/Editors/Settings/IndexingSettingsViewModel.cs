// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.UI.Threading;
using Avalonia.Threading;
using ReactiveUI;

namespace Aurena.UI.Editors;

// Drives the "Indexing" settings panel: one button that forces a full search-index rebuild across every
// registered index owner (album, retro, …). Each owner wipes its index and re-indexes the whole database,
// so entries already indexed are re-indexed too — the manual "force reindex" after an indexing change, now
// a button. Rebuilders run one at a time so the LibraryIndexingProgressEvent stream they emit can be
// attributed to the library currently building; the bound progress bar reflects it live. ReactiveCommand
// disables the button until every rebuild completes, then it re-enables.
internal class IndexingSettingsViewModel : ReactiveObject
{
    private readonly IDispatcher _dispatcher;
    private readonly IReadOnlyList<ISearchIndexRebuilder> _rebuilders;
    private string _currentLabel = string.Empty;
    private bool _isRebuilding;
    private double _progress;
    private string _status = string.Empty;

    public IndexingSettingsViewModel() : this([], DesignStubs.MessageBus, Dispatcher.UIThread)
    {
    }

    public IndexingSettingsViewModel(
        IEnumerable<ISearchIndexRebuilder> rebuilders, IMemoryMessageBus messageBus, IDispatcher dispatcher)
    {
        _rebuilders = rebuilders.ToArray();
        _dispatcher = dispatcher;
        messageBus.Subscribe<LibraryIndexingProgressEvent>(OnIndexingProgress);

        // ReactiveCommand reports CanExecute=false while the task runs, so the bound button disables
        // itself for the duration and re-enables when every rebuild completes.
        RebuildCommand = ReactiveCommand.CreateFromTask(RebuildAllAsync);
    }

    public ReactiveCommand<Unit, Unit> RebuildCommand { get; }

    public bool IsRebuilding
    {
        get => _isRebuilding;
        private set => this.RaiseAndSetIfChanged(ref _isRebuilding, value);
    }

    // 0..1 fraction for the progress bar.
    public double Progress
    {
        get => _progress;
        private set => this.RaiseAndSetIfChanged(ref _progress, value);
    }

    public string Status
    {
        get => _status;
        private set => this.RaiseAndSetIfChanged(ref _status, value);
    }

    private void OnIndexingProgress(LibraryIndexingProgressEvent e)
    {
        if (!_isRebuilding)
        {
            return;
        }

        // The build publishes from a background thread; marshal to the UI thread to touch bound state.
        _dispatcher.InvokeAsync(() =>
        {
            if (e.Total <= 0)
            {
                Progress = 0;
                Status = $"Preparing {_currentLabel}…";
                return;
            }

            Progress = (double)e.Current / e.Total;
            Status = $"Rebuilding {_currentLabel}… {Progress:P0}";
        });
    }

    private async Task RebuildAllAsync()
    {
        IsRebuilding = true;
        Progress = 0;

        try
        {
            foreach (var rebuilder in _rebuilders)
            {
                _currentLabel = rebuilder.Label;
                Status = $"Rebuilding {rebuilder.Label}…";

                // Off the UI thread: with no captured SynchronizationContext the rebuild's internal awaits
                // continue on the thread pool, keeping the (potentially long) index work off the UI thread.
                await Task.Run(() => rebuilder.RebuildAsync(CancellationToken.None));
            }

            Progress = 1;
            Status = "Search index rebuilt.";
        }
        catch (Exception ex)
        {
            Status = $"Rebuild failed: {ex.Message}";
        }
        finally
        {
            IsRebuilding = false;
        }
    }
}
