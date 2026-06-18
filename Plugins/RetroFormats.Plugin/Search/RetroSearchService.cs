// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Search;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Search;

// Retro's own search index — two LuceneTextIndex instances under retro-collections/ and retro-tracks/,
// fully separate from album's albums/ and tracks/. Retro queries never touch the album index and
// vice-versa. internal sealed, DI singleton.
internal sealed class RetroSearchService : IDisposable
{
    private const string CollectionIdField = "CollectionId";
    private const string TrackIdField = "TrackId";

    private static readonly string[] CollectionSearchFields = ["Name", "CustomName", "CustomArtist"];
    private static readonly string[] TrackSearchFields = ["Name", "Collection"];

    private readonly LuceneTextIndex _collectionIndex;
    private readonly LuceneTextIndex _trackIndex;

    public RetroSearchService() : this(AurenaPaths.SearchIndexDirectory)
    {
    }

    // The index-root overload exists so tests can point at a temp directory. DI uses the parameterless
    // constructor.
    internal RetroSearchService(string indexRoot)
    {
        _collectionIndex = new LuceneTextIndex(indexRoot, "retro-collections");
        _trackIndex = new LuceneTextIndex(indexRoot, "retro-tracks");
    }

    // Indexes a batch of collections and their subsongs in two commits total (not two per collection):
    // all tracks are staged then committed, then all collection docs are staged then committed. The
    // track commit lands before the collection commit so a collection doc is only ever durable once
    // its subsongs are — the "fully indexed" marker the resumable build relies on (a crash leaves
    // tracks-without-collection, which the resume re-indexes in full, never a collection that wrongly
    // looks complete). Committing per-collection here would fsync once per collection, which at HVSC
    // scale stalls the first build for minutes.
    public void IndexCollections(IReadOnlyCollection<RetroCollection> collections)
    {
        if (collections.Count == 0)
        {
            return;
        }

        foreach (var collection in collections)
        {
            StageCollection(collection);
        }

        _trackIndex.Commit();
        _collectionIndex.Commit();
    }

    // Convenience for single-collection callers (tests, future inline indexing). Same two-commit
    // ordering guarantee as the batch path.
    public void IndexCollection(RetroCollection collection)
    {
        IndexCollections([collection]);
    }

    private void StageCollection(RetroCollection collection)
    {
        var collectionName = RetroCollectionNaming.DisplayName(collection.CustomName, collection.Name);

        foreach (var track in collection.Tracks)
        {
            // SID subsongs are unnamed, so the file name (not the per-subsong placeholder) is the
            // searchable label. A user-edited CustomName is indexed too when present.
            var fileName = track.DisplayFileName;
            if (string.IsNullOrWhiteSpace(fileName))
            {
                continue;
            }

            var trackFields = new List<LuceneField>
            {
                new(CollectionIdField, collection.Id.ToString(), Tokenized: false),
                new("Name", fileName, Tokenized: true),
                new("Collection", collectionName, Tokenized: true)
            };
            if (!string.IsNullOrEmpty(track.CustomName))
            {
                trackFields.Add(new LuceneField("Name", track.CustomName, Tokenized: true));
            }

            _trackIndex.Upsert(TrackIdField, track.Id.ToString(), trackFields);
        }

        var fields = new List<LuceneField>
        {
            new("Name", RetroCollectionNaming.CleanAutoName(collection.Name), Tokenized: true)
        };
        if (!string.IsNullOrEmpty(collection.CustomName))
        {
            fields.Add(new LuceneField("CustomName", collection.CustomName, Tokenized: true));
        }

        if (!string.IsNullOrEmpty(collection.CustomArtist))
        {
            fields.Add(new LuceneField("CustomArtist", collection.CustomArtist, Tokenized: true));
        }

        _collectionIndex.Upsert(CollectionIdField, collection.Id.ToString(), fields);
    }

    // Empties both sub-indexes so a subsequent full build re-indexes every collection and subsong from
    // the database, rather than skipping those already present.
    public void ClearIndex()
    {
        _collectionIndex.Clear();
        _trackIndex.Clear();
    }

    public void RemoveCollection(RetroCollectionId id, IEnumerable<TrackId> trackIds)
    {
        foreach (var trackId in trackIds)
        {
            _trackIndex.Delete(TrackIdField, trackId.ToString());
        }

        _trackIndex.Commit();

        _collectionIndex.Delete(CollectionIdField, id.ToString());
        _collectionIndex.Commit();
    }

    public List<RetroCollectionId> SearchCollections(string searchTerms)
    {
        return _collectionIndex.Search(searchTerms, CollectionSearchFields)
            .Select(doc => RetroCollectionId.Parse(doc[CollectionIdField]))
            .ToList();
    }

    public List<(TrackId TrackId, RetroCollectionId CollectionId)> SearchTracks(string searchTerms)
    {
        return _trackIndex.Search(searchTerms, TrackSearchFields)
            .Select(doc => (TrackId.Parse(doc[TrackIdField]), RetroCollectionId.Parse(doc[CollectionIdField])))
            .ToList();
    }

    public IReadOnlySet<RetroCollectionId> GetIndexedCollectionIds(
        IReadOnlyCollection<RetroCollectionId> candidates)
    {
        var present = _collectionIndex.GetIndexedIds(
            CollectionIdField, candidates.Select(id => id.ToString()).ToList());
        return candidates.Where(id => present.Contains(id.ToString())).ToHashSet();
    }

    public void Dispose()
    {
        _collectionIndex.Dispose();
        _trackIndex.Dispose();
    }
}
