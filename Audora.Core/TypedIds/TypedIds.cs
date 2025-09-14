// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using MessagePack;

namespace Audora.Core.TypedIds;

internal static class TypedIdPrefixes
{
    public const string MediaLibrary = "ml-";
    public const string Album = "al-";
    public const string Playlist = "pl-";
    public const string Track = "tr-";
    public const string PlaylistTrack = "pt-";
}

[MessagePackObject(keyAsPropertyName: true)]
[JsonConverter(typeof(JsonConverter))]
[PrefixedGuidId(TypedIdPrefixes.MediaLibrary), ExcludeFromCodeCoverage]
public readonly partial struct MediaLibraryId
{
}

[MessagePackObject(keyAsPropertyName: true)]
[JsonConverter(typeof(JsonConverter))]
[PrefixedGuidId(TypedIdPrefixes.Album), ExcludeFromCodeCoverage]
public readonly partial struct AlbumId
{
}

[MessagePackObject(keyAsPropertyName: true)]
[JsonConverter(typeof(JsonConverter))]
[PrefixedGuidId(TypedIdPrefixes.Playlist), ExcludeFromCodeCoverage]
public readonly partial struct PlaylistId
{
}

[MessagePackObject(keyAsPropertyName: true)]
[JsonConverter(typeof(JsonConverter))]
[PrefixedGuidId(TypedIdPrefixes.Track), ExcludeFromCodeCoverage]
public readonly partial struct TrackId
{
}

[MessagePackObject(keyAsPropertyName: true)]
[JsonConverter(typeof(JsonConverter))]
[PrefixedGuidId(TypedIdPrefixes.PlaylistTrack), ExcludeFromCodeCoverage]
public readonly partial struct PlaylistTrackId
{
}