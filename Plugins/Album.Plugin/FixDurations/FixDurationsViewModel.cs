// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using ReactiveUI;

namespace Album.Plugin.FixDurations;

public sealed class FixDurationsViewModel : ReactiveObject
{
    private string _currentTrackName = string.Empty;
    private int _processedCount;
    private int _totalCount;
    private bool _isComplete;
    private int _fixedCount;
    private int _unchangedCount;
    private int _failedCount;

    private readonly CancellationTokenSource _cts = new();

    public FixDurationsViewModel()
    {
        CancelCommand = ReactiveCommand.Create(() => _cts.Cancel(),
            this.WhenAnyValue(x => x.IsComplete, complete => !complete));

        CloseCommand = ReactiveCommand.Create(() => { },
            this.WhenAnyValue(x => x.IsComplete));
    }

    public CancellationToken CancellationToken => _cts.Token;

    public string CurrentTrackName
    {
        get => _currentTrackName;
        set => this.RaiseAndSetIfChanged(ref _currentTrackName, value);
    }

    public int ProcessedCount
    {
        get => _processedCount;
        set
        {
            this.RaiseAndSetIfChanged(ref _processedCount, value);
            this.RaisePropertyChanged(nameof(Progress));
            this.RaisePropertyChanged(nameof(StatusText));
        }
    }

    public int TotalCount
    {
        get => _totalCount;
        set
        {
            this.RaiseAndSetIfChanged(ref _totalCount, value);
            this.RaisePropertyChanged(nameof(Progress));
            this.RaisePropertyChanged(nameof(StatusText));
        }
    }

    public double Progress => TotalCount > 0 ? (double)ProcessedCount / TotalCount * 100 : 0;

    public string StatusText => IsComplete
        ? $"Done — {_fixedCount} fixed, {_unchangedCount} unchanged, {_failedCount} failed"
        : $"Track {ProcessedCount} of {TotalCount}";

    public bool IsComplete
    {
        get => _isComplete;
        set
        {
            this.RaiseAndSetIfChanged(ref _isComplete, value);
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

    public void Complete(int fixed_, int unchanged, int failed)
    {
        FixedCount = fixed_;
        UnchangedCount = unchanged;
        FailedCount = failed;
        IsComplete = true;
        CurrentTrackName = string.Empty;
    }
}
