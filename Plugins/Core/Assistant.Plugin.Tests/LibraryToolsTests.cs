// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.Platforms;
using Aurena.Core.Remote;
using Aurena.Core.Remote.Dtos;
using Aurena.Core.TypedIds;
using Aurena.Testing;

namespace Assistant.Plugin.Tests;

// The play tool's disambiguation of same-title versions, across two axes: the retro machine (platform) and
// the library a track lives in (source). The fake library models both — one hit per (platform, source) — and
// the store resolves each hit back to a one-track collection named for it, so a test can assert which version
// actually played.
public class LibraryToolsTests
{
    [Fact]
    public async Task Play_with_a_platform_picks_that_machines_version()
    {
        var library = HydroFoolAcrossThreeMachines();
        var bus = new RecordingBus();

        var result = await LibraryTools.Play(
            "HydroFool", library.Providers, library.Stores, bus, default, "Amstrad");

        Assert.Equal("HydroFool [AmstradCpc]", PlayedCollection(bus).Name);
        Assert.Contains("HydroFool", result);
    }

    [Fact]
    public async Task Play_with_an_alias_resolves_to_the_platform()
    {
        var library = HydroFoolAcrossThreeMachines();
        var bus = new RecordingBus();

        await LibraryTools.Play("HydroFool", library.Providers, library.Stores, bus, default, "Speccy");

        Assert.Equal("HydroFool [ZxSpectrum]", PlayedCollection(bus).Name);
    }

    [Fact]
    public async Task Play_without_a_platform_keeps_the_first_match()
    {
        var library = HydroFoolAcrossThreeMachines();
        var bus = new RecordingBus();

        await LibraryTools.Play("HydroFool", library.Providers, library.Stores, bus, default);

        // No platform argument at all — the model omits it for ordinary music, and the tool must still play.
        // Every HydroFool here is retro, so the non-retro preference finds nothing to prefer and keeps the
        // first match (C64 is listed first) — the unqualified behaviour is unchanged.
        Assert.Equal("HydroFool [C64]", PlayedCollection(bus).Name);
    }

    [Fact]
    public async Task Play_reports_when_that_platform_has_no_version()
    {
        var library = HydroFoolAcrossThreeMachines();
        var bus = new RecordingBus();

        var result = await LibraryTools.Play("HydroFool", library.Providers, library.Stores, bus, default, "Atari");

        Assert.Empty(bus.Published);
        Assert.Contains("No Atari version", result);
    }

    [Fact]
    public async Task Play_without_a_source_prefers_ordinary_music_over_a_chiptune()
    {
        var library = ComfortablyNumbAsMusicAndChiptune();
        var bus = new RecordingBus();

        await LibraryTools.Play("Comfortably Numb", library.Providers, library.Stores, bus, default);

        // Same title in Albums (non-retro) and Retro (a chiptune): a bare name means the ordinary recording.
        Assert.Equal("Comfortably Numb (Albums)", PlayedCollection(bus).Name);
    }

    [Fact]
    public async Task Play_with_source_retro_picks_the_chiptune()
    {
        var library = ComfortablyNumbAsMusicAndChiptune();
        var bus = new RecordingBus();

        await LibraryTools.Play("Comfortably Numb", library.Providers, library.Stores, bus, default, source: "Retro");

        Assert.Equal("Comfortably Numb [C64]", PlayedCollection(bus).Name);
    }

    [Fact]
    public async Task Play_with_source_names_the_library()
    {
        var library = ComfortablyNumbAsMusicAndChiptune();
        var bus = new RecordingBus();

        await LibraryTools.Play("Comfortably Numb", library.Providers, library.Stores, bus, default, source: "albums");

        // Match is case-insensitive, so "albums" resolves the "Albums" source.
        Assert.Equal("Comfortably Numb (Albums)", PlayedCollection(bus).Name);
    }

    [Fact]
    public async Task Play_reports_when_that_source_has_no_version()
    {
        var library = ComfortablyNumbAsMusicAndChiptune();
        var bus = new RecordingBus();

        var result = await LibraryTools.Play(
            "Comfortably Numb", library.Providers, library.Stores, bus, default, source: "Subsonic");

        Assert.Empty(bus.Published);
        Assert.Contains("Subsonic", result);
    }

    [Fact]
    public async Task Play_tracks_plays_the_named_tracks_as_one_ordered_queue()
    {
        var library = TwoDistinctTracks();
        var bus = new RecordingBus();

        var result = await LibraryTools.PlayTracks(
        [
            new LibraryTools.PlayTrackRequest("HydroFool", "Amstrad"),
            new LibraryTools.PlayTrackRequest("Bobby Bearing")
        ], library.Providers, library.Stores, bus, default);

        // One track-change event carrying one queue — not two events that would each replace the last.
        var queue = PlayedCollection(bus);
        Assert.Equal(["HydroFool", "Bobby Bearing"], queue.OrderedTracks.Select(t => t.Name));
        Assert.Contains("2 tracks", result);
    }

    [Fact]
    public async Task Play_tracks_plays_what_resolves_and_reports_what_did_not()
    {
        var library = TwoDistinctTracks();
        var bus = new RecordingBus();

        // The second entry names a source the title doesn't live in, so it resolves to nothing — the queue
        // must still play the first and name the one it couldn't find.
        var result = await LibraryTools.PlayTracks(
        [
            new LibraryTools.PlayTrackRequest("HydroFool", "Amstrad"),
            new LibraryTools.PlayTrackRequest("Bobby Bearing", Source: "Subsonic")
        ], library.Providers, library.Stores, bus, default);

        var queue = PlayedCollection(bus);
        Assert.Equal(["HydroFool"], queue.OrderedTracks.Select(t => t.Name));
        Assert.Contains("Bobby Bearing", result);
    }

    [Fact]
    public async Task Play_tracks_reports_when_none_resolve_and_plays_nothing()
    {
        var library = TwoDistinctTracks();
        var bus = new RecordingBus();

        // Both entries target a machine no version exists on, so nothing resolves and nothing is played.
        var result = await LibraryTools.PlayTracks(
        [
            new LibraryTools.PlayTrackRequest("HydroFool", "Atari"),
            new LibraryTools.PlayTrackRequest("Bobby Bearing", "Atari")
        ], library.Providers, library.Stores, bus, default);

        Assert.Empty(bus.Published.OfType<MediaEngineTrackChangedEvent>());
        Assert.Contains("could be found", result);
    }

    // Two different titles so a queue's ordering and per-item resolution are observable by track name (the
    // same-title fixtures above can't distinguish sequence members).
    private static FakeLibrary TwoDistinctTracks() => new(
    [
        (ComputerPlatform.AmstradCpc, "HydroFool", "Retro"),
        (null, "Bobby Bearing", "Albums")
    ]);

    private static TrackCollection PlayedCollection(RecordingBus bus)
        => Assert.Single(bus.Published.OfType<MediaEngineTrackChangedEvent>()).TrackCollection;

    // One "HydroFool" per platform, all in the Retro source, C64 listed first (the version that used to win).
    private static FakeLibrary HydroFoolAcrossThreeMachines() => new(
    [
        (ComputerPlatform.C64, "HydroFool", "Retro"),
        (ComputerPlatform.ZxSpectrum, "HydroFool", "Retro"),
        (ComputerPlatform.AmstradCpc, "HydroFool", "Retro")
    ]);

    // The same title as an ordinary Albums track (no platform) and a Retro chiptune — the collision the source
    // axis exists to resolve.
    private static FakeLibrary ComfortablyNumbAsMusicAndChiptune() => new(
    [
        (null, "Comfortably Numb", "Albums"),
        (ComputerPlatform.C64, "Comfortably Numb", "Retro")
    ]);

    // Builds search providers and a track store that agree: each entry is a "track" hit carrying its platform
    // (null for ordinary music), grouped into one provider per source (named for it, since the tool stamps a
    // result's Source from ProviderName). The store resolves each hit's collection id back to a one-track
    // collection named for its version, so a test can assert which one actually played.
    private sealed class FakeLibrary
    {
        private readonly Dictionary<string, List<RemoteSearchResult>> _bySource = new(StringComparer.Ordinal);
        private readonly Dictionary<Guid, TrackCollection> _collections = [];

        public FakeLibrary(IReadOnlyList<(ComputerPlatform? Platform, string Title, string Source)> entries)
        {
            foreach (var (platform, title, source) in entries)
            {
                var collectionId = Guid.NewGuid();
                var track = SharedTestData.Track(title, TrackId.Generate());

                _collections[collectionId] = new TrackCollection
                {
                    CollectionId = collectionId,
                    Name = platform is { } p ? $"{title} [{p}]" : $"{title} ({source})",
                    OrderedTracks = [track]
                };

                if (!_bySource.TryGetValue(source, out var hits))
                {
                    hits = [];
                    _bySource[source] = hits;
                }

                hits.Add(new RemoteSearchResult(
                    track.Id.ToString(), "retrotrack", title, null, null, collectionId.ToString(), platform));
            }
        }

        // One provider per source, named for it — the tool stamps each result's Source from ProviderName.
        public IEnumerable<IRemoteSearchProvider> Providers =>
            _bySource.Select(entry => new FakeProvider(entry.Key, entry.Value));

        public IEnumerable<ITrackStore> Stores => [new FakeStore(_collections)];

        private sealed class FakeProvider(string name, IReadOnlyList<RemoteSearchResult> hits) : IRemoteSearchProvider
        {
            public string ProviderName => name;

            public Task<IEnumerable<RemoteSearchResult>> SearchAsync(string query, CancellationToken ct = default)
                => Task.FromResult<IEnumerable<RemoteSearchResult>>(hits);
        }

        private sealed class FakeStore(IReadOnlyDictionary<Guid, TrackCollection> collections) : ITrackStore
        {
            public TrackCollection? GetItem(Guid id) => collections.GetValueOrDefault(id);

            public Task<TrackCollection?> GetHydratedItemAsync(Guid id)
                => Task.FromResult(collections.GetValueOrDefault(id));
        }
    }
}