// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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
    public const string Source = "src-";
    public const string Workflow = "wf-";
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

// The owning source of a track — the plugin that owns it (album, retro, podcast). Unlike the entity ids
// above it is not generated per row: each owning plugin declares its own value as a fixed constant
// (`(SourceId)new Guid("…")`), Core never enumerates the set (no registry), and no code outside a plugin
// constructs one — consumers read it off the capability object they already hold (ITrackSource /
// ILibrarySource expose it). Guid-backed like the rest so it can't be confused with an arbitrary string
// and EF value-converts it to a TEXT column; the opaque token in the DB/logs is accepted because the value
// is an internal discriminator we rarely eyeball there.
[PrefixedGuidId(TypedIdPrefixes.Source)]
[ExcludeFromCodeCoverage]
public readonly partial struct SourceId
{
}

// One workflow-engine job (a persisted, ordered run of nodes). Generated per submitted workflow, like the
// entity ids above. Lives in Core rather than Aurena.Workflow.Abstractions because the Core status
// integration events carry it too; putting it in the abstractions would force Core → Abstractions and,
// with Abstractions → Core (this attribute), a cycle. See docs/workflow-engine-plan.md §6.
[PrefixedGuidId(TypedIdPrefixes.Workflow)]
[ExcludeFromCodeCoverage]
public readonly partial struct WorkflowId
{
}