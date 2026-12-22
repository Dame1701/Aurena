// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Events;

internal sealed record AlbumArtworkRequestEvent(AlbumId Id, bool ForceReplace = false) : AppEvent, IDomainEvent, IAppCommand;