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
///     Drives auto-mode: on each track change, if the EQ is in Auto, it reads the playing collection's
///     genres, resolves them to a curve via the selected strategy, and publishes it. Off/Manual modes
///     are left untouched. Tracks the latest settings via the persistence event so mode/strategy changes
///     take effect on the next track without a restart.
/// </summary>
internal sealed class AutoEqualizerCoordinator
{
    private readonly Lock _lock = new();
    private readonly ILogger<AutoEqualizerCoordinator> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IGenrePresetResolver _resolver;
    private GenreBlendStrategy _autoStrategy;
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
        _autoStrategy = settings.AutoStrategy;

        _messageBus.Subscribe<MediaEngineTrackChangedEvent>(OnTrackChanged).BindToApplicationLifetime();
        _messageBus.Subscribe<EqualizerSettingsChangedEvent>(OnSettingsChanged).BindToApplicationLifetime();
    }

    private void OnSettingsChanged(EqualizerSettingsChangedEvent e)
    {
        lock (_lock)
        {
            _mode = e.Mode;
            _autoStrategy = e.AutoStrategy;
        }
    }

    private void OnTrackChanged(MediaEngineTrackChangedEvent e)
    {
        EqualizerMode mode;
        GenreBlendStrategy strategy;
        lock (_lock)
        {
            mode = _mode;
            strategy = _autoStrategy;
        }

        if (mode != EqualizerMode.Auto)
        {
            return;
        }

        var genres = (e.TrackCollection as IGenredCollection)?.Genres ?? [];
        var result = _resolver.Resolve(genres, strategy);
        var label = $"Auto: {result.Label}";

        // The curve for two tracks of the same genre set is identical — don't re-publish (and re-disturb
        // the sliders / mid-crossfade gains) when nothing changed.
        lock (_lock)
        {
            if (label == _lastLabel)
            {
                return;
            }

            _lastLabel = label;
        }

        _logger.LogDebug("[EQ] Auto-applying {Label}", label);
        _messageBus.Publish(new EqualizerGainsChangedEvent(result.Gains, label));
    }
}
