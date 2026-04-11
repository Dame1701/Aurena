// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using MessagePack;

namespace Audora.Core.Events;

/// <summary>
///     Published by the player transport "back to album/playlist" button.
///     Carries everything needed for <see cref="MediaPluginsHostViewModel" /> to switch
///     to the correct plugin tab and open the track list in one atomic step, avoiding
///     the race condition that arises from publishing three separate events.
/// </summary>
[MessagePackObject(true)]
public sealed record NavigateToPlayingCollectionEvent(
    string PluginName,
    TrackCollection Collection) : AppEvent;
