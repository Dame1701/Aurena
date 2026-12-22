// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Search;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Tests;

// RetroRemoteSearchProvider surfaces retro hits to the remote web search. The behaviour that matters at
// the remote boundary is the id encoding: the remote play/browse handlers and ITrackStore all deal in
// bare guids (Guid.TryParse), so a collection id must be unwrapped from its prefixed RetroCollectionId
// form or the play call 404s — the bug where retro results were found but couldn't be played. Track ids
// stay in their prefixed TrackId form (the handler round-trips them through TrackId.Parse).
public sealed class RetroRemoteSearchProviderTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly string _indexRoot;
    private readonly ServiceProvider _provider;
    private readonly RetroSearchService _search;

    public RetroRemoteSearchProviderTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        var services = new ServiceCollection();
        services.AddDbContext<RetroContext>(o => o.UseSqlite(_connection));
        services.AddScoped<RetroRepository>();
        services.AddUnitOfWork<RetroContext>();
        _provider = services.BuildServiceProvider();
        using var scope = _provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<RetroContext>().Database.EnsureCreated();

        _indexRoot = Path.Combine(Path.GetTempPath(), $"aurena-retro-rsp-{Guid.NewGuid():N}");
        _search = new RetroSearchService(_indexRoot);
    }

    public void Dispose()
    {
        _search.Dispose();
        _provider.Dispose();
        _connection.Dispose();
        if (Directory.Exists(_indexRoot))
        {
            Directory.Delete(_indexRoot, true);
        }
    }

    private RetroRemoteSearchProvider CreateProvider(int minSubsongDurationSeconds = 0)
        => new(
            _search,
            new RetroFormatsSettings
            {
                MinSubsongDurationSeconds = minSubsongDurationSeconds
            },
            _provider.GetRequiredService<IServiceScopeFactory>());

    private async Task<(RetroCollection Collection, RetroTrack Track)> SeedAndIndexAsync()
    {
        var collection = new RetroCollection
        {
            Name = "Commando"
        };
        var track = new RetroTrack("Commando/theme.sid")
        {
            Name = "Theme",
            Index = 1,
            SubsongIndex = 0,
            CollectionId = collection.Id
        };
        collection.Tracks.Add(track);

        await using var context = _provider.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope()
            .ServiceProvider.GetRequiredService<RetroContext>();
        context.Add(collection);
        await context.SaveChangesAsync();

        _search.IndexCollection(collection);
        return (collection, track);
    }

    [Fact]
    public async Task CollectionResult_IdIsABareGuid_TheRemoteHandlersCanParse()
    {
        var (collection, _) = await SeedAndIndexAsync();

        var result = (await CreateProvider().SearchAsync("Commando")).Single(r => r.Type == "retrocollection");

        // The remote PlayCollection/BrowseCollection handlers gate on Guid.TryParse, so a prefixed id 404s.
        Assert.True(Guid.TryParse(result.Id, out var parsed));
        Assert.Equal((Guid)collection.Id, parsed);
    }

    [Fact]
    public async Task TrackResult_CollectionIdIsABareGuid_AndIdIsTheParseableTrackId()
    {
        var (collection, track) = await SeedAndIndexAsync();

        // The track is indexed under its Collection field too, so the collection name also matches it.
        var result = (await CreateProvider().SearchAsync("Commando")).Single(r => r.Type == "retrotrack");

        // PlayCollectionTrack parses the collection id with Guid.TryParse and the track id with TrackId.Parse.
        Assert.True(Guid.TryParse(result.CollectionId, out var collectionGuid));
        Assert.Equal((Guid)collection.Id, collectionGuid);
        Assert.Equal(track.Id, TrackId.Parse(result.Id));
    }

    [Fact]
    public async Task TrackResults_ShortSubsongsBelowTheMinimumAreFiltered_UnknownLengthKept()
    {
        var collection = new RetroCollection
        {
            Name = "Commando"
        };
        var longTrack = new RetroTrack("Commando/long.sid")
        {
            Name = "Long",
            Index = 1,
            SubsongIndex = 0,
            CollectionId = collection.Id,
            Duration = TimeSpan.FromSeconds(120)
        };
        var shortTrack = new RetroTrack("Commando/short.sid")
        {
            Name = "Short",
            Index = 2,
            SubsongIndex = 0,
            CollectionId = collection.Id,
            Duration = TimeSpan.FromSeconds(5)
        };
        var unknownTrack = new RetroTrack("Commando/unknown.sid")
        {
            Name = "Unknown",
            Index = 3,
            SubsongIndex = 0,
            CollectionId = collection.Id,
            Duration = TimeSpan.Zero
        };
        collection.Tracks.Add(longTrack);
        collection.Tracks.Add(shortTrack);
        collection.Tracks.Add(unknownTrack);

        await using (var context = _provider.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope()
                         .ServiceProvider.GetRequiredService<RetroContext>())
        {
            context.Add(collection);
            await context.SaveChangesAsync();
        }

        _search.IndexCollection(collection);

        // The same min-duration filter the desktop library search applies must hold at the remote
        // boundary: the short subsong is hidden, the long one and the unknown-length (zero) one stay.
        var trackResults = (await CreateProvider(minSubsongDurationSeconds: 30).SearchAsync("Commando"))
            .Where(r => r.Type == "retrotrack")
            .ToList();

        var ids = trackResults.Select(r => TrackId.Parse(r.Id)).ToHashSet();
        Assert.Contains(longTrack.Id, ids);
        Assert.Contains(unknownTrack.Id, ids);
        Assert.DoesNotContain(shortTrack.Id, ids);
    }

    [Fact]
    public async Task JukeboxTrackTypes_MatchTheTrackResultTypeItEmits()
    {
        await SeedAndIndexAsync();
        var provider = CreateProvider();

        var trackResult = (await provider.SearchAsync("Commando")).Single(r => r.Type == "retrotrack");

        // The jukebox scopes its add-a-track search to JukeboxTrackTypes; a drift from the Type actually
        // emitted here would silently hide retro tracks from the jukebox.
        Assert.Contains(trackResult.Type, provider.JukeboxTrackTypes);
    }
}