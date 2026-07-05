// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.TypedIds;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Aurena.Infrastructure.Data;

// Shared TypedId <-> Guid converters so every context stores prefixed ids as a compact Guid
// column. Lives in Infrastructure (not Core) to keep EF out of the domain layer.

public class AlbumIdValueConverter() : ValueConverter<AlbumId, Guid>(v => (Guid)v, v => (AlbumId)v);

public class ArtistIdValueConverter() : ValueConverter<ArtistId, Guid>(v => (Guid)v, v => (ArtistId)v);

public class TrackIdValueConverter() : ValueConverter<TrackId, Guid>(v => (Guid)v, v => (TrackId)v);

public class PlaylistIdValueConverter() : ValueConverter<PlaylistId, Guid>(v => (Guid)v, v => (PlaylistId)v);

public class PlaylistTrackIdValueConverter()
    : ValueConverter<PlaylistTrackId, Guid>(v => (Guid)v, v => (PlaylistTrackId)v);

public class MediaPoolIdValueConverter() : ValueConverter<MediaPoolId, Guid>(v => (Guid)v, v => (MediaPoolId)v);

public class RetroCollectionIdValueConverter()
    : ValueConverter<RetroCollectionId, Guid>(v => (Guid)v, v => (RetroCollectionId)v);

// SourceId is string-backed (not a prefixed Guid), so it stores as its raw TEXT value.
public class SourceIdValueConverter()
    : ValueConverter<SourceId, string>(v => v.ToProviderString(), v => new SourceId(v));