// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;
using AudioTransformation.Plugin.Encoding;

namespace AudioTransformation.Plugin.Encoding.Formats.Ogg;

public class OggSettingsViewModel : ReactiveObject, IFormatSettingsViewModel
{
    private static readonly (OggMode Mode, string Label)[] Modes =
        [(OggMode.Quality, "Quality"), (OggMode.Bitrate, "Bitrate")];

    public OggSettingsViewModel()
    {
        var count = Modes.Length;
        ModeItems = Modes.Select((m, i) =>
                new SegmentedButtonItem(m.Label, () => Mode = m.Mode, i == 0, i == count - 1))
            .ToList();
        ModeItems[0].IsSelected = true;
    }

    public IReadOnlyList<SegmentedButtonItem> ModeItems { get; }

    public static IReadOnlyList<int> AvailableBitrates { get; } =
        [64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 500];

    public static IReadOnlyList<int> AvailableMinMaxBitrates { get; } =
        [0, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 500];

    public OggMode Mode
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsQualityMode));
            this.RaisePropertyChanged(nameof(IsBitrateMode));
            SyncModeItems(value);
        }
    } = OggMode.Quality;

    public bool IsQualityMode => Mode == OggMode.Quality;
    public bool IsBitrateMode => Mode == OggMode.Bitrate;

    public int Quality
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 6;

    public int TargetBitrate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 192;

    public int MinBitrate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 0;

    public int MaxBitrate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 0;

    private void SyncModeItems(OggMode selected)
    {
        foreach (var (item, mode) in ModeItems.Zip(Modes.Select(m => m.Mode)))
        {
            item.IsSelected = mode == selected;
        }
    }
}