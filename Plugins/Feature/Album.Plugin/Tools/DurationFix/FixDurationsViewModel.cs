// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI;
using System.Reactive;
using ReactiveUI;

namespace Album.Plugin.Tools.DurationFix;

internal sealed class FixDurationsViewModel : ViewModelBase
{
    private readonly CancellationTokenSource _cts = new();
    private int _failedCount;
    private int _fixedCount;
    private int _unchangedCount;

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

    public string StatusText => IsComplete
        ? $"Done — {_fixedCount} fixed, {_unchangedCount} unchanged, {_failedCount} failed"
        : $"Track {ProcessedCount} of {TotalCount}";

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

    public void Complete(int @fixed, int unchanged, int failed)
    {
        FixedCount = @fixed;
        UnchangedCount = unchanged;
        FailedCount = failed;
        IsComplete = true;
        CurrentTrackName = string.Empty;
    }
}