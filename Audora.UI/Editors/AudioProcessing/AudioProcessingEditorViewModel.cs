// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Material.Icons;
using ReactiveUI;

namespace Audora.UI.Editors;

public class AudioProcessingEditorViewModel : EditorViewModel
{
    private readonly IMemoryMessageBus _messageBus;

    // GStreamer equalizer-10bands fixed centre frequencies
    private static readonly string[] BandFrequencies =
        ["29 Hz", "59 Hz", "119 Hz", "237 Hz", "474 Hz", "947 Hz", "1.9 kHz", "3.8 kHz", "7.5 kHz", "15 kHz"];

    public AudioProcessingEditorViewModel(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;

        Bands = BandFrequencies
            .Select((freq, i) => new EqualizerBand(i, freq, OnBandGainChanged))
            .ToArray();

        ResetCommand = ReactiveCommand.Create(ResetAllBands);
    }

    public override MaterialIconKind Icon => MaterialIconKind.EqualiserVertical;
    public override string FriendlyName => "Audio Processing";
    public override string EditorName => "AudioProcessing";

    public EqualizerBand[] Bands { get; }

    public ICommand ResetCommand { get; }

    private void OnBandGainChanged(int bandIndex, double gain)
    {
        _messageBus.Publish(new EqualizerBandChangedEvent(bandIndex, gain));
    }

    private void ResetAllBands()
    {
        foreach (var band in Bands)
            band.Gain = 0;
    }
}
