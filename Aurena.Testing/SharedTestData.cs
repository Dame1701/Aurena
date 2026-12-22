// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using NSubstitute;

namespace Aurena.Testing;

// Shared test-data factories for the Core types that the focused test projects each used to hand-roll an
// ITrack / TrackCollection fake. Interface data (ITrack) is produced as a configured NSubstitute stub;
// a collection is a real object carrying the artist/year/artwork capability interfaces a consumer (e.g.
// the remote DTO mapper) reads. Project- or file-specific data belongs in that project's SharedTestData
// or the test file's nested TestData class — only genuinely cross-project Core data lives here.
public static class SharedTestData
{
    // A stable, arbitrary source id for tests that only need a consistent SourceId value (not a specific
    // plugin's). Cross-plugin test projects can't reference a plugin's own Source const, so they share this.
    public static readonly SourceId Source = (SourceId)new Guid("11111111-1111-1111-1111-111111111111");

    public static ITrack Track(
        string name = "Track",
        TrackId? id = null,
        SourceId? sourceId = null,
        int index = 0,
        int discNumber = 1,
        TimeSpan? duration = null,
        string filePath = "/x.flac",
        int subsongIndex = 0)
    {
        var track = Substitute.For<ITrack>();
        track.Id.Returns(id ?? TrackId.Generate());
        track.Name.Returns(name);
        track.SourceId.Returns(sourceId ?? Source);
        track.Index.Returns(index);
        track.DiscNumber.Returns(discNumber);
        track.Duration.Returns(duration ?? TimeSpan.FromMinutes(3));
        track.FilePath.Returns(filePath);
        track.SubsongIndex.Returns(subsongIndex);
        return track;
    }

    // An album-like collection: carries the artist/year/artwork capabilities the remote mapper reads.
    // A real object rather than a substitute, because TrackCollection is a concrete base and the
    // capability interfaces must be layered on top of it.
    public static TrackCollection Album(
        string name = "Album",
        string artist = "Artist",
        uint year = 2000,
        string? artworkPath = null,
        params ITrack[] tracks)
        => new AlbumCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = name,
            Artist = artist,
            Year = year,
            ArtworkPath = artworkPath,
            OrderedTracks = tracks.ToList()
        };

    private sealed class AlbumCollection : TrackCollection, IReleasedCollection, IArtworkCollection
    {
        public string? ArtworkPath { get; init; }
        public string Artist { get; init; } = string.Empty;
        public uint Year { get; init; }
    }
}