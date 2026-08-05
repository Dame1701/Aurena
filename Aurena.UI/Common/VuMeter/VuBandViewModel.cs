// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using ReactiveUI;

namespace Aurena.UI.Common;

internal class VuBandViewModel : ViewModelBase
{

    public VuBandViewModel(string frequencyLabel)
    {
        FrequencyLabel = frequencyLabel;
    }

    public string FrequencyLabel { get; }

    /// <summary>Normalised audio level for this band (0 = silence, 1 = full scale).</summary>
    public float Level
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Held peak level that decays slowly — used to draw the peak marker.</summary>
    public float PeakLevel
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}