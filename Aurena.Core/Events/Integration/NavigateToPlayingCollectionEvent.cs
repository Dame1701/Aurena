// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.Core.Events;

/// <summary>
///     Published by the player transport "back to album/playlist" button.
///     Carries everything needed for <see cref="MediaPluginsHostViewModel" /> to switch
///     to the correct plugin tab and open the track list in one atomic step, avoiding
///     the race condition that arises from publishing three separate events.
/// </summary>
public sealed record NavigateToPlayingCollectionEvent(
    string PluginName,
    TrackCollectionSnapshot Collection) : AppEvent, IIntegrationEvent, IAppCommand;