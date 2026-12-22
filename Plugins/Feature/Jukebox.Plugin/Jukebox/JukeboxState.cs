// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;

namespace Jukebox.Plugin.Jukebox;

internal record JukeboxState(
    bool IsActive,
    JukeboxEntry? NowPlaying,
    ImmutableArray<JukeboxEntry> Queue);