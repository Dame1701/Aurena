// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Podcast.Plugin.Shared;

// The one rule for which media pool podcasts adopt: the pool configured in Podcast settings while it still
// exists, else the pool marked default app-wide, else the first pool. Shared by the settings editor (which
// shows the choice) and the subscribe path (which acts on it), so the editor never displays a pool other
// than the one downloads actually land in.
internal static class PodcastPoolSelection
{
    public static MediaPool? Resolve(IReadOnlyList<MediaPool> pools, MediaPoolId? configured)
        => (configured is { } id ? pools.FirstOrDefault(pool => pool.Id == id) : null)
           ?? pools.FirstOrDefault(pool => pool.IsDefault)
           ?? pools.FirstOrDefault();
}