// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace Ripper.Plugin.Editor;

public class Mp3SettingsViewModel : ReactiveObject
{
    private int _bitrate = 320;

    public static IReadOnlyList<int> AvailableBitrates { get; } = [128, 192, 256, 320];

    public int Bitrate
    {
        get => _bitrate;
        set => this.RaiseAndSetIfChanged(ref _bitrate, value);
    }
}
