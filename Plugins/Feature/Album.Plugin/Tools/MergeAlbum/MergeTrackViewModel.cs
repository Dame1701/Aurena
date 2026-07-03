// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI;
using Aurena.Core;
using ReactiveUI;

namespace Album.Plugin.Tools.MergeAlbum;

internal sealed class MergeTrackViewModel : ViewModelBase
{
    public MergeTrackViewModel(string originalFilePath, bool isFromSource)
    {
        OriginalFilePath = originalFilePath;
        IsFromSource = isFromSource;
        FileName = Path.GetFileName(originalFilePath);
    }

    public string OriginalFilePath { get; }
    public bool IsFromSource { get; }

    public decimal? TrackNumber
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public decimal? DiscNumber
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string TrackName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string FileName
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(HasInvalidFileName));
        }
    }

    public bool HasConflict
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string ConflictMessage
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool HasInvalidFileName =>
        !IsFromSource &&
        (string.IsNullOrWhiteSpace(FileName) ||
         FileName != FileUtilities.SanitizeFileName(FileName));
}