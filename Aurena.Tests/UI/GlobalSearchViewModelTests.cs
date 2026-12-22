// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.UI;

// GlobalSearchViewModel fans a query out to every IGlobalSearchProvider, merges the hits and ranks the whole
// set with the shared ranker, then splits it into the collection grid and the track list. These tests drive
// RunSearchAsync directly (bypassing the throttle) with an ImmediateDispatcher, so the marshalled results
// update runs inline: cross-provider merge + ranking, the collection/track split, subtitle-only matches,
// blank-query clearing, a failing provider, and opening a result.
public sealed class GlobalSearchViewModelTests
{
    private readonly SyncBus _bus = new();

    [Fact]
    public async Task RunSearchAsync_merges_all_providers_and_ranks_stronger_matches_first()
    {
        // Arrange — two providers, each contributing one hit at a different match tier for the query.
        var prefixProvider = new StubProvider(Result("Dark Side of the Moon"));
        var exactProvider = new StubProvider(Result("Dark"));
        var vm = CreateViewModel([prefixProvider, exactProvider]);

        // Act
        await vm.RunSearchAsync("Dark");

        // Assert — the exact-title hit outranks the prefix hit, regardless of provider order.
        Assert.Equal(["Dark", "Dark Side of the Moon"], vm.CollectionResults.Select(r => r.Title));
    }

    [Fact]
    public async Task RunSearchAsync_splits_collection_hits_into_the_grid_and_track_hits_into_the_list()
    {
        // Arrange — a collection-level hit (no focused track) and a track-level hit (focuses a track) for the
        // same query: the album matches on its title, its track on the shared subtitle.
        var vm = CreateViewModel([
            new StubProvider(
                Result("Dark Side of the Moon"),
                Result("Time", "Dark Side of the Moon", focus: TrackId.Generate()))
        ]);

        // Act
        await vm.RunSearchAsync("Dark");

        // Assert — the album tiles the grid on top; the track fills the compact list below.
        Assert.Equal("Dark Side of the Moon", Assert.Single(vm.CollectionResults).Title);
        Assert.Equal("Time", Assert.Single(vm.TrackResults).Title);
        Assert.True(vm.HasCollectionResults);
    }

    [Fact]
    public async Task RunSearchAsync_keeps_a_hit_that_matches_only_on_its_subtitle()
    {
        // Arrange — one hit matches "floyd" only via its subtitle; the other matches on neither field.
        var vm = CreateViewModel([
            new StubProvider(
                Result("Wish You Were Here", "Pink Floyd"),
                Result("Abbey Road", "The Beatles"))
        ]);

        // Act
        await vm.RunSearchAsync("floyd");

        // Assert
        var result = Assert.Single(vm.CollectionResults);
        Assert.Equal("Wish You Were Here", result.Title);
    }

    [Fact]
    public async Task RunSearchAsync_clears_results_for_a_blank_query()
    {
        // Arrange — a search that populated results.
        var vm = CreateViewModel([new StubProvider(Result("Dark"))]);
        await vm.RunSearchAsync("Dark");

        // Act
        await vm.RunSearchAsync("   ");

        // Assert
        Assert.Empty(vm.CollectionResults);
        Assert.Empty(vm.TrackResults);
    }

    [Fact]
    public async Task RunSearchAsync_keeps_going_when_a_provider_throws()
    {
        // Arrange — a broken provider must drop only its own results, not fail the whole search.
        var vm = CreateViewModel([new ThrowingProvider(), new StubProvider(Result("Dark"))]);

        // Act
        await vm.RunSearchAsync("Dark");

        // Assert
        var result = Assert.Single(vm.CollectionResults);
        Assert.Equal("Dark", result.Title);
    }

    [Fact]
    public async Task OpenAsync_publishes_an_open_for_the_owning_collection_focused_on_the_track()
    {
        // Arrange — a track store that owns the result's collection id, and a captured open event.
        var collectionId = Guid.NewGuid();
        var focusTrackId = TrackId.Generate();
        var native = new FakeCollection
        {
            CollectionId = collectionId,
            Name = "Album"
        };
        var vm = CreateViewModel([], new FakeStore(native));

        OpenCollectionEvent? captured = null;
        _bus.Subscribe<OpenCollectionEvent>(e => captured = e);

        // Act
        await vm.OpenAsync(Result("Time", collectionId: collectionId, focus: focusTrackId));

        // Assert
        Assert.NotNull(captured);
        Assert.Equal(collectionId, captured.Collection.CollectionId);
        Assert.Equal(focusTrackId, captured.FocusTrackId);
    }

    [Fact]
    public async Task PlayAsync_opens_then_plays_a_collection_hit_from_the_first_track()
    {
        // Arrange — an album/retro-collection hit (no focused track). Its native collection has three tracks.
        var collectionId = Guid.NewGuid();
        var native = new FakeCollection
        {
            CollectionId = collectionId,
            Name = "Album",
            OrderedTracks = [Track(), Track(), Track()]
        };
        var vm = CreateViewModel([], new FakeStore(native));

        OpenCollectionEvent? opened = null;
        MediaEngineTrackChangedEvent? played = null;
        _bus.Subscribe<OpenCollectionEvent>(e => opened = e);
        _bus.Subscribe<MediaEngineTrackChangedEvent>(e => played = e);

        // Act
        await vm.PlayAsync(Result("Album", collectionId: collectionId));

        // Assert — it both opened the collection and started it playing from the top.
        Assert.NotNull(opened);
        Assert.NotNull(played);
        Assert.Equal(collectionId, played.TrackCollection.CollectionId);
        Assert.Equal(0, played.NewTrackIndex);
    }

    [Fact]
    public async Task PlayAsync_plays_the_focused_track_for_a_track_level_hit()
    {
        // Arrange — a subsong/episode hit that focuses the middle track of its collection.
        var collectionId = Guid.NewGuid();
        var focus = Track();
        var native = new FakeCollection
        {
            CollectionId = collectionId,
            Name = "Collection",
            OrderedTracks = [Track(), focus, Track()]
        };
        var vm = CreateViewModel([], new FakeStore(native));

        MediaEngineTrackChangedEvent? played = null;
        _bus.Subscribe<MediaEngineTrackChangedEvent>(e => played = e);

        // Act
        await vm.PlayAsync(Result("Time", collectionId: collectionId, focus: focus.Id));

        // Assert — playback starts at the focused track, not the top of the collection.
        Assert.NotNull(played);
        Assert.Equal(1, played.NewTrackIndex);
    }

    [Fact]
    public async Task A_double_click_pre_empts_the_deferred_single_click_open()
    {
        // Arrange — opening switches the shell away from the results list, so a single click defers its open
        // to give a double-click (open + play) a chance to pre-empt it. Without that, the same result would
        // be opened twice (once by the single click, once by the double).
        var collectionId = Guid.NewGuid();
        var native = new FakeCollection
        {
            CollectionId = collectionId,
            Name = "Album",
            OrderedTracks = [Track(), Track()]
        };
        var vm = CreateViewModel([], new FakeStore(native));

        var opens = 0;
        MediaEngineTrackChangedEvent? played = null;
        _bus.Subscribe<OpenCollectionEvent>(_ => opens++);
        _bus.Subscribe<MediaEngineTrackChangedEvent>(e => played = e);

        // Act — a single click starts a deferred open; a double-click lands before the window elapses.
        var deferredOpen = vm.OpenAsync(Result("Album", collectionId: collectionId));
        await vm.PlayAsync(Result("Album", collectionId: collectionId));
        await deferredOpen; // let the (now-cancelled) single-click open unwind

        // Assert — opened exactly once, via the play path, and started playing.
        Assert.Equal(1, opens);
        Assert.NotNull(played);
    }

    [Fact]
    public async Task Opening_a_result_records_the_active_query_in_recent_searches()
    {
        // Arrange — acting on a result should remember the search that surfaced it, even without Enter.
        var collectionId = Guid.NewGuid();
        var native = new FakeCollection
        {
            CollectionId = collectionId,
            Name = "Album",
            OrderedTracks = [Track()]
        };
        var vm = CreateViewModel([], new FakeStore(native));
        vm.Query = "dark side";

        // Act — open (play) a result while that query is active.
        await vm.PlayAsync(Result("Album", collectionId: collectionId));

        // Assert — the query is now the most-recent entry.
        Assert.Equal<string>(["dark side"], vm.RecentSearches);
    }

    [Fact]
    public async Task A_single_character_query_is_not_recorded()
    {
        // Arrange — a stray one-character query isn't a search worth keeping.
        var collectionId = Guid.NewGuid();
        var native = new FakeCollection
        {
            CollectionId = collectionId,
            Name = "Album",
            OrderedTracks = [Track()]
        };
        var vm = CreateViewModel([], new FakeStore(native));
        vm.Query = "a";

        // Act
        await vm.PlayAsync(Result("Album", collectionId: collectionId));

        // Assert — nothing recorded.
        Assert.Empty(vm.RecentSearches);
    }

    [Fact]
    public async Task RunSearchAsync_showsTheWaitAnimation_whileTheProvidersAreStillAnswering()
    {
        // A query fans out to every provider, so until they answer an in-flight search is indistinguishable
        // from one that found nothing. The spinner is what tells those apart.
        var provider = new GatedProvider(Result("Dark Side"));
        var vm = CreateViewModel([provider]);

        var search = vm.RunSearchAsync("Dark");

        Assert.True(vm.IsSearching);
        Assert.True(vm.ShowSearchingSpinner); // nothing to show yet, so the animation stands in

        provider.Release();
        await search;

        Assert.False(vm.IsSearching);
        Assert.False(vm.ShowSearchingSpinner);
    }

    [Fact]
    public async Task RunSearchAsync_doesNotCoverResultsItAlreadyHas()
    {
        // Refining a query that already has hits leaves them on screen — the animation stands in for
        // results, so it must not blank them behind a spinner on every keystroke.
        var provider = new GatedProvider(Result("Dark Side"));
        var vm = CreateViewModel([provider]);

        var first = vm.RunSearchAsync("Dark");
        provider.Release();
        await first;
        Assert.Equal(1, vm.ResultCount);

        // A second query is out, but the previous hits are still listed.
        var refining = vm.RunSearchAsync("Dark S");

        Assert.True(vm.IsSearching);
        Assert.False(vm.ShowSearchingSpinner); // there is something to show, so no spinner over it

        provider.Release();
        await refining;
    }

    [Fact]
    public async Task RunSearchAsync_supersededMidFlight_leavesTheAnimationRunningForTheNewerQuery()
    {
        // The superseding search cancels the first one's token. If the cancelled search cleared the flag on
        // its way out, it would switch the spinner off a moment after the newer query turned it on — the
        // user would see the animation blink out while a search was still running.
        var provider = new GatedProvider(Result("Dark Side"));
        var vm = CreateViewModel([provider]);

        var first = vm.RunSearchAsync("Dark");
        Assert.True(vm.IsSearching);

        var second = vm.RunSearchAsync("Wish"); // cancels the first's token
        await first; // the cancelled search unwinds

        // The first search is done, but the second is still out — the animation has to keep running.
        Assert.True(vm.IsSearching);

        await provider.WaitForCallsAsync(2);
        provider.Release();
        await second;
        Assert.False(vm.IsSearching);
    }

    [Fact]
    public async Task RunSearchAsync_blankQuery_stopsTheWaitAnimation()
    {
        var vm = CreateViewModel([new StubProvider(Result("Dark Side"))]);
        await vm.RunSearchAsync("Dark");

        await vm.RunSearchAsync("   ");

        Assert.False(vm.IsSearching);
        Assert.False(vm.ShowSearchingSpinner);
    }

    private GlobalSearchViewModel CreateViewModel(
        IEnumerable<IGlobalSearchProvider> providers, params ITrackStore[] stores)
        => new(providers, stores, [], _bus, new ConfigurationBuilder().Build(), new ImmediateDispatcher(),
            NullLogger<GlobalSearchViewModel>.Instance);

    private static GlobalSearchResult Result(
        string title, string? subtitle = null, Guid collectionId = default, TrackId? focus = null,
        string? fallbackIcon = null, MediaBadge? badge = null, MediaBadge? secondaryBadge = null)
        => new()
        {
            Title = title,
            Subtitle = subtitle,
            Badge = badge ?? new MediaBadge
            {
                Key = "format",
                Label = "Format",
                Category = BadgeCategory.Kind
            },
            SecondaryBadge = secondaryBadge,
            CollectionId = collectionId,
            FocusTrackId = focus,
            FallbackIcon = fallbackIcon
        };

    private static MediaBadge Format(string key)
        => new()
        {
            Key = key,
            Label = key.ToUpperInvariant(),
            Category = BadgeCategory.FileFormat
        };

    private static MediaBadge Platform(string key)
        => new()
        {
            Key = key,
            Label = key.ToUpperInvariant(),
            Category = BadgeCategory.Platform
        };

    [Fact]
    public async Task RunSearchAsync_builds_a_facet_per_distinct_track_badge_excluding_collection_kinds()
    {
        // Two track hits (FLAC + MP3) and a collection hit (Kind badge). The strip offers the two formats;
        // the collection Kind is not a track facet.
        var vm = CreateViewModel([
            new StubProvider(
                Result("Song Album"),
                Result("Song One", focus: TrackId.Generate(), badge: Format("flac")),
                Result("Song Two", focus: TrackId.Generate(), badge: Format("mp3")))
        ]);

        await vm.RunSearchAsync("Song");

        Assert.True(vm.HasBadgeFacets);
        Assert.Equal(["FLAC", "MP3"], vm.Facets.Formats.Select(f => f.Badge.Label));
    }

    [Fact]
    public async Task RunSearchAsync_splits_format_facets_from_machine_facets()
    {
        // A retro ".ay" subsong carries a format (AY) and a machine (Spectrum); an album FLAC track carries only
        // a format. The two formats land in the left group, the machine in the right group.
        var vm = CreateViewModel([
            new StubProvider(
                Result("Song Cobra", focus: TrackId.Generate(), badge: Format("ay"), secondaryBadge: Platform("zxspectrum")),
                Result("Song Time", focus: TrackId.Generate(), badge: Format("flac")))
        ]);

        await vm.RunSearchAsync("Song");

        Assert.Equal(["AY", "FLAC"], vm.Facets.Formats.Select(f => f.Badge.Label));
        Assert.Equal(["ZXSPECTRUM"], vm.Facets.Machines.Select(f => f.Badge.Label));
    }

    [Fact]
    public async Task Toggling_a_facet_narrows_the_track_list_without_re_querying()
    {
        var vm = CreateViewModel([
            new StubProvider(
                Result("Song One", focus: TrackId.Generate(), badge: Format("flac")),
                Result("Song Two", focus: TrackId.Generate(), badge: Format("mp3")))
        ]);
        await vm.RunSearchAsync("Song");
        Assert.Equal(2, vm.TrackResults.Count);

        // Select FLAC → only the FLAC track remains.
        var flac = vm.Facets.All.Single(f => f.Badge.Key == "flac");
        flac.ToggleCommand.Execute(null);

        Assert.Equal(["Song One"], vm.TrackResults.Select(r => r.Title));

        // Deselect → both return, no new query needed.
        flac.ToggleCommand.Execute(null);
        Assert.Equal(2, vm.TrackResults.Count);
    }

    [Fact]
    public async Task A_secondary_platform_badge_contributes_a_facet_and_narrows_across_categories()
    {
        // A retro ".ay" subsong carries a format (AY) and a machine (Spectrum); an album FLAC track carries
        // only a format. Selecting the platform excludes the album track (no platform badge).
        var vm = CreateViewModel([
            new StubProvider(
                Result("Song Cobra", focus: TrackId.Generate(), badge: Format("ay"), secondaryBadge: Platform("zxspectrum")),
                Result("Song Time", focus: TrackId.Generate(), badge: Format("flac")))
        ]);
        await vm.RunSearchAsync("Song");

        vm.Facets.All.Single(f => f.Badge.Key == "zxspectrum").ToggleCommand.Execute(null);

        Assert.Equal(["Song Cobra"], vm.TrackResults.Select(r => r.Title));
    }

    [Fact]
    public async Task RunSearchAsync_shows_a_coverless_tiles_source_glyph_and_hides_it_when_none_supplied()
    {
        // Arrange — no artwork resolvers, so every tile is coverless: one hit supplies its source's identity
        // glyph, the other supplies none.
        var vm = CreateViewModel([
            new StubProvider(
                Result("With icon", fallbackIcon: nameof(PackIconPhosphorIconsKind.Cpu)),
                Result("Without icon"))
        ]);

        // Act
        await vm.RunSearchAsync("icon");

        // Assert — the tile with a glyph shows it; the tile without one stays a blank card.
        var withIcon = Assert.Single(vm.CollectionResults, t => t.Title == "With icon");
        Assert.True(withIcon.ShowFallbackIcon);
        Assert.Equal(PackIconPhosphorIconsKind.Cpu, withIcon.FallbackIcon.PhosphorKind);

        var withoutIcon = Assert.Single(vm.CollectionResults, t => t.Title == "Without icon");
        Assert.False(withoutIcon.ShowFallbackIcon);
    }

    private static ITrack Track() => new FakeTrack();

    // A provider whose search blocks until the test releases it, so the in-flight window is observable.
    // Each release re-arms the gate, so one provider can hold a succession of searches.
    private sealed class GatedProvider(params GlobalSearchResult[] results) : IGlobalSearchProvider
    {
        private TaskCompletionSource _gate = new();
        private readonly SemaphoreSlim _arrived = new(0);

        public async Task<IReadOnlyList<GlobalSearchResult>> SearchAsync(string query, CancellationToken ct)
        {
            // Take the gate before announcing the call, so a Release the announcement lets through opens this
            // call's gate rather than the fresh one it swaps in.
            var gate = Volatile.Read(ref _gate);
            _arrived.Release();
            await gate.Task.WaitAsync(ct);
            return results;
        }

        public void Release() => Interlocked.Exchange(ref _gate, new TaskCompletionSource()).TrySetResult();

        // A search can reach the provider after its caller has moved on (a superseding search first awaits the
        // cancellation of the one before it), so a test releasing it must wait for it to arrive first.
        public async Task WaitForCallsAsync(int count)
        {
            for (var i = 0; i < count; i++)
            {
                Assert.True(await _arrived.WaitAsync(TimeSpan.FromSeconds(10)), "a search never reached the provider");
            }
        }
    }

    private sealed class StubProvider(params GlobalSearchResult[] results) : IGlobalSearchProvider
    {
        public Task<IReadOnlyList<GlobalSearchResult>> SearchAsync(string query, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<GlobalSearchResult>>(results);
    }

    private sealed class ThrowingProvider : IGlobalSearchProvider
    {
        public Task<IReadOnlyList<GlobalSearchResult>> SearchAsync(string query, CancellationToken ct)
            => throw new InvalidOperationException("provider is broken");
    }

    private sealed class FakeCollection : TrackCollection
    {
        public override string SourcePluginName => "Test";
    }

    private sealed class FakeTrack : ITrack
    {
        public TrackId Id { get; } = TrackId.Generate();
        public SourceId SourceId { get; } = SourceId.Generate();
        public string Name => "track";
        public int Index { get; }
        public int DiscNumber { get; }
        public TimeSpan Duration { get; }
        public string FilePath => string.Empty;
        public int SubsongIndex { get; }
    }

    private sealed class FakeStore(TrackCollection? native) : ITrackStore
    {
        public TrackCollection? GetItem(Guid id) => null;

        public Task<TrackCollection?> GetHydratedItemAsync(Guid id)
            => Task.FromResult(native is not null && native.CollectionId == id ? native : null);
    }
}