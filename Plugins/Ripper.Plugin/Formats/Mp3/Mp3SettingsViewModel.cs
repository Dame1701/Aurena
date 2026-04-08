// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;
using Ripper.Plugin.Formats;

namespace Ripper.Plugin.Formats.Mp3;

public class Mp3SettingsViewModel : ReactiveObject, IFormatSettingsViewModel
{
    public static IReadOnlyList<int> AvailableBitrates { get; } = [128, 192, 256, 320];

    public int Bitrate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 320;
}
