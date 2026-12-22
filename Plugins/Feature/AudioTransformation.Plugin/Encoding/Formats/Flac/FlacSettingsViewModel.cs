// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI;
using ReactiveUI;

namespace AudioTransformation.Plugin.Encoding.Formats.Flac;

internal class FlacSettingsViewModel : ViewModelBase, IFormatSettingsViewModel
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