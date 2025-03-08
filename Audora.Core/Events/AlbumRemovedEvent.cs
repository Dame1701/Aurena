// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Events;
using Audora.Core.TypedIds;
using MessagePack;

namespace Audora.ViewModels;

[MessagePackObject(keyAsPropertyName: true)]
public sealed record AlbumRemovedEvent(AlbumId AlbumId) : AppEvent;