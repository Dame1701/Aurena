// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Aurena.Core.Abstractions;
using Aurena.Core.Configuration;
using Aurena.Core.Equaliser;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Microsoft.Extensions.Logging;

namespace Aurena.Audio;

/// <summary>
///     Drives auto-mode: when the EQ is in Auto, it reads the playing collection's genres, resolves them
///     to a curve via the selected strategy, and publishes it. Re-resolves on each track change and,
///     immediately, when the user switches into Auto or changes the blend strategy mid-playback (using the
///     last-played collection). Off/Manual modes are left untouched.
/// </summary>
internal sealed class AutoEqualiserCoordinator
{
    private readonly Lock _lock = new();
    private readonly ILogger<AutoEqualiserCoordinator> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IGenrePresetResolver _resolver;
    private GenreBlendStrategy _autoStrategy;
    private bool _bypassed;

    // Genres of the playing collection, snapshotted at the moment each is distributed — the coordinator
    // holds these values rather than the live aggregate, so it never re-reads mutated state. _currentId
    // is null until the first track plays; a genres-changed event only matters when it names this id.
    private ImmutableArray<string> _currentGenres = [];
    private Guid? _currentId;
    private string? _lastLabel;
    private EqualiserMode _mode;

    public AutoEqualiserCoordinator(
        IMemoryMessageBus messageBus,
        IGenrePresetResolver resolver,
        EqualiserSettings settings,
        ILogger<AutoEqualiserCoordinator> logger)
    {
        _messageBus = messageBus;
        _resolver = resolver;
        _logger = logger;
        _mode = settings.Mode;
        _bypassed = settings.Bypassed;
        _autoStrategy = settings.AutoStrategy;

        _messageBus.Subscribe<MediaEngineTrackChangedEvent>(OnTrackChanged);
        _messageBus.Subscribe<EqualiserSettingsChangedEvent>(OnSettingsChanged);
        _messageBus.Subscribe<PlayingCollectionGenresChangedEvent>(OnGenresChanged);
    }

    // Auto only drives the engine when the user is in Auto *and* not bypassing. Read under _lock.
    private bool IsEffectivelyAuto => _mode == EqualiserMode.Auto && !_bypassed;

    private void OnGenresChanged(PlayingCollectionGenresChangedEvent e)
    {
        bool shouldApply;
        lock (_lock)
        {
            // A genre edit on any album other than the one playing is noise.
            if (_currentId != e.CollectionId)
            {
                return;
            }

            // Adopt the announced genres and re-resolve. The de-dupe in Apply absorbs the no-op case
            // where the resolved curve is unchanged.
            _currentGenres = e.Genres;
            shouldApply = IsEffectivelyAuto;
        }

        if (shouldApply)
        {
            Apply(e.Genres, false);
        }
    }

    private void OnSettingsChanged(EqualiserSettingsChangedEvent e)
    {
        ImmutableArray<string> genres;
        bool shouldApply;
        lock (_lock)
        {
            // Apply right away when newly switched into (effective) Auto — entering Auto mode or
            // un-bypassing while in Auto — or when the strategy changed while in Auto. The user expects
            // the change to take the current track, not wait for the next one. Bypass counts as not-auto.
            var wasEffectivelyAuto = IsEffectivelyAuto;
            var nowEffectivelyAuto = e is { Mode: EqualiserMode.Auto, Bypassed: false };
            var enteringAuto = !wasEffectivelyAuto && nowEffectivelyAuto;
            var strategyChangedInAuto = nowEffectivelyAuto && e.AutoStrategy != _autoStrategy;

            _mode = e.Mode;
            _bypassed = e.Bypassed;
            _autoStrategy = e.AutoStrategy;
            genres = _currentGenres;
            shouldApply = (enteringAuto || strategyChangedInAuto) && _currentId is not null;
        }

        if (shouldApply)
        {
            // Force past the de-dupe: the engine is currently on a non-auto curve (or a different
            // strategy's curve), so even an identical label must be re-published.
            Apply(genres, true);
        }
    }

    private void OnTrackChanged(MediaEngineTrackChangedEvent e)
    {
        // Snapshot the genres as the collection is distributed; from here on the coordinator works off
        // these values, never the live aggregate.
        var genres = e.TrackCollection is IGenredCollection g ? [..g.Genres] : ImmutableArray<string>.Empty;
        bool isAuto;
        lock (_lock)
        {
            _currentId = e.TrackCollection.CollectionId;
            _currentGenres = genres;
            isAuto = IsEffectivelyAuto;
        }

        if (isAuto)
        {
            Apply(genres, false);
        }
    }

    private void Apply(ImmutableArray<string> genres, bool force)
    {
        GenreBlendStrategy strategy;
        lock (_lock)
        {
            strategy = _autoStrategy;
        }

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
        // result.Gains is freshly built per Resolve call (Blend/FlatGains both allocate) and not aliased
        // after this, so hand it straight to the immutable wrapper — no copy.
        _messageBus.Publish(
            new EqualiserGainsChangedEvent(ImmutableCollectionsMarshal.AsImmutableArray(result.Gains), label));
    }
}