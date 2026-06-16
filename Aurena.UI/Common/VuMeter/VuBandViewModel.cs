// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace Aurena.UI.Common;

internal class VuBandViewModel : ReactiveObject
{
    private float _level;
    private float _peakLevel;

    public VuBandViewModel(string frequencyLabel)
    {
        FrequencyLabel = frequencyLabel;
    }

    public string FrequencyLabel { get; }

    /// <summary>Normalised audio level for this band (0 = silence, 1 = full scale).</summary>
    public float Level
    {
        get => _level;
        set => this.RaiseAndSetIfChanged(ref _level, value);
    }

    /// <summary>Held peak level that decays slowly — used to draw the peak marker.</summary>
    public float PeakLevel
    {
        get => _peakLevel;
        set => this.RaiseAndSetIfChanged(ref _peakLevel, value);
    }
}