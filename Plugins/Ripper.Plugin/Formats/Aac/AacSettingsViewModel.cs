// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;
using Ripper.Plugin.Formats;

namespace Ripper.Plugin.Formats.Aac;

public class AacSettingsViewModel : ReactiveObject, IFormatSettingsViewModel
{
    public static IReadOnlyList<int> AvailableBitrates { get; } = [64, 96, 128, 160, 192, 256, 320];
    public static IReadOnlyList<AacRateControl> AvailableRateControls { get; } = [AacRateControl.CBR, AacRateControl.VBR];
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
}
