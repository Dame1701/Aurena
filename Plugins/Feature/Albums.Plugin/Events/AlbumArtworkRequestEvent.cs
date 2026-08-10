// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Albums.Plugin.Events;

internal sealed record AlbumArtworkRequestEvent(AlbumId Id, bool ForceReplace = false) : AppEvent, IDomainEvent, IAppCommand;