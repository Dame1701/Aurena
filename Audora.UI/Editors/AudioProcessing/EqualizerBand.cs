// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace Audora.UI.Editors;

public class EqualizerBand : ReactiveObject
{
    private double _gain;
    private readonly Action<int, double> _onGainChanged;

    public EqualizerBand(int bandIndex, string frequencyLabel, string description, Action<int, double> onGainChanged)
    {
        BandIndex = bandIndex;
        FrequencyLabel = frequencyLabel;
        Description = description;
        _onGainChanged = onGainChanged;
    }

    public int BandIndex { get; }

    public string FrequencyLabel { get; }

    public string Description { get; }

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
    // Round to int first to avoid floating-point "-0" / "+0" artefacts.
    public string GainLabel
    {
        get
        {
            var n = (int)Math.Round(_gain);
            return n > 0 ? $"+{n}" : n < 0 ? $"{n}" : "0";
        }
    }
}
