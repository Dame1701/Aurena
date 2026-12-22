// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI;
using ReactiveUI;

namespace AudioTransformation.Plugin.Encoding.Formats.WavPack;

internal class WavPackSettingsViewModel : ViewModelBase, IFormatSettingsViewModel
{
    private static readonly (WavPackCompressionMode Mode, string Label)[] Modes =
    [
        (WavPackCompressionMode.Fast, "Fast"),
        (WavPackCompressionMode.Normal, "Normal"),
        (WavPackCompressionMode.High, "High"),
        (WavPackCompressionMode.VeryHigh, "Very high")
    ];

    public WavPackSettingsViewModel()
    {
        var count = Modes.Length;
        ModeItems = Modes.Select((m, i) =>
                new SegmentedButtonItem(m.Label, () => Mode = m.Mode, i == 0, i == count - 1))
            .ToList();
        ModeItems[1].IsSelected = true;
    }

    public IReadOnlyList<SegmentedButtonItem> ModeItems { get; }

    public WavPackCompressionMode Mode
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            SyncModeItems(value);
        }
    } = WavPackCompressionMode.Normal;

    public int ExtraProcessing
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 0;

    private void SyncModeItems(WavPackCompressionMode selected)
    {
        foreach (var (item, mode) in ModeItems.Zip(Modes.Select(m => m.Mode)))
        {
            item.IsSelected = mode == selected;
        }
    }
}
