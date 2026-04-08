// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Linq;
using Audora.Core;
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

    private const float DecayPerTick = 0.025f;      // bar drop per 33 ms tick
    private const float PeakDecayPerTick = 0.004f;   // peak hold drops more slowly
    private const double SignalTimeoutSeconds = 0.15; // decay starts after this silence gap

    private readonly IDispatcher _dispatcher;
    private readonly IDisposable _decaySubscription;
    private DateTime _lastSpectrumUpdate = DateTime.MinValue;

    // Designer constructor
    public VuMeterViewModel() : this(new NullMessageBus(), Avalonia.Threading.Dispatcher.UIThread)
    {
    }

    public VuMeterViewModel(IMemoryMessageBus messageBus, IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;

        Bands = FrequencyLabels.Select(l => new VuBandViewModel(l)).ToArray();

        messageBus.Subscribe<SpectrumLevelChangedEvent>(OnSpectrumLevelChanged);
        messageBus.Subscribe<MediaPlayerStateChangedEvent>(OnMediaPlayerStateChanged);

        // ~30 fps decay ticker.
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
            _lastSpectrumUpdate = DateTime.UtcNow;

            for (var i = 0; i < Math.Min(e.Levels.Length, Bands.Length); i++)
            {
                var level = e.Levels[i];
                Bands[i].Level = level;

                if (level > Bands[i].PeakLevel)
                    Bands[i].PeakLevel = level;
            }
        });
    }

    private void OnMediaPlayerStateChanged(MediaPlayerStateChangedEvent e)
    {
        if (e.State is PlayerState.NoMedia or PlayerState.Paused)
            _dispatcher.Post(ResetLevels);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Decay
    // ─────────────────────────────────────────────────────────────────────────

    private void TickDecay()
    {
        var timeSinceUpdate = (DateTime.UtcNow - _lastSpectrumUpdate).TotalSeconds;
        if (timeSinceUpdate < SignalTimeoutSeconds)
            return;

        foreach (var band in Bands)
        {
            band.Level = Math.Max(0f, band.Level - DecayPerTick);
            band.PeakLevel = Math.Max(0f, band.PeakLevel - PeakDecayPerTick);
        }
    }

    private void ResetLevels()
    {
        _lastSpectrumUpdate = DateTime.MinValue;
        foreach (var band in Bands)
        {
            band.Level = 0f;
            band.PeakLevel = 0f;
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
