// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Events;
using Aurena.Core.TypedIds;

namespace Album.Plugin.Events;

internal sealed record MediaLibrarySearchItemsEvent(MediaLibraryId Id, string SearchTerms) : AppEvent, IDomainEvent, IAppCommand;