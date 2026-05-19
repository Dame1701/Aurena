// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace Album.Plugin.Tools.MergeAlbum;

public sealed class MergeTrackViewModel : ReactiveObject
{
    public MergeTrackViewModel(string originalFilePath, bool isFromSource)
    {
        OriginalFilePath = originalFilePath;
        IsFromSource = isFromSource;
        FileName = Path.GetFileName(originalFilePath);
    }

    public string OriginalFilePath { get; }
    public bool IsFromSource { get; }

    public string TrackNumber
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string DiscNumber
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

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
    } = string.Empty;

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
         FileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0);
}
