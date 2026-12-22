// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.TrackIndex;
using Aurena.Core.TypedIds;
using Aurena.Testing;

namespace Assistant.Plugin.Tests;

// Behavioural tests for the play-by-facet tools. They exercise the real static tool methods against
// in-memory facet sources and track sources, asserting on what gets published to the bus — the same surface
// the audio engine and UI observe. The selection is shuffled, so assertions are on set membership and count,
// never order.
public class DiscoveryToolsTests
{
    // Default settings (TrackLimit 50) for the cases that don't exercise the limit itself.
    private static readonly AssistantSettings Settings = new();

    [Fact]
    public async Task Browse_genres_lists_distinct_genres_alphabetically()
    {
        var lib = new Library();
        var t = lib.AddTrack("Song");
        lib.WithGenre(t, "Rock", "Jazz", "Jazz", "Blues");
        var (reader, _, _) = lib.Build();

        var result = await DiscoveryTools.BrowseGenres(reader, default);

        Assert.Equal("Blues\nJazz\nRock", result);
    }

    [Fact]
    public async Task Browse_genres_reports_an_empty_library()
    {
        var (reader, _, _) = new Library().Build();

        var result = await DiscoveryTools.BrowseGenres(reader, default);

        Assert.Equal("No genres are tagged in the library yet.", result);
    }

    [Fact]
    public async Task Play_genre_plays_the_matching_tracks_as_an_ephemeral_collection()
    {
        var lib = new Library();
        var a = lib.AddTrack("A");
        var b = lib.AddTrack("B");
        var other = lib.AddTrack("C");
        lib.WithGenre(a, "Jazz").WithGenre(b, "Jazz").WithGenre(other, "Rock");
        var (reader, sources, bus) = lib.Build();

        var result = await DiscoveryTools.PlayGenre("Jazz", reader, sources, bus, Settings, default);

        var played = PlayedCollection(bus);
        Assert.Equal("Jazz", played.Name);
        Assert.Equal(Ids(a, b), TrackIds(played));
        Assert.Contains("Playing 2 tracks", result);
    }

    [Fact]
    public async Task Play_genre_navigates_the_ui_to_the_new_collection()
    {
        var lib = new Library();
        lib.WithGenre(lib.AddTrack("A"), "Jazz");
        var (reader, sources, bus) = lib.Build();

        await DiscoveryTools.PlayGenre("Jazz", reader, sources, bus, Settings, default);

        // The two nav events LibraryTools.Play also publishes, so the user sees the collection open.
        Assert.Single(bus.Published.OfType<MediaBrowserTrackCollectionChangedEvent>());
        var view = Assert.Single(bus.Published.OfType<MediaBrowserViewChangedEvent>());
        Assert.Equal(MediaBrowserViewType.Tracks, view.ViewType);
    }

    [Fact]
    public async Task Play_genre_matches_a_substring_case_insensitively()
    {
        var lib = new Library();
        var t = lib.AddTrack("A");
        lib.WithGenre(t, "Vocal Jazz");
        var (reader, sources, bus) = lib.Build();

        await DiscoveryTools.PlayGenre("jazz", reader, sources, bus, Settings, default);

        Assert.Equal(Ids(t), TrackIds(PlayedCollection(bus)));
    }

    [Fact]
    public async Task Play_genre_counts_a_track_once_when_two_of_its_genres_match()
    {
        var lib = new Library();
        var t = lib.AddTrack("A");
        lib.WithGenre(t, "Jazz", "Acid Jazz");
        var (reader, sources, bus) = lib.Build();

        await DiscoveryTools.PlayGenre("jazz", reader, sources, bus, Settings, default);

        Assert.Single(PlayedCollection(bus).OrderedTracks);
    }

    [Fact]
    public async Task Play_genre_caps_the_queue()
    {
        var lib = new Library();
        for (var i = 0; i < 60; i++)
        {
            lib.WithGenre(lib.AddTrack($"T{i}"), "Jazz");
        }

        var (reader, sources, bus) = lib.Build();

        await DiscoveryTools.PlayGenre("Jazz", reader, sources, bus, Settings, default);

        Assert.Equal(50, PlayedCollection(bus).OrderedTracks.Count);
    }

    [Fact]
    public async Task Play_genre_caps_the_queue_at_the_configured_limit()
    {
        var lib = new Library();
        for (var i = 0; i < 20; i++)
        {
            lib.WithGenre(lib.AddTrack($"T{i}"), "Jazz");
        }

        var (reader, sources, bus) = lib.Build();

        await DiscoveryTools.PlayGenre("Jazz", reader, sources, bus, new AssistantSettings
        {
            TrackLimit = 5
        }, default);

        Assert.Equal(5, PlayedCollection(bus).OrderedTracks.Count);
    }

    [Fact]
    public async Task Play_genre_with_no_match_plays_nothing_and_says_so()
    {
        var lib = new Library();
        lib.WithGenre(lib.AddTrack("A"), "Rock");
        var (reader, sources, bus) = lib.Build();

        var result = await DiscoveryTools.PlayGenre("Jazz", reader, sources, bus, Settings, default);

        Assert.Empty(bus.Published);
        Assert.Contains("No tracks found for the genre", result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Play_genre_rejects_a_blank_argument(string genre)
    {
        var (reader, sources, bus) = new Library().Build();

        var result = await DiscoveryTools.PlayGenre(genre, reader, sources, bus, Settings, default);

        Assert.Empty(bus.Published);
        Assert.StartsWith("ERROR", result);
    }

    [Fact]
    public async Task Play_artist_plays_that_artists_tracks()
    {
        var lib = new Library();
        var a = lib.AddTrack("A", "Pink Floyd");
        var b = lib.AddTrack("B", "Pink Floyd");
        lib.AddTrack("C", "Radiohead");
        var (reader, sources, bus) = lib.Build();

        var result = await DiscoveryTools.PlayArtist("floyd", reader, sources, bus, Settings, default);

        var played = PlayedCollection(bus);
        Assert.Equal("floyd", played.Name);
        Assert.Equal(Ids(a, b), TrackIds(played));
        Assert.Contains("Playing 2 tracks", result);
    }

    [Fact]
    public async Task Play_artist_with_no_match_plays_nothing_and_says_so()
    {
        var lib = new Library();
        lib.AddTrack("A", "Radiohead");
        var (reader, sources, bus) = lib.Build();

        var result = await DiscoveryTools.PlayArtist("Bowie", reader, sources, bus, Settings, default);

        Assert.Empty(bus.Published);
        Assert.Contains("No tracks found", result);
    }

    [Fact]
    public async Task Play_artist_rejects_a_blank_argument()
    {
        var (reader, sources, bus) = new Library().Build();

        var result = await DiscoveryTools.PlayArtist("  ", reader, sources, bus, Settings, default);

        Assert.Empty(bus.Published);
        Assert.StartsWith("ERROR", result);
    }

    private static TrackCollection PlayedCollection(RecordingBus bus)
        => Assert.Single(bus.Published.OfType<MediaEngineTrackChangedEvent>()).TrackCollection;

    // Order-insensitive id comparison. TrackId is not IComparable, so sort on its string form; the played
    // queue is shuffled, so only the set of ids is meaningful, not their order.
    private static IEnumerable<string> Ids(params ITrack[] tracks) => tracks.Select(t => t.Id.ToString()).OrderBy(x => x);

    private static IEnumerable<string> TrackIds(TrackCollection collection)
        => collection.OrderedTracks.Select(t => t.Id.ToString()).OrderBy(x => x);

    // Assembles a coherent facet index + resolvable track source for one source id: every track added gets a
    // facet row (carrying its artist) and can be tagged with genres, and the same tracks resolve back through
    // the FakeTrackSource — mirroring how a real supplier keeps the index and its ITrackSource in step.
    private sealed class Library
    {
        private readonly List<TrackFacetRow> _facets = [];
        private readonly List<TrackGenreRow> _genres = [];
        private readonly SourceId _source = SharedTestData.Source;
        private readonly List<ITrack> _tracks = [];

        public ITrack AddTrack(string name, string artist = "Artist")
        {
            var track = SharedTestData.Track(name, sourceId: _source);
            _tracks.Add(track);
            _facets.Add(new TrackFacetRow
            {
                SourceId = _source,
                TrackId = track.Id,
                Name = name,
                ArtistName = artist
            });
            return track;
        }

        public Library WithGenre(ITrack track, params string[] genres)
        {
            foreach (var genre in genres)
            {
                _genres.Add(new TrackGenreRow
                {
                    SourceId = _source,
                    TrackId = track.Id,
                    Genre = genre
                });
            }

            return this;
        }

        public (StubFacetReader Reader, IEnumerable<ITrackSource> Sources, RecordingBus Bus) Build()
        {
            var sources = new FakeFacetSources
            {
                Tracks = _facets.AsQueryable(),
                Genres = _genres.AsQueryable()
            };

            return (
                new StubFacetReader(sources),
                new ITrackSource[]
                {
                    new FakeTrackSource(_source, _tracks)
                },
                new RecordingBus());
        }
    }
}