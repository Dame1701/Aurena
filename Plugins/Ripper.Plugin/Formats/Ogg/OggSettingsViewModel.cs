// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;
using Ripper.Plugin.Formats;

namespace Ripper.Plugin.Formats.Ogg;

public class OggSettingsViewModel : ReactiveObject, IFormatSettingsViewModel
{
    public static IReadOnlyList<int> AvailableBitrates { get; } =
        [64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 500];

    public static IReadOnlyList<int> AvailableMinMaxBitrates { get; } =
        [0, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 500];

    public static IReadOnlyList<OggMode> AvailableModes { get; } =
        [OggMode.Quality, OggMode.Bitrate];

    public OggMode Mode
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsQualityMode));
            this.RaisePropertyChanged(nameof(IsBitrateMode));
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
}
