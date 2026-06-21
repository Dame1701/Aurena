// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Infrastructure.Search;

// Shared shape for a search service backed by two LuceneTextIndex instances: a "collection" index
// (album / retro-collection) and a "track" index, where each track doc also stores its owning
// collection id. Album and retro otherwise duplicate the same plumbing — open both indexes, search
// each over its fields and map the string ids back to typed ids, diff indexed ids for the resumable
// build, clear, and dispose. That all lives here once; subclasses supply the index/field names and
// the typed-id parsers via EntitySearchConfig, and keep their own (genuinely module-specific) staging.
//
// The typed ids share no common interface, so the string -> id mapping is supplied as a delegate
// (e.g. AlbumId.Parse); id -> string is the universal ToString(). Deals only in the typed-id types
// and the generic LuceneTextIndex, so it carries no dependency on any plugin.
public abstract class EntitySearchService<TCollectionId, TTrackId> : IDisposable
    where TCollectionId : notnull
    where TTrackId : notnull
{
    private readonly EntitySearchConfig<TCollectionId, TTrackId> _config;

    protected EntitySearchService(string indexRoot, EntitySearchConfig<TCollectionId, TTrackId> config)
    {
        _config = config;
        CollectionIndex = new LuceneTextIndex(indexRoot, config.CollectionIndexName);
        TrackIndex = new LuceneTextIndex(indexRoot, config.TrackIndexName);
    }

    // Exposed to subclasses so their (module-specific) staging can upsert/delete by id term. The
    // collection-id field is the track doc's link back to its collection, so subclasses stage it on
    // track docs too.
    protected LuceneTextIndex CollectionIndex { get; }
    protected LuceneTextIndex TrackIndex { get; }
    protected string CollectionIdField => _config.CollectionIdField;
    protected string TrackIdField => _config.TrackIdField;

    // The set of collection ids currently present in the persisted index. The index build diffs this
    // against the DB to index only what's missing (resumable after a crash) and remove what's stale,
    // rather than wiping and rebuilding from scratch.
    public IReadOnlySet<TCollectionId> GetIndexedCollectionIds(IReadOnlyCollection<TCollectionId> candidates)
    {
        var present = CollectionIndex.GetIndexedIds(
            _config.CollectionIdField, candidates.Select(id => id.ToString()!).ToList());
        return candidates.Where(id => present.Contains(id.ToString()!)).ToHashSet();
    }

    public List<TCollectionId> SearchCollections(string searchTerms)
    {
        return CollectionIndex.Search(searchTerms, _config.CollectionSearchFields)
            .Select(doc => _config.ParseCollectionId(doc[_config.CollectionIdField]))
            .ToList();
    }

    public List<(TTrackId TrackId, TCollectionId CollectionId)> SearchTracks(string searchTerms)
    {
        return TrackIndex.Search(searchTerms, _config.TrackSearchFields)
            .Select(doc => (
                _config.ParseTrackId(doc[_config.TrackIdField]),
                _config.ParseCollectionId(doc[_config.CollectionIdField])))
            .ToList();
    }

    // Empties both sub-indexes so a subsequent full build re-indexes every collection and track from
    // the database, rather than skipping those already present.
    public void ClearIndex()
    {
        CollectionIndex.Clear();
        TrackIndex.Clear();
    }

    public void Dispose()
    {
        CollectionIndex.Dispose();
        TrackIndex.Dispose();
    }
}

// The typed binding for an EntitySearchService's two indexes: each index's directory name, its id
// field, the fields a query scores against, and how to turn a stored string id back into the typed id.
public sealed record EntitySearchConfig<TCollectionId, TTrackId>(
    string CollectionIndexName,
    string CollectionIdField,
    IReadOnlyList<string> CollectionSearchFields,
    Func<string, TCollectionId> ParseCollectionId,
    string TrackIndexName,
    string TrackIdField,
    IReadOnlyList<string> TrackSearchFields,
    Func<string, TTrackId> ParseTrackId);
