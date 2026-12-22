// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI;
using ReactiveUI;

namespace AudioTransformation.Plugin.Encoding.Formats.Opus;

internal class OpusSettingsViewModel : ViewModelBase, IFormatSettingsViewModel
{
    private static readonly (OpusBitrateMode Mode, string Label)[] Modes =
    [
        (OpusBitrateMode.ConstrainedVbr, "Constrained VBR"),
        (OpusBitrateMode.Vbr, "VBR"),
        (OpusBitrateMode.Cbr, "CBR")
    ];

    public OpusSettingsViewModel()
    {
        var count = Modes.Length;
        BitrateModeItems = Modes.Select((m, i) =>
                new SegmentedButtonItem(m.Label, () => BitrateMode = m.Mode, i == 0, i == count - 1))
            .ToList();
        BitrateModeItems[0].IsSelected = true;
    }

    public IReadOnlyList<SegmentedButtonItem> BitrateModeItems { get; }

    // Opus reaches transparency for most music lower than AAC does, so the useful range sits below the one
    // the lossy profiles offer; 510 is the practical stereo ceiling (the element allows 650, which is only
    // reachable with more channels).
    public static IReadOnlyList<int> AvailableBitrates { get; } =
        [64, 80, 96, 112, 128, 160, 192, 256, 320, 510];

    public OpusBitrateMode BitrateMode
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            SyncModeItems(value);
        }
    } = OpusBitrateMode.ConstrainedVbr;

    public int Bitrate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 128;

    public int Complexity
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 10;

    private void SyncModeItems(OpusBitrateMode selected)
    {
        foreach (var (item, mode) in BitrateModeItems.Zip(Modes.Select(m => m.Mode)))
        {
            item.IsSelected = mode == selected;
        }
    }
}
