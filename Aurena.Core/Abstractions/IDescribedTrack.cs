// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Abstractions;

// A track that can report its album and artist for display (e.g. in a playlist row). These are context
// values that live on the owning collection rather than the track itself, so a source hydrates them when
// it resolves the track — they are not part of the core ITrack identity. Optional, like IRatableTrack:
// sources without an album/artist concept simply don't implement it.
public interface IDescribedTrack : ITrack
{
    string AlbumName { get; }
    string ArtistName { get; }
}