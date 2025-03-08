// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace Audora.Core.TypedIds;

internal static class TypedIdPrefixes
{
    public const string Album = "al-";
    public const string Playlist = "pl-";
    public const string Track = "tr-";
}

[PrefixedGuidId(TypedIdPrefixes.Album), ExcludeFromCodeCoverage]
public readonly partial struct AlbumId
{
}

[PrefixedGuidId(TypedIdPrefixes.Playlist), ExcludeFromCodeCoverage]
public readonly partial struct PlaylistId
{
}

[PrefixedGuidId(TypedIdPrefixes.Track), ExcludeFromCodeCoverage]
public readonly partial struct TrackId
{
}