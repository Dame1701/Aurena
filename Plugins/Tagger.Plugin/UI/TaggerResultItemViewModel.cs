// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using ReactiveUI;
using Tagger.Plugin.Services;

namespace Tagger.Plugin.UI;

public enum TaggerItemStatus
{
    Scanning,
    Applied,
    LowConfidence,
    NoMatch,
    Failed,
    Rejected
}

public class TaggerResultItemViewModel : ReactiveObject
{
    private MusicBrainzRecording? _match;
    private TaggerItemStatus _status;

    public TaggerResultItemViewModel(
        string filePath,
        string oldTitle,
        string oldArtist,
        Func<TaggerResultItemViewModel, Task> applyAction,
        Action<TaggerResultItemViewModel> rejectAction)
    {
        FilePath = filePath;
        FileName = Path.GetFileName(filePath);
        OldTitle = oldTitle;
        OldArtist = oldArtist;
        _status = TaggerItemStatus.Scanning;

        var isPending = this.WhenAnyValue(x => x.IsLowConfidence);
        ApplyCommand = ReactiveCommand.CreateFromTask(() => applyAction(this), isPending);
        RejectCommand = ReactiveCommand.Create(() => rejectAction(this), isPending);
    }

    public string FilePath { get; }
    public string FileName { get; }
    public string OldTitle { get; }
    public string OldArtist { get; }

    public MusicBrainzRecording? Match
    {
        get => _match;
        set
        {
            this.RaiseAndSetIfChanged(ref _match, value);
            this.RaisePropertyChanged(nameof(HasMatch));
            this.RaisePropertyChanged(nameof(ProposedTitle));
            this.RaisePropertyChanged(nameof(ProposedArtist));
            this.RaisePropertyChanged(nameof(ConfidenceText));
        }
    }

    public TaggerItemStatus Status
    {
        get => _status;
        set
        {
            this.RaiseAndSetIfChanged(ref _status, value);
            this.RaisePropertyChanged(nameof(IsLowConfidence));
            this.RaisePropertyChanged(nameof(StatusLabel));
        }
    }

    public bool HasMatch => _match is not null;
    public bool IsLowConfidence => _status == TaggerItemStatus.LowConfidence;
    public string ProposedTitle => _match?.Title ?? string.Empty;
    public string ProposedArtist => _match?.Artist ?? string.Empty;
    public string ConfidenceText => _match is not null ? $"{_match.Confidence:P0}" : string.Empty;

    public string StatusLabel => _status switch
    {
        TaggerItemStatus.Scanning => "scanning…",
        TaggerItemStatus.Applied => "applied",
        TaggerItemStatus.LowConfidence => "low confidence",
        TaggerItemStatus.NoMatch => "no match",
        TaggerItemStatus.Failed => "failed",
        TaggerItemStatus.Rejected => "rejected",
        _ => string.Empty
    };

    public ICommand ApplyCommand { get; }
    public ICommand RejectCommand { get; }
}
