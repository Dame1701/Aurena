// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.Platforms;
using Aurena.Core.Remote;
using Aurena.Core.Remote.Dtos;
using Aurena.Core.TypedIds;
using Aurena.Testing;

namespace Assistant.Plugin.Tests;

// The play tool's platform disambiguation: when several computers share a tune title, the machine the user
// named must win over whichever provider happened to return its version first. The fake library models
// exactly that — one "HydroFool" per platform, C64 listed first (the version that used to always win).
public class LibraryToolsTests
{
    [Fact]
    public async Task Play_with_a_platform_picks_that_machines_version()
    {
        var library = HydroFoolAcrossThreeMachines();
        var bus = new RecordingBus();

        var result = await LibraryTools.Play(
            "HydroFool", "Amstrad", library.Providers, library.Stores, bus, default);

        Assert.Equal("HydroFool [AmstradCpc]", PlayedCollection(bus).Name);
        Assert.Contains("HydroFool", result);
    }

    [Fact]
    public async Task Play_with_an_alias_resolves_to_the_platform()
    {
        var library = HydroFoolAcrossThreeMachines();
        var bus = new RecordingBus();

        await LibraryTools.Play("HydroFool", "Speccy", library.Providers, library.Stores, bus, default);

        Assert.Equal("HydroFool [ZxSpectrum]", PlayedCollection(bus).Name);
    }

    [Fact]
    public async Task Play_without_a_platform_keeps_the_first_match()
    {
        var library = HydroFoolAcrossThreeMachines();
        var bus = new RecordingBus();

        await LibraryTools.Play("HydroFool", null, library.Providers, library.Stores, bus, default);

        // C64 is listed first, so the unqualified behaviour is unchanged.
        Assert.Equal("HydroFool [C64]", PlayedCollection(bus).Name);
    }

    [Fact]
    public async Task Play_reports_when_that_platform_has_no_version()
    {
        var library = HydroFoolAcrossThreeMachines();
        var bus = new RecordingBus();

        var result = await LibraryTools.Play("HydroFool", "Atari", library.Providers, library.Stores, bus, default);

        Assert.Empty(bus.Published);
        Assert.Contains("No Atari version", result);
    }

    private static TrackCollection PlayedCollection(RecordingBus bus)
        => Assert.Single(bus.Published.OfType<MediaEngineTrackChangedEvent>()).TrackCollection;

    private static FakeLibrary HydroFoolAcrossThreeMachines() => new(
    [
        (ComputerPlatform.C64, "HydroFool"),
        (ComputerPlatform.ZxSpectrum, "HydroFool"),
        (ComputerPlatform.AmstradCpc, "HydroFool")
    ]);

    // Builds a search provider and a track store that agree: each entry is a retro "track" hit carrying its
    // platform, and the store resolves that hit's collection id back to a one-track collection named for the
    // platform, so a test can assert which machine's version actually played.
    private sealed class FakeLibrary
    {
        private readonly List<RemoteSearchResult> _hits = [];
        private readonly Dictionary<Guid, TrackCollection> _collections = [];

        public FakeLibrary(IReadOnlyList<(ComputerPlatform Platform, string Title)> entries)
        {
            foreach (var (platform, title) in entries)
            {
                var collectionId = Guid.NewGuid();
                var track = SharedTestData.Track(title, id: TrackId.Generate());

                _collections[collectionId] = new TrackCollection
                {
                    CollectionId = collectionId,
                    Name = $"{title} [{platform}]",
                    OrderedTracks = [track]
                };

                _hits.Add(new RemoteSearchResult(
                    track.Id.ToString(), "retrotrack", title, null, null, collectionId.ToString(), platform));
            }
        }

        public IEnumerable<IRemoteSearchProvider> Providers => [new FakeProvider(_hits)];

        public IEnumerable<ITrackStore> Stores => [new FakeStore(_collections)];

        private sealed class FakeProvider(IReadOnlyList<RemoteSearchResult> hits) : IRemoteSearchProvider
        {
            public string ProviderName => "Fake";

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
