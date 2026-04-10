// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Linq;
using Audora.Core;
using Audora.Core.Configuration;
using Audora.Core.Events;
using Audora.Core.MessageBus;
using Avalonia.Threading;
using ReactiveUI;

namespace Audora.UI.Common;

public class VuMeterViewModel : ReactiveObject, IDisposable
{
    // Match the ISO octave-band labels used by the equaliser.
    private static readonly string[] FrequencyLabels =
        ["31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"];

    private const float DecayPerTick = 0.025f;          // bar fall per 33 ms tick  (~0.75/s)
    private const float PeakFallPerTick = 0.014f;       // peak fall per 33 ms tick (~0.42/s)
    private const double SignalTimeoutSeconds = 0.15;    // bar decay starts after this silence gap
    private static readonly TimeSpan PeakHoldDuration = TimeSpan.FromSeconds(1.2);

    // +3 dB per octave correction for each of the 10 bands (0..9), normalised to 0–1 scale
    // where 1.0 = 0 dBFS and 0.0 = −80 dBFS.  Band i is boosted by (i × 3 dB) / 80.
    private static readonly float[] PinkNoiseBandBoosts =
        Enumerable.Range(0, 10).Select(i => i * 3f / 80f).ToArray();

    private readonly IDispatcher _dispatcher;
    private readonly IDisposable _decaySubscription;
    private readonly DateTime[] _peakSetTimes;   // when each band's peak was last raised
    private DateTime _lastSpectrumUpdate = DateTime.MinValue;
    private bool _pinkNoiseCorrection;

    // Designer constructor
    public VuMeterViewModel() : this(new NullMessageBus(), Dispatcher.UIThread, new VuMeterSettings())
    {
    }

    public VuMeterViewModel(IMemoryMessageBus messageBus, IDispatcher dispatcher, VuMeterSettings settings)
    {
        _dispatcher = dispatcher;
        _pinkNoiseCorrection = settings.PinkNoiseCorrection;

        Bands = FrequencyLabels.Select(l => new VuBandViewModel(l)).ToArray();
        _peakSetTimes = new DateTime[Bands.Length];

        messageBus.Subscribe<SpectrumLevelChangedEvent>(OnSpectrumLevelChanged);
        messageBus.Subscribe<MediaPlayerStateChangedEvent>(OnMediaPlayerStateChanged);
        messageBus.Subscribe<VuMeterSettingsChangedEvent>(OnVuMeterSettingsChanged);

        // ~30 fps tick drives both bar decay and peak fall.
        _decaySubscription = Observable
            .Interval(TimeSpan.FromMilliseconds(33))
            .ObserveOn(RxApp.MainThreadScheduler)
            .Subscribe(_ => TickDecay());
    }

    public VuBandViewModel[] Bands { get; }

    public void Dispose() => _decaySubscription.Dispose();

    // ─────────────────────────────────────────────────────────────────────────
    //  Event handlers
    // ─────────────────────────────────────────────────────────────────────────

    private void OnSpectrumLevelChanged(SpectrumLevelChangedEvent e)
    {
        _dispatcher.Post(() =>
        {
            var now = DateTime.UtcNow;
            _lastSpectrumUpdate = now;

            for (var i = 0; i < Math.Min(e.Levels.Length, Bands.Length); i++)
            {
                var level = _pinkNoiseCorrection
                    ? Math.Clamp(e.Levels[i] + PinkNoiseBandBoosts[i], 0f, 1f)
                    : e.Levels[i];

                Bands[i].Level = level;

                // Only raise the peak — never lower it here.
                // Lowering is handled by TickDecay after the hold expires.
                if (level > Bands[i].PeakLevel)
                {
                    Bands[i].PeakLevel = level;
                    _peakSetTimes[i] = now;
                }
            }
        });
    }

    private void OnVuMeterSettingsChanged(VuMeterSettingsChangedEvent e)
    {
        _dispatcher.Post(() => _pinkNoiseCorrection = e.PinkNoiseCorrection);
    }

    private void OnMediaPlayerStateChanged(MediaPlayerStateChangedEvent e)
    {
        if (e.State is PlayerState.NoMedia or PlayerState.Paused)
            _dispatcher.Post(ResetLevels);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Decay / peak fall
    // ─────────────────────────────────────────────────────────────────────────

    private void TickDecay()
    {
        var now = DateTime.UtcNow;
        var timeSinceSignal = (now - _lastSpectrumUpdate).TotalSeconds;
        var barsDecaying = timeSinceSignal >= SignalTimeoutSeconds;

        for (var i = 0; i < Bands.Length; i++)
        {
            var band = Bands[i];

            // Bar falls once signal goes quiet.
            if (barsDecaying)
                band.Level = Math.Max(0f, band.Level - DecayPerTick);

            // Peak: hold for PeakHoldDuration after it was last pushed higher,
            // then fall steadily regardless of whether signal is active.
            if (band.PeakLevel > 0f && (now - _peakSetTimes[i]) > PeakHoldDuration)
                band.PeakLevel = Math.Max(0f, band.PeakLevel - PeakFallPerTick);
        }
    }

    private void ResetLevels()
    {
        _lastSpectrumUpdate = DateTime.MinValue;
        var epoch = DateTime.MinValue;
        for (var i = 0; i < Bands.Length; i++)
        {
            Bands[i].Level = 0f;
            Bands[i].PeakLevel = 0f;
            _peakSetTimes[i] = epoch;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Designer stub
    // ─────────────────────────────────────────────────────────────────────────

    private sealed class NullMessageBus : IMemoryMessageBus
    {
        public void Subscribe<T>(Action<T> handler) { }
        public void SubscribeAsync<T>(Func<T, Task> handler) { }
        public void Publish<T>(T domainEvent) where T : class { }
    }
}
