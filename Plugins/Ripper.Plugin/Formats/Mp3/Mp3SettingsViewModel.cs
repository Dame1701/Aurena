// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;
using Ripper.Plugin.Editor;
using Ripper.Plugin.Formats;

namespace Ripper.Plugin.Formats.Mp3;

public class Mp3SettingsViewModel : ReactiveObject, IFormatSettingsViewModel
{
    private static readonly (Mp3Mode Mode, string Label)[] Modes =
        [(Mp3Mode.CBR, "CBR"), (Mp3Mode.VBR, "VBR"), (Mp3Mode.ABR, "ABR")];

    public Mp3SettingsViewModel()
    {
        var count = Modes.Length;
        ModeItems = Modes.Select((m, i) =>
            new SegmentedButtonItem(m.Label, () => Mode = m.Mode, isFirst: i == 0, isLast: i == count - 1))
            .ToList();
        ModeItems[0].IsSelected = true;
    }

    public IReadOnlyList<SegmentedButtonItem> ModeItems { get; }

    public static IReadOnlyList<int> AvailableBitrates { get; } =
        [32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];

    public static IReadOnlyList<int> AllMinMaxBitrates { get; } =
        [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];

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
            this.RaisePropertyChanged(nameof(AvailableMinBitrates));
            this.RaisePropertyChanged(nameof(AvailableMaxBitrates));
            SyncModeItems(value);
        }
    } = Mp3Mode.CBR;

    private void SyncModeItems(Mp3Mode selected)
    {
        foreach (var (item, mode) in ModeItems.Zip(Modes.Select(m => m.Mode)))
            item.IsSelected = mode == selected;
    }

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
            this.RaisePropertyChanged(nameof(AvailableMinBitrates));
            this.RaisePropertyChanged(nameof(AvailableMaxBitrates));
            // Clamp selected values so they stay valid after the target changes.
            if (VbrMinBitrate > value) VbrMinBitrate = 0;
            if (VbrMaxBitrate != 0 && VbrMaxBitrate < value) VbrMaxBitrate = 0;
        }
    } = 192;

    /// <summary>Min bitrate override options. ABR filters to values at or below the target; VBR uses the full list.</summary>
    public IReadOnlyList<int> AvailableMinBitrates => Mode == Mp3Mode.ABR
        ? AllMinMaxBitrates.Where(b => b == 0 || b <= AbrMeanBitrate).ToList()
        : AllMinMaxBitrates;

    /// <summary>Max bitrate override options. ABR filters to values at or above the target; VBR uses the full list.</summary>
    public IReadOnlyList<int> AvailableMaxBitrates => Mode == Mp3Mode.ABR
        ? AllMinMaxBitrates.Where(b => b == 0 || b >= AbrMeanBitrate).ToList()
        : AllMinMaxBitrates;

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
