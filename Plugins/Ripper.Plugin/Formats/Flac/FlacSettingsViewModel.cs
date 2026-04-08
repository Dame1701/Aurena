// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;
using Ripper.Plugin.Formats;

namespace Ripper.Plugin.Formats.Flac;

public class FlacSettingsViewModel : ReactiveObject, IFormatSettingsViewModel
{
    public int CompressionLevel
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 5;
}
