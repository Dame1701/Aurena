// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI;
using ReactiveUI;

namespace AudioTransformation.Plugin.Encoding.Formats.Aiff;

internal class AiffSettingsViewModel : ViewModelBase, IFormatSettingsViewModel
{
    private static readonly (int Bits, string Label)[] Widths = [(16, "16-bit"), (24, "24-bit")];

    public AiffSettingsViewModel()
    {
        var count = Widths.Length;
        BitsPerSampleItems = Widths.Select((w, i) =>
                new SegmentedButtonItem(w.Label, () => BitsPerSample = w.Bits, i == 0, i == count - 1))
            .ToList();
        BitsPerSampleItems[0].IsSelected = true;
    }

    public IReadOnlyList<SegmentedButtonItem> BitsPerSampleItems { get; }

    public int BitsPerSample
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            SyncWidthItems(value);
        }
    } = 16;

    private void SyncWidthItems(int selected)
    {
        foreach (var (item, bits) in BitsPerSampleItems.Zip(Widths.Select(w => w.Bits)))
        {
            item.IsSelected = bits == selected;
        }
    }
}
