// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace Audora.UI.Editors;

public class EqualizerBand : ReactiveObject
{
    private double _gain;
    private readonly Action<int, double> _onGainChanged;

    public EqualizerBand(int bandIndex, string frequencyLabel, Action<int, double> onGainChanged)
    {
        BandIndex = bandIndex;
        FrequencyLabel = frequencyLabel;
        _onGainChanged = onGainChanged;
    }

    public int BandIndex { get; }

    public string FrequencyLabel { get; }

    public double Gain
    {
        get => _gain;
        set
        {
            this.RaiseAndSetIfChanged(ref _gain, value);
            this.RaisePropertyChanged(nameof(GainLabel));
            _onGainChanged(BandIndex, value);
        }
    }

    // e.g. "+6" or "-3" — shown above each slider
    public string GainLabel => _gain > 0 ? $"+{_gain:F0}" : $"{_gain:F0}";
}
