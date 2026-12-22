// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Search;

namespace RetroFormats.Plugin.Tests;

// RetroSearchService is retro's own Lucene index (separate retro-collections/ + retro-tracks/ dirs).
// These run against a real Lucene FSDirectory in a temp folder and cover the query side (prefix/fuzzy/
// multi-field), removals, and the resumable GetIndexedCollectionIds id-diff the build relies on.
public sealed class RetroSearchServiceTests : IDisposable
{
    private readonly string _indexRoot =
        Path.Combine(Path.GetTempPath(), $"AurenaRetroSearch_{Guid.NewGuid():N}");

    private readonly RetroSearchService _search;

    public RetroSearchServiceTests()
    {
        _search = new RetroSearchService(_indexRoot);
    }

    public void Dispose()
    {
        _search.Dispose();
        if (Directory.Exists(_indexRoot))
        {
            Directory.Delete(_indexRoot, true);
        }
    }

    private static RetroCollection Collection(string name, params string[] trackNames)
    {
        var collection = new RetroCollection
        {
            Name = name
        };
        var index = 0;
        foreach (var trackName in trackNames)
        {
            collection.Tracks.Add(new RetroTrack($"{name}/{trackName}.sid")
            {
                Name = trackName,
                Index = ++index,
                SubsongIndex = index - 1,
                CollectionId = collection.Id
            });
        }

        return collection;
    }

    // ── SearchCollections ──────────────────────────────────────────────────────────

    [Fact]
    public void SearchCollections_FindsByName()
    {
        var collection = Collection("Hubbard_Rob");
        _search.IndexCollection(collection);

        Assert.Contains(collection.Id, _search.SearchCollections("Hubbard"));
    }

    [Fact]
    public void SearchCollections_ToleratesSingleCharacterTypo()
    {
        var collection = Collection("Galway");
        _search.IndexCollection(collection);

        // "Galwax" is edit-distance 1.
        Assert.Contains(collection.Id, _search.SearchCollections("Galwax"));
    }

    [Fact]
    public void SearchCollections_MatchesOnCustomName()
    {
        var collection = new RetroCollection
        {
            Name = "Disk001",
            CustomName = "Commando"
        };
        _search.IndexCollection(collection);

        Assert.Contains(collection.Id, _search.SearchCollections("Commando"));
    }

    [Fact]
    public void SearchCollections_MatchesOnCustomArtist()
    {
        var collection = new RetroCollection
        {
            Name = "Disk001",
            CustomArtist = "Martin Galway"
        };
        _search.IndexCollection(collection);

        Assert.Contains(collection.Id, _search.SearchCollections("Galway"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SearchCollections_BlankQuery_ReturnsEmpty(string query)
    {
        _search.IndexCollection(Collection("Hubbard_Rob"));

        Assert.Empty(_search.SearchCollections(query));
    }

    [Fact]
    public void SearchCollections_DoesNotReturnRemoved()
    {
        var collection = Collection("Removable", "Tune");
        _search.IndexCollection(collection);

        _search.RemoveCollections([collection.Id]);

        Assert.DoesNotContain(collection.Id, _search.SearchCollections("Removable"));
    }

    [Fact]
    public void IndexCollection_SameId_UpdatesInPlace()
    {
        var collection = new RetroCollection
        {
            Name = "Disk001",
            CustomName = "Old Title"
        };
        _search.IndexCollection(collection);

        collection.CustomName = "Commando";
        _search.IndexCollection(collection);

        Assert.Contains(collection.Id, _search.SearchCollections("Commando"));
        Assert.Empty(_search.SearchCollections("Old"));
    }

    // ── SearchTracks ───────────────────────────────────────────────────────────────

    [Fact]
    public void SearchTracks_FindsBySubsongName_AndReturnsTrackAndCollectionIds()
    {
        var collection = Collection("Hubbard_Rob", "Commando", "Monty on the Run");
        _search.IndexCollection(collection);

        var commando = collection.Tracks.Single(t => t.Name == "Commando");

        Assert.Contains((commando.Id, collection.Id), _search.SearchTracks("Commando"));
    }

    [Fact]
    public void SearchTracks_MatchesOnCollectionField()
    {
        var collection = Collection("Hubbard_Rob", "Commando");
        _search.IndexCollection(collection);

        var track = collection.Tracks[0];

        Assert.Contains((track.Id, collection.Id), _search.SearchTracks("Hubbard"));
    }

    // A subsong is indexed under its file-name label — SID subsongs are themselves unnamed, so a blank
    // Name is normal and must still be searchable by file name. The only subsong that gets skipped is one
    // whose path yields no usable file name at all: it has nothing searchable, so it is dropped entirely
    // even though its collection name ("Findable") would otherwise match.
    [Fact]
    public void SearchTracks_SkipsSubsongsWithNoUsableFileName()
    {
        var collection = new RetroCollection
        {
            Name = "Findable"
        };
        collection.Tracks.Add(new RetroTrack("Findable/.sid")
        {
            Name = "",
            CollectionId = collection.Id
        });
        _search.IndexCollection(collection);

        Assert.Empty(_search.SearchTracks("Findable"));
    }

    [Fact]
    public void SearchTracks_FindsUnnamedSubsongByFileName()
    {
        var collection = new RetroCollection
        {
            Name = "Hubbard_Rob"
        };
        var track = new RetroTrack("Hubbard_Rob/Commando.sid")
        {
            Name = "",
            CollectionId = collection.Id
        };
        collection.Tracks.Add(track);
        _search.IndexCollection(collection);

        Assert.Contains((track.Id, collection.Id), _search.SearchTracks("Commando"));
    }

    // Regression: the index holds one doc per subsong, so a single many-subsong tune (worse, one copied
    // across several pools) can exceed the default hit cap. Downstream the library filters those hits by
    // duration — with only the default cap, a tune's many short subsongs fill it and its few long ones are
    // dropped before the filter runs, so the tune vanishes from search. The larger cap the library passes
    // must retrieve them all so the filter has the long ones to keep.
    [Fact]
    public void SearchTracks_LargerCap_RetrievesEverySubsongOfAHeavilySubsongedTune()
    {
        var collection = new RetroCollection
        {
            Name = "CPC"
        };
        for (var i = 0; i < 25; i++)
        {
            collection.Tracks.Add(new RetroTrack("CPC/Hydrofool.ay")
            {
                Name = "Hydrofool",
                Index = i + 1,
                SubsongIndex = i,
                CollectionId = collection.Id
            });
        }

        _search.IndexCollection(collection);

        // The default cap truncates the tune's 25 subsongs; the explicit larger pool returns all of them.
        Assert.Equal(20, _search.SearchTracks("Hydrofool").Count);
        Assert.Equal(25, _search.SearchTracks("Hydrofool", 500).Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SearchTracks_BlankQuery_ReturnsEmpty(string query)
    {
        _search.IndexCollection(Collection("Hubbard_Rob", "Commando"));

        Assert.Empty(_search.SearchTracks(query));
    }

    // ── GetIndexedCollectionIds (resume) ─────────────────────────────────────────────

    [Fact]
    public void GetIndexedCollectionIds_ReturnsOnlyIndexed()
    {
        var a = Collection("A", "t");
        var b = Collection("B", "t");
        var notIndexed = Collection("C", "t");
        _search.IndexCollection(a);
        _search.IndexCollection(b);

        var present = _search.GetIndexedCollectionIds([a.Id, b.Id, notIndexed.Id]);

        Assert.Equal(new HashSet<RetroCollectionId>
        {
            a.Id,
            b.Id
        }, present);
    }

    [Fact]
    public void GetIndexedCollectionIds_ExcludesRemoved()
    {
        var a = Collection("A", "t");
        var b = Collection("B", "t");
        _search.IndexCollection(a);
        _search.IndexCollection(b);

        _search.RemoveCollections([b.Id]);

        Assert.Equal(new HashSet<RetroCollectionId>
        {
            a.Id
        }, _search.GetIndexedCollectionIds([a.Id, b.Id]));
    }

    [Fact]
    public void GetIndexedCollectionIds_SurvivesReopen()
    {
        var a = Collection("A", "t");
        _search.IndexCollection(a);
        _search.Dispose();

        using var reopened = new RetroSearchService(_indexRoot);

        Assert.Equal(new HashSet<RetroCollectionId>
        {
            a.Id
        }, reopened.GetIndexedCollectionIds([a.Id]));
    }
}