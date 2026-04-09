// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;
using Ripper.Plugin.Formats;

namespace Ripper.Plugin.Formats.Aac;

public class AacSettingsViewModel : ReactiveObject, IFormatSettingsViewModel
{
    public static IReadOnlyList<int> AvailableBitrates { get; } = [64, 96, 128, 192, 256, 320];

    public int Bitrate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 256;
}
