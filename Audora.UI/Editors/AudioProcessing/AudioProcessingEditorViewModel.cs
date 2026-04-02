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
    // Standard ISO octave band labels. GStreamer's equalizer-10bands uses fixed centre
    // frequencies (29, 59, 119, 237, 474, 947, 1889, 3770, 7523, 15011 Hz) which are
    // close approximations of these standard bands — band indices map 1-to-1.
    private static readonly (string Label, string Description)[] BandDefinitions =
    [
        ("31 Hz", "Sub-bass — rumble, deep bass"),
        ("62 Hz", "Bass thump — kick drum, deep synth"),
        ("125 Hz", "Bass warmth"),
        ("250 Hz", "Low mids — body of instruments"),
        ("500 Hz", "Midrange"),
        ("1 kHz", "Core vocal / instrument presence"),
        ("2 kHz", "Clarity, attack"),
        ("4 kHz", "Presence, definition"),
        ("8 kHz", "Treble brightness"),
        ("16 kHz", "Air / sparkle")
    ];

    private readonly IMemoryMessageBus _messageBus;

    // Parameterless constructor for the Avalonia designer
    public AudioProcessingEditorViewModel() : this(new NullMessageBus())
    {
    }

    public AudioProcessingEditorViewModel(IMemoryMessageBus messageBus)
    {
        _messageBus = messageBus;

        Bands = BandDefinitions
            .Select((band, i) => new EqualizerBand(i, band.Label, band.Description, OnBandGainChanged))
            .ToArray();

        ResetCommand = ReactiveCommand.Create(ResetAllBands);
    }

    public override MaterialIconKind Icon => MaterialIconKind.EqualiserVertical;
    public override string FriendlyName => "Audio Processing";
    public override string EditorName => "AudioProcessing";
    public override double MinWidth => 570;

    public EqualizerBand[] Bands { get; }

    public ICommand ResetCommand { get; }

    private void OnBandGainChanged(int bandIndex, double gain)
    {
        _messageBus.Publish(new EqualizerBandChangedEvent(bandIndex, gain));
    }

    private void ResetAllBands()
    {
        foreach (var band in Bands)
        {
            band.Gain = 0;
        }
    }

    private sealed class NullMessageBus : IMemoryMessageBus
    {
        public void Subscribe<T>(Action<T> handler)
        {
        }

        public void SubscribeAsync<T>(Func<T, Task> handler)
        {
        }

        public void Publish<T>(T domainEvent) where T : class
        {
        }
    }
}