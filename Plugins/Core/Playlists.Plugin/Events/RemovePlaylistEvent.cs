// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Playlists.Plugin.Events;

internal sealed record RemovePlaylistEvent(PlaylistId Id) : AppEvent, IDomainEvent, IAppCommand;