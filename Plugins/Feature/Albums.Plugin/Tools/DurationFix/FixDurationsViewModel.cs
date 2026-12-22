// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.UI;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using ReactiveUI;

namespace Albums.Plugin.Tools.DurationFix;

internal sealed class FixDurationsViewModel : ViewModelBase
{
    private readonly CancellationTokenSource _cts = new();
    private int _failedCount;
    private int _fixedCount;
    private int _unchangedCount;

    public FixDurationsViewModel(IDispatcher? dispatcher = null) : base(dispatcher)
    {
        CancelCommand = ReactiveCommand.Create(() => _cts.Cancel(),
            this.WhenAnyValue(x => x.IsComplete, complete => !complete));

        CloseCommand = ReactiveCommand.Create(() => { },
            this.WhenAnyValue(x => x.IsComplete));
    }

    public CancellationToken CancellationToken => _cts.Token;

    public string CurrentTrackName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public int ProcessedCount
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(Progress));
            this.RaisePropertyChanged(nameof(StatusText));
        }
    }

    public int TotalCount
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(Progress));
            this.RaisePropertyChanged(nameof(StatusText));
        }
    }

    public double Progress => TotalCount > 0 ? (double)ProcessedCount / TotalCount * 100 : 0;

    public string StatusText => (IsComplete, IsFailed) switch
    {
        (true, true) => "Stopped before every track was checked",
        (true, false) => $"Done — {_fixedCount} fixed, {_unchangedCount} unchanged, {_failedCount} failed",
        _ => $"Track {ProcessedCount} of {TotalCount}"
    };

    // The run itself broke down (as opposed to individual tracks failing), so the counts are not the whole story.
    public bool IsFailed { get; private set; }

    public bool IsComplete
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(StatusText));
        }
    }

    public int FixedCount
    {
        get => _fixedCount;
        set => this.RaiseAndSetIfChanged(ref _fixedCount, value);
    }

    public int UnchangedCount
    {
        get => _unchangedCount;
        set => this.RaiseAndSetIfChanged(ref _unchangedCount, value);
    }

    public int FailedCount
    {
        get => _failedCount;
        set => this.RaiseAndSetIfChanged(ref _failedCount, value);
    }

    public ReactiveCommand<Unit, Unit> CancelCommand { get; }
    public ReactiveCommand<Unit, Unit> CloseCommand { get; }

    // Runs the fix off the UI thread and always ends in a finished dialog: the user can only close it once it
    // is complete, so a run that throws must still complete it.
    public async Task RunAsync(
        Func<IProgress<DurationFixProgress>, CancellationToken, Task<DurationFixResult>> run, ILogger logger)
    {
        var progress = new Progress<DurationFixProgress>(p => OnUi(() =>
        {
            ProcessedCount = p.Current;
            TotalCount = p.Total;
            CurrentTrackName = p.TrackName;
        }));

        try
        {
            var result = await Task.Run(() => run(progress, CancellationToken));
            OnUi(() => Complete(result.Fixed, result.Unchanged, result.Failed));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Fixing track durations failed");
            OnUi(Fail);
        }
    }

    public void Complete(int @fixed, int unchanged, int failed)
    {
        FixedCount = @fixed;
        UnchangedCount = unchanged;
        FailedCount = failed;
        IsComplete = true;
        CurrentTrackName = string.Empty;
    }

    private void Fail()
    {
        IsFailed = true;
        this.RaisePropertyChanged(nameof(IsFailed));
        IsComplete = true;
        CurrentTrackName = string.Empty;
    }
}