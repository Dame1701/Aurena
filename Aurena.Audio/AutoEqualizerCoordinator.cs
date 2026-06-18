// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Equalizer;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio;

/// <summary>
///     Drives auto-mode: when the EQ is in Auto, it reads the playing collection's genres, resolves them
///     to a curve via the selected strategy, and publishes it. Re-resolves on each track change and,
///     immediately, when the user switches into Auto or changes the blend strategy mid-playback (using the
///     last-played collection). Off/Manual modes are left untouched.
/// </summary>
internal sealed class AutoEqualizerCoordinator
{
    private readonly Lock _lock = new();
    private readonly ILogger<AutoEqualizerCoordinator> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IGenrePresetResolver _resolver;
    private GenreBlendStrategy _autoStrategy;
    private bool _bypassed;
    private TrackCollection? _currentCollection;
    private string? _lastLabel;
    private EqualizerMode _mode;

    public AutoEqualizerCoordinator(
        IMemoryMessageBus messageBus,
        IGenrePresetResolver resolver,
        EqualizerSettings settings,
        ILogger<AutoEqualizerCoordinator> logger)
    {
        _messageBus = messageBus;
        _resolver = resolver;
        _logger = logger;
        _mode = settings.Mode;
        _bypassed = settings.Bypassed;
        _autoStrategy = settings.AutoStrategy;

        _messageBus.Subscribe<MediaEngineTrackChangedEvent>(OnTrackChanged).BindToApplicationLifetime();
        _messageBus.Subscribe<EqualizerSettingsChangedEvent>(OnSettingsChanged).BindToApplicationLifetime();
        _messageBus.Subscribe<PlayingCollectionGenresChangedEvent>(OnGenresChanged).BindToApplicationLifetime();
    }

    // Auto only drives the engine when the user is in Auto *and* not bypassing. Read under _lock.
    private bool IsEffectivelyAuto => _mode == EqualizerMode.Auto && !_bypassed;

    private void OnGenresChanged(PlayingCollectionGenresChangedEvent e)
    {
        TrackCollection? collection;
        bool shouldApply;
        lock (_lock)
        {
            collection = _currentCollection;
            // The genres were mutated in place on this same instance, so re-resolving picks them up.
            // The de-dupe in Apply absorbs the no-op case where the resolved curve is unchanged.
            shouldApply = IsEffectivelyAuto && collection?.CollectionId == e.CollectionId;
        }

        if (shouldApply)
        {
            Apply(collection!, false);
        }
    }

    private void OnSettingsChanged(EqualizerSettingsChangedEvent e)
    {
        TrackCollection? collection;
        bool shouldApply;
        lock (_lock)
        {
            // Apply right away when newly switched into (effective) Auto — entering Auto mode or
            // un-bypassing while in Auto — or when the strategy changed while in Auto. The user expects
            // the change to take the current track, not wait for the next one. Bypass counts as not-auto.
            var wasEffectivelyAuto = IsEffectivelyAuto;
            var nowEffectivelyAuto = e is { Mode: EqualizerMode.Auto, Bypassed: false };
            var enteringAuto = !wasEffectivelyAuto && nowEffectivelyAuto;
            var strategyChangedInAuto = nowEffectivelyAuto && e.AutoStrategy != _autoStrategy;

            _mode = e.Mode;
            _bypassed = e.Bypassed;
            _autoStrategy = e.AutoStrategy;
            collection = _currentCollection;
            shouldApply = (enteringAuto || strategyChangedInAuto) && collection is not null;
        }

        if (shouldApply)
        {
            // Force past the de-dupe: the engine is currently on a non-auto curve (or a different
            // strategy's curve), so even an identical label must be re-published.
            Apply(collection!, true);
        }
    }

    private void OnTrackChanged(MediaEngineTrackChangedEvent e)
    {
        bool isAuto;
        lock (_lock)
        {
            _currentCollection = e.TrackCollection;
            isAuto = IsEffectivelyAuto;
        }

        if (isAuto)
        {
            Apply(e.TrackCollection, false);
        }
    }

    private void Apply(TrackCollection collection, bool force)
    {
        GenreBlendStrategy strategy;
        lock (_lock)
        {
            strategy = _autoStrategy;
        }

        var genres = (collection as IGenredCollection)?.Genres ?? [];
        var result = _resolver.Resolve(genres, strategy);
        var label = $"Auto: {result.Label}";

        // The curve for two tracks of the same genre set is identical — don't re-publish (and re-disturb
        // the sliders / mid-crossfade gains) when nothing changed, unless a mode/strategy switch forces it.
        lock (_lock)
        {
            if (!force && label == _lastLabel)
            {
                return;
            }

            _lastLabel = label;
        }

        _logger.LogDebug("[EQ] Auto-applying {Label}", label);
        _messageBus.Publish(new EqualizerGainsChangedEvent(result.Gains, label));
    }
}