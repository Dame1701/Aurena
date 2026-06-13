// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace Aurena.Core.TypedIds;

internal static class TypedIdPrefixes
{
    public const string MediaLibrary = "ml-";
    public const string Album = "al-";
    public const string Artist = "ar-";
    public const string Playlist = "pl-";
    public const string Track = "tr-";
    public const string PlaylistTrack = "pt-";
    public const string MediaPool = "mp-";
    public const string RetroCollection = "rc-";
}

[PrefixedGuidId(TypedIdPrefixes.MediaLibrary)]
[ExcludeFromCodeCoverage]
public readonly partial struct MediaLibraryId
{
}

[PrefixedGuidId(TypedIdPrefixes.Album)]
[ExcludeFromCodeCoverage]
public readonly partial struct AlbumId
{
}

[PrefixedGuidId(TypedIdPrefixes.Artist)]
[ExcludeFromCodeCoverage]
public readonly partial struct ArtistId
{
}

[PrefixedGuidId(TypedIdPrefixes.Playlist)]
[ExcludeFromCodeCoverage]
public readonly partial struct PlaylistId
{
}

[PrefixedGuidId(TypedIdPrefixes.Track)]
[ExcludeFromCodeCoverage]
public readonly partial struct TrackId
{
}

[PrefixedGuidId(TypedIdPrefixes.PlaylistTrack)]
[ExcludeFromCodeCoverage]
public readonly partial struct PlaylistTrackId
{
}

[PrefixedGuidId(TypedIdPrefixes.MediaPool)]
[ExcludeFromCodeCoverage]
public readonly partial struct MediaPoolId
{
}

[PrefixedGuidId(TypedIdPrefixes.RetroCollection)]
[ExcludeFromCodeCoverage]
public readonly partial struct RetroCollectionId
{
}