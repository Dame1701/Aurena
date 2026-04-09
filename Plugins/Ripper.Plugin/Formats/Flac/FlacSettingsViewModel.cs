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

    public bool MidSideStereo
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public bool LooseMidSideStereo
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = false;

    public bool StreamableSubset
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;
}
