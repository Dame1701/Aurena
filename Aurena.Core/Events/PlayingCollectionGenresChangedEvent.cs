// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Aurena.Core.Events;

/// <summary>
///     The genres of an already-loaded track collection changed in place — e.g. a MusicBrainz scan
///     aggregated and persisted genre tags on save. Auto-mode EQ reads genres off the playing
///     collection, so it re-resolves its curve when this names the collection it is tracking, sparing
///     the user from closing and reopening the album to pick up the new genres.
/// </summary>
[MessagePackObject(true)]
public sealed record PlayingCollectionGenresChangedEvent(Guid CollectionId) : AppEvent;
