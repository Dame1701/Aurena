// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace MusicPlayer.Core.TypedIds;

internal static class TypedIdPrefixes
{
    public const string Album = "al-";
    public const string Track = "tr-";
}

[PrefixedGuidId(TypedIdPrefixes.Album), ExcludeFromCodeCoverage]
public readonly partial struct AlbumId
{
}

[PrefixedGuidId(TypedIdPrefixes.Track), ExcludeFromCodeCoverage]
public readonly partial struct TrackId
{
}