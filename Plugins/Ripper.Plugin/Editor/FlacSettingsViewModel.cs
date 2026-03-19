// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace Ripper.Plugin.Editor;

public class FlacSettingsViewModel : ReactiveObject
{
    private int _compressionLevel = 5;

    public int CompressionLevel
    {
        get => _compressionLevel;
        set => this.RaiseAndSetIfChanged(ref _compressionLevel, value);
    }
}
