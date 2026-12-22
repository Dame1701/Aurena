// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI;
using Aurena.Audio.GStreamer.Native;
using ReactiveUI;

namespace AudioTransformation.Plugin.Encoding.Formats.Aac;

internal class AacSettingsViewModel : ViewModelBase, IFormatSettingsViewModel
{
    private static readonly (AacRateControl Mode, string Label)[] RateControls =
        [(AacRateControl.CBR, "CBR"), (AacRateControl.VBR, "VBR")];

    public AacSettingsViewModel()
    {
        var count = RateControls.Length;
        RateControlItems = RateControls.Select((m, i) =>
        {
            var item = new SegmentedButtonItem(m.Label, () => RateControl = m.Mode, i == 0, i == count - 1);
            if (m.Mode == AacRateControl.VBR && !IsFdkAacAvailable)
            {
                item.IsEnabled = false;
            }

            return item;
        }).ToList();
        RateControlItems[0].IsSelected = true;
    }

    public static bool IsFdkAacAvailable { get; } = GstElement.IsAvailable("fdkaacenc");

    public IReadOnlyList<SegmentedButtonItem> RateControlItems { get; }

    public static IReadOnlyList<int> AvailableBitrates { get; } = [64, 96, 128, 160, 192, 256, 320];
    public static IReadOnlyList<int> AvailableVbrPresets { get; } = [1, 2, 3, 4, 5];
    public static IReadOnlyList<int> AvailablePeakBitrates { get; } = [0, 128, 160, 192, 256, 320, 400, 500];

    public AacRateControl RateControl
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsCbrMode));
            this.RaisePropertyChanged(nameof(IsVbrMode));
            SyncRateControlItems(value);
        }
    } = AacRateControl.CBR;

    public bool IsCbrMode => RateControl == AacRateControl.CBR;
    public bool IsVbrMode => RateControl == AacRateControl.VBR;

    public int Bitrate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 256;

    /// <summary>fdkaacenc VBR quality preset 1–5.</summary>
    public int VbrPreset
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 4;

    /// <summary>fdkaacenc VBR peak bitrate in kbps. 0 = no limit.</summary>
    public int PeakBitrate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 0;

    private void SyncRateControlItems(AacRateControl selected)
    {
        foreach (var (item, mode) in RateControlItems.Zip(RateControls.Select(m => m.Mode)))
        {
            item.IsSelected = mode == selected;
        }
    }
}