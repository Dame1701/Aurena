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
    // Rates, not per-frame steps: the frame clock's interval is the display refresh rate and varies, so a
    // fixed step per frame would decay at the wrong speed on any panel it wasn't calibrated for — and
    // slowest exactly when the machine is dropping frames. Guarded by VuMeterDecayRateTests.
    private const float DecayPerSecond = 0.75f; // full-scale bar reaches silence in ~1.33 s
    private const float PeakFallPerSecond = 0.42f; // peak marker falls more slowly than the bar
    private const double SignalTimeoutSeconds = 0.15; // bar decay starts after this silence gap

    // A frame delta longer than this is a stall (window occluded, machine wedged), not real elapsed
    // animation time — clamp it so the meter eases back rather than snapping to where it "should" be.
    private static readonly TimeSpan MaxFrameDelta = TimeSpan.FromMilliseconds(100);

    // Match the ISO octave-band labels used by the equaliser.
    private static readonly string[] FrequencyLabels =
        ["31", "62", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"];

    private static readonly TimeSpan PeakHoldDuration = TimeSpan.FromSeconds(1.2);

    // +3 dB per octave correction for each of the 10 bands (0..9), normalised to 0–1 scale
    // where 1.0 = 0 dBFS and 0.0 = −80 dBFS.  Band i is boosted by (i × 3 dB) / 80.
    private static readonly float[] PinkNoiseBandBoosts =
        Enumerable.Range(0, 10).Select(i => i * 3f / 80f).ToArray();

    private readonly CompositeDisposable _busSubscriptions = new();

    private readonly DateTime[] _peakSetTimes; // when each band's peak was last raised
    private readonly Func<DateTime> _utcNow;
    private DateTime _lastAdvance = DateTime.MinValue;
    private TimeSpan _lastFrameStamp = TimeSpan.MinValue;
    private bool _needsMoreFrames = true;
    private DateTime _lastSpectrumUpdate = DateTime.MinValue;
    private bool _pinkNoiseCorrection;

    // Designer constructor
    public VuMeterViewModel() : this(new NullMessageBus(), Dispatcher.UIThread, new VuMeterSettings())
    {
    }

    public VuMeterViewModel(IMemoryMessageBus messageBus, IDispatcher dispatcher, VuMeterSettings settings,
        Func<DateTime>? utcNow = null)
        : base(dispatcher)
    {
        _utcNow = utcNow ?? (() => DateTime.UtcNow);
        _pinkNoiseCorrection = settings.PinkNoiseCorrection;

        Bands = FrequencyLabels.Select(l => new VuBandViewModel(l)).ToArray();
        _peakSetTimes = new DateTime[Bands.Length];

        _busSubscriptions.Add(messageBus.Subscribe<SpectrumLevelChangedEvent>(OnSpectrumLevelChanged));
        _busSubscriptions.Add(messageBus.Subscribe<MediaPlayerStateChangedEvent>(OnMediaPlayerStateChanged));
        _busSubscriptions.Add(messageBus.Subscribe<VuMeterSettingsChangedEvent>(OnVuMeterSettingsChanged));

    }

    internal VuBandViewModel[] Bands { get; }

    /// <summary>
    ///     Whether the meter is live (playback is running). The view fades on this via a compositor
    ///     transition rather than the view model stepping an opacity value frame by frame — so visibility
    ///     no longer depends on a tick being alive, which is what previously left the meter stuck invisible
    ///     when its tick died.
    /// </summary>
    public bool IsActive
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public override void Dispose()
    {
        _busSubscriptions.Dispose();
        base.Dispose();
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Event handlers
    // ─────────────────────────────────────────────────────────────────────────

    private void OnSpectrumLevelChanged(SpectrumLevelChangedEvent e)
    {
        OnUi(() =>
        {
            var now = _utcNow();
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
        OnUi(() => IsActive = e.State == PlayerState.Playing);
    }

    private void OnVuMeterSettingsChanged(VuMeterSettingsChangedEvent e)
    {
        OnUi(() => _pinkNoiseCorrection = e.PinkNoiseCorrection);
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Decay / peak fall / opacity fade
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    ///     Advance the meter simulation to this frame, returning whether it still has something to
    ///     animate — the driving <c>FrameTicker</c> stops once it does not, so an idle window settles
    ///     instead of being kept rendering forever.
    ///     <para>
    ///         Idempotent for a given frame stamp: this view model is a single shared instance
    ///         (transport and equaliser settings both hold it), so two attached meters must not
    ///         double-advance the decay in one frame.
    ///     </para>
    /// </summary>
    internal bool Advance(TimeSpan frameStamp)
    {
        if (frameStamp == _lastFrameStamp)
        {
            return _needsMoreFrames;
        }

        _lastFrameStamp = frameStamp;

        var now = _utcNow();
        var delta = _lastAdvance == DateTime.MinValue
            ? TimeSpan.Zero
            : Min(now - _lastAdvance, MaxFrameDelta);
        _lastAdvance = now;

        _needsMoreFrames = AdvanceCore(now, delta);
        return _needsMoreFrames;
    }

    // Returns true while anything is still moving (a bar above silence, or a peak marker still to fall).
    private bool AdvanceCore(DateTime now, TimeSpan delta)
    {
        var seconds = (float)delta.TotalSeconds;
        var barsDecaying = (now - _lastSpectrumUpdate).TotalSeconds >= SignalTimeoutSeconds;
        var moving = false;

        for (var i = 0; i < Bands.Length; i++)
        {
            var band = Bands[i];

            // Bar falls once signal goes quiet.
            if (barsDecaying && band.Level > 0f)
            {
                band.Level = Math.Max(0f, band.Level - (DecayPerSecond * seconds));
            }

            // Peak: hold for PeakHoldDuration after it was last pushed higher, then fall steadily
            // regardless of whether signal is active.
            if (band.PeakLevel > 0f && now - _peakSetTimes[i] > PeakHoldDuration)
            {
                band.PeakLevel = Math.Max(0f, band.PeakLevel - (PeakFallPerSecond * seconds));
            }

            moving |= band.Level > 0f || band.PeakLevel > 0f;
        }

        return moving;
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b)
        => a < b ? a : b;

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