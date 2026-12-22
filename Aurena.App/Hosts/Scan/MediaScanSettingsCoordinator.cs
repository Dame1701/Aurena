// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;

namespace Aurena.Hosts.Scan;

// Keeps the live MediaScanSettings singleton — the one the workflow engine's LoudnessGroupMeasurer reads to
// size its concurrency — current when the user edits the Media Scan panel. The measurer is resolved lazily
// (only when a sweep runs), so a settings change made before then would otherwise be lost; this eager
// subscriber owns the singleton and applies each change on its own bus lane. Mirrors LoudnessGainCoordinator.
internal sealed class MediaScanSettingsCoordinator
{
    private readonly MediaScanSettings _settings;

    public MediaScanSettingsCoordinator(IMemoryMessageBus messageBus, MediaScanSettings settings)
    {
        _settings = settings;
        messageBus.Subscribe<MediaScanSettingsChangedEvent>(OnSettingsChanged);
    }

    private void OnSettingsChanged(MediaScanSettingsChangedEvent e)
    {
        _settings.ConcurrencyMode = e.ConcurrencyMode;
        _settings.ManualConcurrency = e.ManualConcurrency;
    }
}