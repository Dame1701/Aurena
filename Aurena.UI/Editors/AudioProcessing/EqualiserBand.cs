// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using ReactiveUI;

namespace Aurena.UI.Editors;

internal class EqualiserBand(int bandIndex,
    string frequencyLabel,
    string description,
    Action<int, double> onGainChanged,
    double initialGain = 0)
    : ReactiveObject
{
    private double _gain = initialGain;

    // Set the backing field directly so seeding the saved curve at startup doesn't fire the change
    // callback (which would publish events and trigger a persistence write before anything moved).

    public int BandIndex { get; } = bandIndex;

    public string FrequencyLabel { get; } = frequencyLabel;

    public string Description { get; } = description;

    public double Gain
    {
        get => _gain;
        set
        {
            this.RaiseAndSetIfChanged(ref _gain, value);
            this.RaisePropertyChanged(nameof(GainLabel));
            onGainChanged(BandIndex, value);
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

    /// <summary>
    ///     Move the slider to reflect a preset/auto curve without firing the change callback — the
    ///     engine already received those gains via the unified gains event, so re-publishing per band
    ///     would be redundant (and would clobber the selected-preset name as if the user had dragged).
    /// </summary>
    public void SetGainSilent(double gain)
    {
        this.RaiseAndSetIfChanged(ref _gain, gain, nameof(Gain));
        this.RaisePropertyChanged(nameof(GainLabel));
    }
}