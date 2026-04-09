// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;
using Ripper.Plugin.Formats;

namespace Ripper.Plugin.Formats.Mp3;

public class Mp3SettingsViewModel : ReactiveObject, IFormatSettingsViewModel
{
    public static IReadOnlyList<int> AvailableBitrates { get; } =
        [32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];

    public static IReadOnlyList<int> AllMinMaxBitrates { get; } =
        [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];

    public static IReadOnlyList<Mp3Mode> AvailableModes { get; } =
        [Mp3Mode.CBR, Mp3Mode.VBR, Mp3Mode.ABR];

    public static IReadOnlyList<Mp3EncodingEngineQuality> AvailableEngineQualities { get; } =
        [Mp3EncodingEngineQuality.Fast, Mp3EncodingEngineQuality.Standard, Mp3EncodingEngineQuality.Best];

    public Mp3Mode Mode
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsCbrMode));
            this.RaisePropertyChanged(nameof(IsVbrMode));
            this.RaisePropertyChanged(nameof(IsAbrMode));
            this.RaisePropertyChanged(nameof(IsVbrOrAbr));
        }
    } = Mp3Mode.CBR;

    public bool IsCbrMode => Mode == Mp3Mode.CBR;
    public bool IsVbrMode => Mode == Mp3Mode.VBR;
    public bool IsAbrMode => Mode == Mp3Mode.ABR;
    public bool IsVbrOrAbr => Mode != Mp3Mode.CBR;

    public int CbrBitrate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 320;

    /// <summary>VBR quality level 0–9, where 0 = best quality.</summary>
    public int VbrQuality
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 2;

    public int AbrMeanBitrate
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(AbrAvailableMinBitrates));
            this.RaisePropertyChanged(nameof(AbrAvailableMaxBitrates));
            // Clamp selected values so they stay valid after the target changes.
            if (VbrMinBitrate > value) VbrMinBitrate = 0;
            if (VbrMaxBitrate != 0 && VbrMaxBitrate < value) VbrMaxBitrate = 0;
        }
    } = 192;

    /// <summary>Min bitrate options: 0 (off) plus all values at or below the ABR target.</summary>
    public IReadOnlyList<int> AbrAvailableMinBitrates =>
        AllMinMaxBitrates.Where(b => b == 0 || b <= AbrMeanBitrate).ToList();

    /// <summary>Max bitrate options: 0 (off) plus all values at or above the ABR target.</summary>
    public IReadOnlyList<int> AbrAvailableMaxBitrates =>
        AllMinMaxBitrates.Where(b => b == 0 || b >= AbrMeanBitrate).ToList();

    public int VbrMinBitrate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 0;

    public int VbrMaxBitrate
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = 0;

    public Mp3EncodingEngineQuality EngineQuality
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = Mp3EncodingEngineQuality.Standard;

    public bool Mono
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = false;
}
