// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;
using Ripper.Plugin.Formats;

namespace Ripper.Plugin.Formats.Ogg;

public class OggSettingsViewModel : ReactiveObject, IFormatSettingsViewModel
{
    public int Quality
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 6;
}
