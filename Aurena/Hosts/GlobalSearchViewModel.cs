// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using System.Reactive.Linq;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Search;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.UI;
using Aurena.UI.Extensions;
using Avalonia.Threading;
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
    private readonly IMemoryMessageBus _messageBus;
    private readonly ILogger<GlobalSearchViewModel> _logger;
    private readonly IReadOnlyList<IGlobalSearchProvider> _providers;
    private readonly IReadOnlyList<ITrackStore> _trackStores;
    private readonly IReadOnlyList<ISearchTileArtworkResolver> _artworkResolvers;

    // The latest query's cancellation source. A newer query cancels the older in-flight fan-out (latest
    // wins), so a slow provider can never overwrite fresher results.
    private CancellationTokenSource? _searchCts;

    // How long a single click waits before it opens, so a double-click (open + play) can pre-empt it.
    // Opening switches the shell away from the results list (ShowGlobalSearch goes false, unmounting this
    // view), so if the first click opened immediately the double-click's second press would land on the
    // track view and never reach PlayResultCommand. Deferring keeps the list mounted long enough to tell a
    // single click from a double. Kept as short as reliably covers the gap between a double-click's two
    // presses — any longer just makes a single click feel sluggish.
    private static readonly TimeSpan DoubleClickWindow = TimeSpan.FromMilliseconds(200);

    // The pending single-click open. A double-click cancels it before it fires.
    private CancellationTokenSource? _pendingOpenCts;

    public GlobalSearchViewModel(
        IEnumerable<IGlobalSearchProvider> providers,
        IEnumerable<ITrackStore> trackStores,
        IEnumerable<ISearchTileArtworkResolver> artworkResolvers,
        IMemoryMessageBus messageBus,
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

        this.WhenAnyValue(x => x.Query)
            .Skip(1)
            .Throttle(TimeSpan.FromMilliseconds(300))
            .DistinctUntilChanged()
            .Subscribe(query => _ = RunSearchAsync(query));
    }

    public string Query
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    // Collection-level hits (albums, retro collections, podcast feeds) shown as an artwork grid at the top,
    // and the track / subsong / episode hits shown as the compact list below. The one ranked result set is
    // split by whether a hit focuses a track, so a collection and its own tracks can both surface without the
    // grid and the list fighting over the same row.
    internal ObservableCollection<SearchCollectionTile> CollectionResults { get; } = [];

    public ObservableCollection<GlobalSearchResult> TrackResults { get; } = [];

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

        try
        {
            var hits = await Task.WhenAll(_providers.Select(p => SafeSearchAsync(p, query, token)));
            if (token.IsCancellationRequested)
            {
                return;
            }

            var ranked = SearchMatchRanker.Order(
                hits.SelectMany(h => h), query, r => [r.Title, r.Subtitle], r => r.Title);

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
                CollectionResults.ReplaceWith(collectionTiles);
                TrackResults.ReplaceWith(trackHits);
                HasCollectionResults = CollectionResults.Count > 0;
            });
        }
        catch (OperationCanceledException)
        {
        }
    }

    // Wraps a collection-level hit as a grid tile: resolves its cover art through the owning plugin and binds
    // the host's deferred open / play to this specific result (the shared tile passes no command parameter).
    private SearchCollectionTile BuildTile(GlobalSearchResult result)
        => new(result, ResolveArtwork(result.CollectionId), r => _ = OpenAsync(r), r => _ = PlayAsync(r));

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
        CollectionResults.Clear();
        TrackResults.Clear();
        HasCollectionResults = false;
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

        await NavigateAsync(result, play: false);
    }

    // Double-click. Cancels any pending single-click open, then opens the result and immediately starts it
    // playing. A track-level hit (subsong / episode) plays that track; a collection-level hit (album, retro
    // collection, feed) starts at the first track.
    internal Task PlayAsync(GlobalSearchResult result)
    {
        _pendingOpenCts?.Cancel();
        return NavigateAsync(result, play: true);
    }

    // Shared open core: re-hydrates the native collection by id through the owning track store, opens it via
    // the standard in-app path, and — for the play path — starts it playing at the right track.
    private async Task NavigateAsync(GlobalSearchResult result, bool play)
    {
        foreach (var store in _trackStores)
        {
            if (await store.GetHydratedItemAsync(result.CollectionId) is { } collection)
            {
                _messageBus.PublishOpenCollection(collection, result.FocusTrackId);
                if (play)
                {
                    _messageBus.PublishTrackChange(collection, TrackIndexToPlay(collection, result.FocusTrackId));
                }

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
