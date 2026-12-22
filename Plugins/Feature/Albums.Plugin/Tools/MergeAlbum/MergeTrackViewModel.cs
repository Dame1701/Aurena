// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.UI;
using ReactiveUI;

namespace Albums.Plugin.Tools.MergeAlbum;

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

    public MergeTrackPlan ToPlan()
        => new(
            OriginalFilePath,
            IsFromSource ? Path.GetFileName(OriginalFilePath) : FileName,
            ToNumber(TrackNumber, 0),
            ToNumber(DiscNumber, 1),
            TrackName);

    // NumericUpDown can hold a negative or fractional value; the sidecar field is unsigned.
    private static uint ToNumber(decimal? value, uint whenBlank)
        => value is null ? whenBlank : (uint)Math.Clamp(value.Value, 0m, uint.MaxValue);

    public bool HasInvalidFileName =>
        !IsFromSource &&
        (string.IsNullOrWhiteSpace(FileName) ||
         FileName != FileUtilities.SanitizeFileName(FileName));
}