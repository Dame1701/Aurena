// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace Ripper.Plugin.Editor;

public class Mp3SettingsViewModel : ReactiveObject
{
    public static IReadOnlyList<int> AvailableBitrates { get; } = [128, 192, 256, 320];

    public int Bitrate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 320;
}