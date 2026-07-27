// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using NSubstitute;
using Playlists.Plugin.Data.Models;
using Playlists.Plugin.Library;

namespace Playlists.Plugin.Tests;

// PlaylistTrackResolver turns a playlist's (path-less) rows back into their real, path-bearing tracks by
// asking each row's owning ITrackSource — the submit-time step that makes a playlist exportable, since a
// playlist row's FilePath is always empty (PlaylistRowTrack). These pin the order-preserving, one-batch-
// per-source, drop-the-unresolvable contract the export pipeline relies on.
public sealed class PlaylistTrackResolverTests
{
    // A second registered source, so a playlist drawn from more than one plugin (an album + a retro pack)
    // exercises the per-source grouping rather than a single homogeneous batch.
    private static readonly SourceId RetroSource = (SourceId)new Guid("22222222-2222-2222-2222-222222222222");

    private readonly Dictionary<SourceId, FakeSource> _sources = new();

    [Fact]
    public async Task ResolveAsync_ReturnsResolvedTracksInPlaylistOrder_AcrossSources()
    {
        // Arrange — a playlist interleaving two sources, whose rows are deliberately out of Index order and
        // whose batched resolve hands tracks back unordered.
        var albumTrack = Resolvable(SharedTestData.Source);
        var retroTrack = Resolvable(RetroSource);

        var rows = new[]
        {
            Row(RetroSource, retroTrack, index: 1),
            Row(SharedTestData.Source, albumTrack, index: 0)
        };

        // Act
        var resolved = await CreateResolver().ResolveAsync(rows);

        // Assert — collection (Index) order, not row or resolve order.
        Assert.Equal([albumTrack.Id, retroTrack.Id], resolved.Select(t => t.Id));
    }

    [Fact]
    public async Task ResolveAsync_DropsRowsWhoseSourceIsNotRegistered()
    {
        // Arrange — the album source is present; the retro plugin (and so its source) is not.
        var albumTrack = Resolvable(SharedTestData.Source);
        var orphanedRow = Row(RetroSource, Substitute.For<ITrack>(), index: 1);

        var rows = new[]
        {
            Row(SharedTestData.Source, albumTrack, index: 0),
            orphanedRow
        };

        // Act — only the album source is registered.
        var resolved = await new PlaylistTrackResolver([_sources[SharedTestData.Source]]).ResolveAsync(rows);

        // Assert
        Assert.Equal([albumTrack.Id], resolved.Select(t => t.Id));
    }

    [Fact]
    public async Task ResolveAsync_DropsRowsTheSourceCannotResolve()
    {
        // Arrange — a row whose id the source no longer knows (the track was deleted from the library).
        var present = Resolvable(SharedTestData.Source);
        var missingRow = Row(SharedTestData.Source, Substitute.For<ITrack>(), index: 1);

        var rows = new[]
        {
            Row(SharedTestData.Source, present, index: 0),
            missingRow
        };

        // Act
        var resolved = await CreateResolver().ResolveAsync(rows);

        // Assert
        Assert.Equal([present.Id], resolved.Select(t => t.Id));
    }

    private PlaylistTrackResolver CreateResolver() => new(_sources.Values);

    // Registers a track the given source will resolve, and returns it so the test can assert against it.
    private ITrack Resolvable(SourceId sourceId)
    {
        var track = Substitute.For<ITrack>();
        track.SourceId.Returns(sourceId);
        track.Id.Returns(TrackId.Generate());

        Source(sourceId).Add(track);
        return track;
    }

    private FakeSource Source(SourceId sourceId)
    {
        if (!_sources.TryGetValue(sourceId, out var source))
        {
            source = new FakeSource(sourceId);
            _sources[sourceId] = source;
        }

        return source;
    }

    private static PlaylistTrackSnapshot Row(SourceId sourceId, ITrack track, int index) => new(
        PlaylistTrackId.Generate(), sourceId, track.Id.ToString(), index,
        Name: "n", ArtistName: "a", AlbumName: "al", DurationTicks: 0, TrackNumber: 0);

    // A track source that resolves only the ids registered against it, honouring the batched ResolveManyAsync
    // the resolver calls — the same shape PlaylistSourceTests uses.
    private sealed class FakeSource : ITrackSource
    {
        private readonly Dictionary<string, ITrack> _known = new();

        public FakeSource(SourceId sourceId) => SourceId = sourceId;

        public SourceId SourceId { get; }

        public void Add(ITrack track) => _known[track.Id.ToString()] = track;

        public Task<ITrack?> ResolveAsync(string trackId) =>
            Task.FromResult(_known.GetValueOrDefault(trackId));

        public Task<IReadOnlyList<ITrack>> ResolveManyAsync(IReadOnlyList<string> trackIds) =>
            Task.FromResult<IReadOnlyList<ITrack>>(
                trackIds.Where(_known.ContainsKey).Select(id => _known[id]).ToList());
    }
}
