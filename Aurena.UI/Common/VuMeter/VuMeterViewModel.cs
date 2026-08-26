// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI.Threading;
using Avalonia.Threading;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Aurena.UI.Common;

public class VuMeterViewModel : ViewModelBase
{
    private const float DecayPerTick = 0.025f; // bar fall per 33 ms tick  (~0.75/s)
    private const float PeakFallPerTick = 0.014f; // peak fall per 33 ms tick (~0.42/s)
    private const double SignalTimeoutSeconds = 0.15; // bar decay starts after this silence gap

    private const double FadeOutPerTick = 0.04; // ~0.8 s fade out

    private const double FadeInPerTick = 0.10; // ~0.3 s fade in (snappier)

    // Match the ISO octave-band labels used by the equaliser.
    private static readonly string[] FrequencyLabels =
        ["31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"];

    private static readonly TimeSpan PeakHoldDuration = TimeSpan.FromSeconds(1.2);

    // +3 dB per octave correction for each of the 10 bands (0..9), normalised to 0–1 scale
    // where 1.0 = 0 dBFS and 0.0 = −80 dBFS.  Band i is boosted by (i × 3 dB) / 80.
    private static readonly float[] PinkNoiseBandBoosts =
        Enumerable.Range(0, 10).Select(i => i * 3f / 80f).ToArray();

    private readonly CompositeDisposable _busSubscriptions = new();
    private readonly IDisposable _decaySubscription;

    private readonly DateTime[] _peakSetTimes; // when each band's peak was last raised
    private DateTime _lastSpectrumUpdate = DateTime.MinValue;
    private double _opacity = 1.0;
    private bool _pinkNoiseCorrection;
    private double _targetOpacity = 1.0;

    // Designer constructor
    public VuMeterViewModel() : this(new NullMessageBus(), Dispatcher.UIThread, new VuMeterSettings())
    {
    }

    public VuMeterViewModel(IMemoryMessageBus messageBus, IDispatcher dispatcher, VuMeterSettings settings,
        IScheduler? tickScheduler = null)
        : base(dispatcher)
    {
        _pinkNoiseCorrection = settings.PinkNoiseCorrection;

        Bands = FrequencyLabels.Select(l => new VuBandViewModel(l)).ToArray();
        _peakSetTimes = new DateTime[Bands.Length];

        _busSubscriptions.Add(messageBus.Subscribe<SpectrumLevelChangedEvent>(OnSpectrumLevelChanged));
        _busSubscriptions.Add(messageBus.Subscribe<MediaPlayerStateChangedEvent>(OnMediaPlayerStateChanged));
        _busSubscriptions.Add(messageBus.Subscribe<VuMeterSettingsChangedEvent>(OnVuMeterSettingsChanged));

        // ~30 fps tick drives bar decay, peak fall, and the opacity fade-out. It writes Opacity for the smooth
        // fade; the Playing state handler also snaps Opacity to full, so a dead tick can no longer leave the
        // meter stuck invisible while playing (the "faded out and never comes back" report). ResilientTicker
        // still guards each tick so a throw out of TickDecay can't tear the sequence down. Scheduler is
        // injectable for deterministic tests.
        _decaySubscription = ResilientTicker.Start(
            TimeSpan.FromMilliseconds(33),
            tickScheduler ?? AvaloniaScheduler.Instance,
            TickDecay,
            "VU meter decay");
    }

    internal VuBandViewModel[] Bands { get; }

    public double Opacity
    {
        get => _opacity;
        private set => this.RaiseAndSetIfChanged(ref _opacity, value);
    }

    public override void Dispose()
    {
        _busSubscriptions.Dispose();
        _decaySubscription.Dispose();
        base.Dispose();
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Event handlers
    // ─────────────────────────────────────────────────────────────────────────

    private void OnSpectrumLevelChanged(SpectrumLevelChangedEvent e)
    {
        OnUi(() =>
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

    private void OnMediaPlayerStateChanged(MediaPlayerStateChangedEvent e)
    {
        OnUi(() =>
        {
            var playing = e.State == PlayerState.Playing;
            _targetOpacity = playing ? 1.0 : 0.0;

            // Snap the meter visible the instant playback starts, instead of leaving the fade-in solely to the
            // decay tick. The tick is the sole writer of Opacity for the smooth fade-OUT, so if it ever stops
            // (its Rx sequence torn down by a scheduler fault) Opacity would otherwise be pinned wherever it
            // last sat — the "meter faded out and never comes back, not even on a new track" report. Driving
            // Opacity straight to full here makes a playing meter always visible, tick alive or not; the
            // fade-out still eases down through the tick when playback stops.
            if (playing)
            {
                Opacity = 1.0;
            }
        });
    }

    private void OnVuMeterSettingsChanged(VuMeterSettingsChangedEvent e)
    {
        OnUi(() => _pinkNoiseCorrection = e.PinkNoiseCorrection);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Decay / peak fall / opacity fade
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
            {
                band.Level = Math.Max(0f, band.Level - DecayPerTick);
            }

            // Peak: hold for PeakHoldDuration after it was last pushed higher,
            // then fall steadily regardless of whether signal is active.
            if (band.PeakLevel > 0f && now - _peakSetTimes[i] > PeakHoldDuration)
            {
                band.PeakLevel = Math.Max(0f, band.PeakLevel - PeakFallPerTick);
            }
        }

        // Opacity fade toward target.
        if (_opacity != _targetOpacity)
        {
            var step = _targetOpacity > _opacity ? FadeInPerTick : FadeOutPerTick;
            Opacity = _targetOpacity > _opacity
                ? Math.Min(_targetOpacity, _opacity + step)
                : Math.Max(_targetOpacity, _opacity - step);
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Designer stub
    // ─────────────────────────────────────────────────────────────────────────

    private sealed class NullMessageBus : IMemoryMessageBus
    {
        public IDisposable Subscribe<T>(Action<T> handler)
            => Disposable.Empty;

        public IDisposable SubscribeAsync<T>(Func<T, Task> handler)
            => Disposable.Empty;

        public void Publish<T>(T domainEvent) where T : class
        {
        }

        public void PublishSync<T>(T domainEvent) where T : class
        {
        }
    }
}