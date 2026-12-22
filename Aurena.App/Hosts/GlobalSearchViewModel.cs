// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Linq;
using Aurena.Core;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Search;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Extensions;
using Avalonia.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using ReactiveUI;

namespace Aurena;

// Drives the host's unified global search: fans a throttled query out to every IGlobalSearchProvider,
// merges their hits, and ranks the whole set with the one shared ranker so results from different plugins
// interleave by relevance. A search stays fast (providers are local index lookups), and a broken provider
// only drops its own results — it never fails the search. Opening a result re-hydrates the owning plugin's
// native collection by id through its track store, then reuses the standard in-app open path.
public sealed class GlobalSearchViewModel : ViewModelBase
{

    // How many recent search terms the rolling list keeps, oldest dropping off the bottom.
    private const int MaxRecentSearches = 20;

    // Shortest (trimmed) query worth remembering — a stray single character isn't a search anyone wants to
    // return to, but real two-letter terms (e.g. "U2") still count.
    private const int MinRecentSearchLength = 2;

    // How long a single click waits before it opens, so a double-click (open + play) can pre-empt it.
    // Opening switches the shell away from the results list (ShowGlobalSearch goes false, unmounting this
    // view), so if the first click opened immediately the double-click's second press would land on the
    // track view and never reach PlayResultCommand. Deferring keeps the list mounted long enough to tell a
    // single click from a double. Kept as short as reliably covers the gap between a double-click's two
    // presses — any longer just makes a single click feel sluggish.
    private static readonly TimeSpan DoubleClickWindow = TimeSpan.FromMilliseconds(200);
    private readonly IReadOnlyList<ISearchTileArtworkResolver> _artworkResolvers;
    private readonly ILogger<GlobalSearchViewModel> _logger;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IReadOnlyList<IGlobalSearchProvider> _providers;
    private readonly IReadOnlyList<ITrackStore> _trackStores;

    // Every track hit from the latest search, before the badge filter — the source the facet strip re-narrows
    // from on a toggle, so flipping a chip never re-runs the query.
    private IReadOnlyList<GlobalSearchResult> _allTrackHits = [];

    // The pending single-click open. A double-click cancels it before it fires.
    private CancellationTokenSource? _pendingOpenCts;

    // The latest query's cancellation source. A newer query cancels the older in-flight fan-out (latest
    // wins), so a slow provider can never overwrite fresher results.
    private CancellationTokenSource? _searchCts;

    public GlobalSearchViewModel(
        IEnumerable<IGlobalSearchProvider> providers,
        IEnumerable<ITrackStore> trackStores,
        IEnumerable<ISearchTileArtworkResolver> artworkResolvers,
        IMemoryMessageBus messageBus,
        IConfiguration configuration,
        IDispatcher dispatcher,
        ILogger<GlobalSearchViewModel> logger)
        : base(dispatcher, messageBus)
    {
        _messageBus = messageBus;
        _logger = logger;
        _providers = providers.ToList();
        _trackStores = trackStores.ToList();
        _artworkResolvers = artworkResolvers.ToList();

        // Open returns immediately and defers the actual open on a background task (see OpenAsync), so the
        // row button isn't greyed out for the whole double-click window while the command "executes".
        OpenResultCommand = ReactiveCommand.Create<GlobalSearchResult>(result => _ = OpenAsync(result));
        PlayResultCommand = ReactiveCommand.CreateFromTask<GlobalSearchResult>(PlayAsync);

        // The filter bar's trailing clear button; enabled only while a facet chip is selected.
        ClearFilterCommand = ReactiveCommand.Create(ClearFilter, this.WhenAnyValue(x => x.IsFilterActive));

        // Enter commits the current query to the rolling recent list; a recent term re-runs its search;
        // the × removes one term and Clear empties the list. Each change persists via the bus.
        CommitSearchCommand = ReactiveCommand.CreateFromTask(() => RecordSearch(Query));

        // The results footer's back button empties the query, which returns the shell from the results view
        // to the panels (the host watches Query) — the same effect as the search box's × button.
        ClearSearchCommand = ReactiveCommand.Create(() => { Query = string.Empty; });
        SelectRecentCommand = ReactiveCommand.Create<string>(SelectRecent);
        RemoveRecentCommand = ReactiveCommand.Create<string>(RemoveRecent);
        ClearRecentSearchesCommand = ReactiveCommand.Create(ClearRecentSearches);

        SeedRecentSearches(configuration);

        this.WhenAnyValue(x => x.Query)
            .Skip(1)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .Subscribe(query => _ = RunSearchAsync(query));

        // Typing into the box hides the flyout; it only ever re-opens on a fresh focus (see
        // NotifySearchBoxFocused), never on its own from a query change.
        this.WhenAnyValue(x => x.Query)
            .Where(q => !string.IsNullOrEmpty(q))
            .Subscribe(_ => ShowRecentSearches = false);
    }

    public string Query
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // The rolling list of recently committed search terms, most-recent-first (see WithRecorded). Seeded from
    // Shell:RecentSearches at startup and re-persisted whenever it changes.
    public ObservableCollection<string> RecentSearches { get; } = [];

    // Whether the recent-searches flyout is open. Opened by the view when the empty box gains focus (see
    // NotifySearchBoxFocused); closed by picking a term, by typing, by emptying the list, or by a
    // light-dismiss click outside the popup (which writes back through the TwoWay IsOpen binding — hence a
    // public setter).
    public bool ShowRecentSearches
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Enter in the search box records the current query into the recent list.
    public ReactiveCommand<Unit, Unit> CommitSearchCommand { get; }

    // The results footer's back button clears the search and returns to the panels.
    public ReactiveCommand<Unit, Unit> ClearSearchCommand { get; }

    // Total results currently shown across the collection grid and the (badge-filtered) track list — the
    // footer's "Items found" count. Recomputed whenever either result set changes.
    public int ResultCount
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowSearchingSpinner));
        }
    }

    // True while a query is out with the providers. Set as the fan-out begins and cleared when its results
    // land — but only by the search that is still the current one, so a query superseded mid-flight leaves
    // the flag to its replacement rather than switching the spinner off underneath it.
    public bool IsSearching
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(ShowSearchingSpinner));
        }
    }

    // The wait animation stands in for results, so it shows only while there are none to show. Refining a
    // query that already has hits leaves them on screen (and re-ranks in place) rather than blanking them
    // behind a spinner on every keystroke.
    public bool ShowSearchingSpinner => IsSearching && ResultCount == 0;

    // Clicking a recent term re-runs its search.
    public ReactiveCommand<string, Unit> SelectRecentCommand { get; }

    // The per-row × removes one term from the recent list.
    public ReactiveCommand<string, Unit> RemoveRecentCommand { get; }

    // Clears the whole recent list.
    public ReactiveCommand<Unit, Unit> ClearRecentSearchesCommand { get; }

    // Collection-level hits (albums, retro collections, podcast feeds) shown as an artwork grid at the top,
    // and the track / subsong / episode hits shown as the compact list below. The one ranked result set is
    // split by whether a hit focuses a track, so a collection and its own tracks can both surface without the
    // grid and the list fighting over the same row.
    internal ObservableCollection<SearchCollectionTile> CollectionResults { get; } = [];

    public ObservableCollection<GlobalSearchResult> TrackResults { get; } = [];

    // The toggleable badge chips shown above the results, one per distinct badge present across the current
    // track hits (formats and platforms the user could actually narrow to), split by facet so the bar reads
    // formats on the left and machines on the right. Rebuilt on each search, their selection preserved; toggling
    // one re-narrows TrackResults in place without re-querying. The chip collections and their rebuild plumbing
    // are the shared BadgeFacetGroups; this VM only supplies which badges each group shows (the query's hits).
    internal BadgeFacetGroups Facets { get; } = new();

    // Drives the filter bar's visibility so it collapses when there is nothing to narrow by.
    public bool HasBadgeFacets
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Clears the facet selection; bound to the filter bar's trailing clear button.
    public ReactiveCommand<Unit, Unit> ClearFilterCommand { get; }

    // True when any facet chip is selected — gates the clear button's enabled state.
    public bool IsFilterActive
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Drives the collection grid's visibility so it (and its section spacing) collapses when a query matches
    // only tracks. Raised from the UI lane alongside the collection refresh.
    public bool HasCollectionResults
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Opens the clicked result in its owning plugin's detail view (single-click, bound from each results row).
    public ReactiveCommand<GlobalSearchResult, Unit> OpenResultCommand { get; }

    // Opens the double-clicked result and immediately starts it playing (bound from each results row).
    public ReactiveCommand<GlobalSearchResult, Unit> PlayResultCommand { get; }

    // Runs one query: cancels any in-flight search, then (for a non-blank query) fans out to every provider,
    // merges and ranks the hits, and replaces the results — unless a newer query cancelled this one first.
    internal async Task RunSearchAsync(string query)
    {
        var cts = new CancellationTokenSource();
        var previous = Interlocked.Exchange(ref _searchCts, cts);
        if (previous is not null)
        {
            await previous.CancelAsync();
            previous.Dispose();
        }

        var token = cts.Token;

        if (string.IsNullOrWhiteSpace(query))
        {
            await RunOnUi(ClearResults);
            return;
        }

        await RunOnUi(() => IsSearching = true);

        try
        {
            var hits = await Task.WhenAll(_providers.Select(p => SafeSearchAsync(p, query, token)));
            if (token.IsCancellationRequested)
            {
                return;
            }

            var ranked = SearchMatchRanker.Order(hits.SelectMany(h => h), query, r => [r.Title, r.Subtitle], r => r.Title);
            if (token.IsCancellationRequested)
            {
                return;
            }

            // A collection-level hit (album / retro collection / feed) has no focused track; everything else
            // is a track / subsong / episode. Partition preserves the shared ranker's order within each group.
            var collectionTiles = ranked.Where(r => r.FocusTrackId is null).Select(BuildTile).ToList();
            var trackHits = ranked.Where(r => r.FocusTrackId is not null).ToList();

            await RunOnUi(() =>
            {
                _allTrackHits = trackHits;
                CollectionResults.ReplaceWith(collectionTiles);
                HasCollectionResults = CollectionResults.Count > 0;
                RebuildBadgeFacets();
                ApplyBadgeFilter();
            });
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            // Only the search still in flight clears the flag. A superseded one has already had its token
            // cancelled and _searchCts swapped for its replacement's, so it leaves the spinner running for
            // the newer query instead of stopping it a moment after that query started.
            if (ReferenceEquals(Volatile.Read(ref _searchCts), cts))
            {
                await RunOnUi(() => IsSearching = false);
            }
        }
    }

    // Wraps a collection-level hit as a grid tile: resolves its cover art through the owning plugin and binds
    // the host's deferred open / play to this specific result (the shared tile passes no command parameter).
    private SearchCollectionTile BuildTile(GlobalSearchResult result) => new(result, ResolveArtwork(result.CollectionId), r => _ = OpenAsync(r), r => _ = PlayAsync(r));

    // The first resolver to claim the collection supplies its artwork; none means the tile shows the
    // placeholder backing (retro collections and podcast feeds have no cached cover art today).
    private AlbumIdAndService? ResolveArtwork(Guid collectionId)
    {
        foreach (var resolver in _artworkResolvers)
        {
            if (resolver.Resolve(collectionId) is { } handle)
            {
                return handle;
            }
        }

        return null;
    }

    private void ClearResults()
    {
        IsSearching = false;
        _allTrackHits = [];
        CollectionResults.Clear();
        TrackResults.Clear();
        HasCollectionResults = false;
        Facets.Clear();
        HasBadgeFacets = false;
        IsFilterActive = false;
        UpdateResultCount();
    }

    // Rebuilds the chip strips by co-refinement over the current track hits (each mapped to its format + optional
    // machine): the format group shows what the machine selection allows and vice versa — so selecting a machine
    // narrows the formats to only those its tracks carry — with selected chips pinned. Collection Kind badges
    // never appear (a track hit carries a format, not a Kind). The shared BadgeFacetGroups owns the policy.
    private void RebuildBadgeFacets()
        => HasBadgeFacets = Facets.RefineFrom(TrackHitBadges(), OnBadgeFacetToggled);

    // Each track hit as its badge set (format + machine when present), the items the facet co-refinement narrows
    // over.
    private IReadOnlyList<IReadOnlyList<MediaBadge>> TrackHitBadges()
        => _allTrackHits
            .Select(hit => (IReadOnlyList<MediaBadge>)new[]
                {
                    hit.Badge,
                    hit.SecondaryBadge
                }
                .OfType<MediaBadge>()
                .ToList())
            .ToList();

    // A chip was toggled: re-derive both strips against the new selection (each narrowed by the other), then
    // re-narrow the track list through the combined selection.
    private void OnBadgeFacetToggled()
    {
        RebuildBadgeFacets();
        ApplyBadgeFilter();
    }

    // Clears every selected chip, then runs the standard toggle path: re-refine the strips (lifting the dimming)
    // and re-narrow the track list from the unfiltered hits.
    private void ClearFilter()
    {
        Facets.ClearSelection();
        OnBadgeFacetToggled();
    }

    // Re-narrows the shown track list from the unfiltered hits through the current chip selection. Runs on the
    // UI lane (chip toggles and the search completion both call it) and never re-queries.
    private void ApplyBadgeFilter()
    {
        var filter = CurrentBadgeFilter();
        IsFilterActive = !filter.IsEmpty;
        TrackResults.ReplaceWith(
            _allTrackHits.Where(hit => filter.Matches(hit.Badge, hit.SecondaryBadge)).ToList());
        UpdateResultCount();
    }

    // The footer count is the total of what the two result sets actually show: the collection tiles plus the
    // badge-filtered track rows. Called from both places either set changes (search completion, chip toggle,
    // clear), so the footer always matches what's on screen.
    private void UpdateResultCount() => ResultCount = CollectionResults.Count + TrackResults.Count;

    private BadgeFilter CurrentBadgeFilter()
    {
        var selected = Facets.Selected.ToImmutableArray();
        return selected.IsEmpty
            ? BadgeFilter.Empty
            : new BadgeFilter
            {
                Selected = selected
            };
    }

    // Records a query at the top of the recent list — used both when the user commits with Enter and when
    // they open or play a result from the search view (so a search that led somewhere is remembered even
    // without pressing Enter). Marshalled to the UI thread because it mutates the bound list and the open
    // path may run on a background navigation task; a no-op (query already at the top) skips the persist.
    private Task RecordSearch(string query)
    {
        if (query.Trim().Length < MinRecentSearchLength)
        {
            return Task.CompletedTask;
        }

        return RunOnUi(() =>
        {
            var updated = WithRecorded(RecentSearches, query, MaxRecentSearches);
            if (!RecentSearches.SequenceEqual(updated))
            {
                PublishRecent(updated);
            }
        });
    }

    // Clicking a recent term closes the flyout and re-runs its search (setting Query drives the existing
    // throttled search subscription).
    private void SelectRecent(string term)
    {
        ShowRecentSearches = false;
        Query = term;
    }

    private void RemoveRecent(string term) =>
        PublishRecent(RecentSearches
            .Where(t => !string.Equals(t, term, StringComparison.OrdinalIgnoreCase))
            .ToImmutableArray());

    private void ClearRecentSearches() => PublishRecent([]);

    // The view calls this when the empty search box gains focus: show the flyout if there is anything to
    // show. (An in-progress query keeps the box in results mode, so there is nothing recent to offer.)
    public void NotifySearchBoxFocused() =>
        ShowRecentSearches = string.IsNullOrEmpty(Query) && RecentSearches.Count > 0;

    // Replaces the bound list with the new terms, keeps the flyout open only while it still has terms, and
    // persists the change through the bus (SettingsPersistenceService writes Shell:RecentSearches).
    private void PublishRecent(ImmutableArray<string> terms)
    {
        RecentSearches.ReplaceWith(terms);
        ShowRecentSearches = ShowRecentSearches && RecentSearches.Count > 0;
        _messageBus.Publish(new RecentSearchesChangedEvent(terms));
    }

    // Reads the persisted recent terms (a JSON array flattened by the config system) back into the list at
    // startup, preserving their saved most-recent-first order.
    private void SeedRecentSearches(IConfiguration configuration)
    {
        var seeded = configuration.GetSection("Shell:RecentSearches")
            .GetChildren()
            .OrderBy(c => int.TryParse(c.Key, out var index) ? index : int.MaxValue)
            .Select(c => c.Value)
            .Where(v => !string.IsNullOrWhiteSpace(v));

        foreach (var term in seeded)
        {
            RecentSearches.Add(term!);
        }
    }

    // Pure rolling-list rule: a blank term is ignored; otherwise the trimmed term goes to the front, any
    // earlier case-insensitive occurrence is dropped (so it moves up rather than duplicating), and the list
    // is capped to the newest `cap` terms.
    internal static ImmutableArray<string> WithRecorded(IEnumerable<string> existing, string term, int cap)
    {
        var trimmed = term.Trim();
        if (trimmed.Length == 0)
        {
            return existing.ToImmutableArray();
        }

        return existing
            .Where(t => !string.Equals(t, trimmed, StringComparison.OrdinalIgnoreCase))
            .Prepend(trimmed)
            .Take(cap)
            .ToImmutableArray();
    }

    // Single-click. Defers the open by the double-click window so a double-click can pre-empt it (see
    // DoubleClickWindow); if no second click cancels it, opens the result in its owning plugin's detail view.
    internal async Task OpenAsync(GlobalSearchResult result)
    {
        var cts = new CancellationTokenSource();
        _pendingOpenCts?.Cancel();
        _pendingOpenCts?.Dispose();
        _pendingOpenCts = cts;

        try
        {
            await Task.Delay(DoubleClickWindow, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return; // a double-click pre-empted this open
        }

        await NavigateAsync(result, false);
    }

    // Double-click. Cancels any pending single-click open, then opens the result and immediately starts it
    // playing. A track-level hit (subsong / episode) plays that track; a collection-level hit (album, retro
    // collection, feed) starts at the first track.
    internal Task PlayAsync(GlobalSearchResult result)
    {
        _pendingOpenCts?.Cancel();
        return NavigateAsync(result, true);
    }

    // Shared open core: re-hydrates the native collection by id through the owning track store, opens it via
    // the standard in-app path, and — for the play path — starts it playing at the right track. Acting on a
    // result also records the query that surfaced it, so a search the user followed through is remembered
    // even without pressing Enter.
    private async Task NavigateAsync(GlobalSearchResult result, bool play)
    {
        var query = Query;
        foreach (var store in _trackStores)
        {
            if (await store.GetHydratedItemAsync(result.CollectionId) is { } collection)
            {
                _messageBus.PublishOpenCollection(collection, result.FocusTrackId);
                if (play)
                {
                    _messageBus.PublishTrackChange(collection, TrackIndexToPlay(collection, result.FocusTrackId));
                }

                await RecordSearch(query);
                return;
            }
        }
    }

    // Where playback starts: the focused track for a track-level hit, else the first track — an album or
    // retro-collection result opens and plays from the top.
    private static int TrackIndexToPlay(TrackCollection collection, TrackId? focusTrackId)
    {
        if (focusTrackId is { } id)
        {
            var index = collection.OrderedTracks.FindIndex(t => t.Id == id);
            if (index >= 0)
            {
                return index;
            }
        }

        return 0;
    }

    // A single provider's search, isolated: a failing provider logs and contributes nothing rather than
    // failing the whole search. Cancellation propagates so the fan-out abandons together.
    private async Task<IReadOnlyList<GlobalSearchResult>> SafeSearchAsync(
        IGlobalSearchProvider provider, string query, CancellationToken token)
    {
        try
        {
            return await provider.SearchAsync(query, token);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Global search provider {Provider} failed", provider.GetType().Name);
            return [];
        }
    }
}