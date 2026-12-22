// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;

namespace Playlists.Plugin.Library;

/// <summary>
///     The resolved, playable view of an imported-playlist row: identity plus the display facts captured from
///     the source <c>.m3u8</c>, carrying its <b>absolute</b> file path. Unlike <c>PlaylistRowTrack</c> — whose
///     <c>FilePath</c> is intentionally empty because a library row has an owning source to resolve it — a
///     linked row has no pool/source, so it is the one track that carries its real path, letting
///     <c>AudioPlayService.EnsurePlayableAsync</c> open it directly.
/// </summary>
internal sealed class LinkedTrack(
    TrackId id,
    string name,
    string artistName,
    TimeSpan duration,
    string filePath) : IDescribedTrack
{
    public TrackId Id => id;

    public SourceId SourceId => ImportedTrackSource.Source;

    public string Name => name;

    // A linked file carries no album context, so it has no track/disc position of its own.
    public int Index => 0;

    public int DiscNumber => 0;

    public TimeSpan Duration => duration;

    public string FilePath => filePath;

    public int SubsongIndex => 0;

    public string AlbumName => string.Empty;

    public string ArtistName => artistName;
}