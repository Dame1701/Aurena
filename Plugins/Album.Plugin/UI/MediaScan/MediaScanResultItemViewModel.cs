// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Album.Plugin.Integrations.MusicBrainz;
using ReactiveUI;

namespace Album.Plugin.UI.MediaScan;

public enum MediaScanItemStatus
{
    Scanning,
    Applied,
    LowConfidence,
    NoMatch,
    Failed,
    Rejected
}

public class MediaScanResultItemViewModel : ReactiveObject
{
    private MusicBrainzRecording? _match;
    private MediaScanItemStatus _status;

    public MediaScanResultItemViewModel(
        string filePath,
        string oldTitle,
        string oldArtist,
        Func<MediaScanResultItemViewModel, Task> applyAction,
        Action<MediaScanResultItemViewModel> rejectAction)
    {
        FilePath = filePath;
        FileName = Path.GetFileName(filePath);
        OldTitle = oldTitle;
        OldArtist = oldArtist;
        _status = MediaScanItemStatus.Scanning;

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

    public MediaScanItemStatus Status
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
    public bool IsLowConfidence => _status == MediaScanItemStatus.LowConfidence;
    public string ProposedTitle => _match?.Title ?? string.Empty;
    public string ProposedArtist => _match?.Artist ?? string.Empty;
    public string ConfidenceText => _match is not null ? $"{_match.Confidence:P0}" : string.Empty;

    public string StatusLabel => _status switch
    {
        MediaScanItemStatus.Scanning => "scanning…",
        MediaScanItemStatus.Applied => "applied",
        MediaScanItemStatus.LowConfidence => "low confidence",
        MediaScanItemStatus.NoMatch => "no match",
        MediaScanItemStatus.Failed => "failed",
        MediaScanItemStatus.Rejected => "rejected",
        _ => string.Empty
    };

    public ICommand ApplyCommand { get; }
    public ICommand RejectCommand { get; }
}