// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Album.Plugin.Events;

internal sealed record AlbumArtworkRequestEvent(AlbumId Id, bool ForceReplace = false) : AppEvent, IDomainEvent, IAppCommand;