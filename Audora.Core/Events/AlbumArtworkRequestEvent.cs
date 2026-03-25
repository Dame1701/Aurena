// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.TypedIds;
using MessagePack;

namespace Audora.Core.Events;

[MessagePackObject(true)]
public sealed record AlbumArtworkRequestEvent(AlbumId Id, bool ForceReplace = false) : AppEvent;