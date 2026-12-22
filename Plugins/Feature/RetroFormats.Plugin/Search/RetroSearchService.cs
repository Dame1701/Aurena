// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Search;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Search;

// Retro's own search index — two LuceneTextIndex instances under retro-collections/ and retro-tracks/,
// fully separate from album's albums/ and tracks/. Retro queries never touch the album index and
// vice-versa. The shared two-index search/diff/clear/dispose plumbing lives in EntitySearchService;
// this adds only retro's staging (subsong-aware indexing with its commit ordering) and removal.
// internal sealed, DI singleton.
internal sealed class RetroSearchService : EntitySearchService<RetroCollectionId, TrackId>
{
    private static readonly EntitySearchConfig<RetroCollectionId, TrackId> Config = new(
        "retro-collections",
        "CollectionId",
        ["Name", "CustomName", "CustomArtist"],
        RetroCollectionId.Parse,
        "retro-tracks",
        "TrackId",
        ["Name", "Collection"],
        TrackId.Parse);

    public RetroSearchService() : this(AurenaPaths.SearchIndexDirectory)
    {
    }

    // The index-root overload exists so tests can point at a temp directory. DI uses the parameterless
    // constructor.
    internal RetroSearchService(string indexRoot) : base(indexRoot, Config)
    {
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

        TrackIndex.Commit();
        CollectionIndex.Commit();
    }

    // Convenience for single-collection callers (tests, future inline indexing). Same two-commit
    // ordering guarantee as the batch path.
    public void IndexCollection(RetroCollection collection)
    {
        IndexCollections([collection]);
    }

    // Removes pruned collections from the index: each collection doc plus every track doc that points at
    // it, matched on the stored CollectionId term so no track-id list is needed. Keeps the index in step
    // with a scan that deleted whole collections from the DB, so search stops returning hits that no
    // longer hydrate.
    public void RemoveCollections(IReadOnlyCollection<RetroCollectionId> ids)
    {
        if (ids.Count == 0)
        {
            return;
        }

        foreach (var id in ids)
        {
            TrackIndex.Delete(CollectionIdField, id.ToString());
            CollectionIndex.Delete(CollectionIdField, id.ToString());
        }

        TrackIndex.Commit();
        CollectionIndex.Commit();
    }

    // Removes individually-pruned subsongs (their file gone, but their collection survives) from the
    // track index by track id, leaving the collection doc intact.
    public void RemoveTracks(IReadOnlyCollection<TrackId> trackIds)
    {
        if (trackIds.Count == 0)
        {
            return;
        }

        foreach (var trackId in trackIds)
        {
            TrackIndex.Delete(TrackIdField, trackId.ToString());
        }

        TrackIndex.Commit();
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
                new(CollectionIdField, collection.Id.ToString(), false),
                new("Name", fileName, true),
                new("Collection", collectionName, true)
            };

            // AY (and other multi-subsong formats) give each subsong its own title in Name, e.g.
            // "Burnin' Rubber - Title"; index it so those titles are searchable. SID subsongs are
            // untitled and fall back to the file-derived name, so only index Name when it adds a real
            // label beyond the file name.
            if (!string.IsNullOrWhiteSpace(track.Name)
                && !string.Equals(track.Name, fileName, StringComparison.Ordinal))
            {
                trackFields.Add(new LuceneField("Name", track.Name, true));
            }

            if (!string.IsNullOrEmpty(track.CustomName))
            {
                trackFields.Add(new LuceneField("Name", track.CustomName, true));
            }

            TrackIndex.Upsert(TrackIdField, track.Id.ToString(), trackFields);
        }

        var fields = new List<LuceneField>
        {
            new("Name", RetroCollectionNaming.CleanAutoName(collection.Name), true)
        };
        if (!string.IsNullOrEmpty(collection.CustomName))
        {
            fields.Add(new LuceneField("CustomName", collection.CustomName, true));
        }

        if (!string.IsNullOrEmpty(collection.CustomArtist))
        {
            fields.Add(new LuceneField("CustomArtist", collection.CustomArtist, true));
        }

        CollectionIndex.Upsert(CollectionIdField, collection.Id.ToString(), fields);
    }
}