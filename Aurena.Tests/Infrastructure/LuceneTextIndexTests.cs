// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Search;

namespace Aurena.Tests.Infrastructure;

// LuceneTextIndex is the generic Lucene primitive both album and retro search are built on. These run
// against a real Lucene FSDirectory in a temp folder and cover the three behaviours callers depend on:
// prefix+fuzzy multi-field search, delete-by-id, and the resumable GetIndexedIds id-diff.
public sealed class LuceneTextIndexTests : IDisposable
{
    private const string IdField = "Id";

    private readonly LuceneTextIndex _index;

    private readonly string _indexRoot =
        Path.Combine(Path.GetTempPath(), $"AurenaLuceneTest_{Guid.NewGuid():N}");

    public LuceneTextIndexTests()
    {
        _index = new LuceneTextIndex(_indexRoot, "items");
    }

    public void Dispose()
    {
        _index.Dispose();
        if (Directory.Exists(_indexRoot))
        {
            Directory.Delete(_indexRoot, true);
        }
    }

    private void Upsert(string id, string name)
    {
        _index.Upsert(IdField, id, [new LuceneField("Name", name, true)]);
        _index.Commit();
    }

    private List<string> SearchIds(string terms)
    {
        return _index.Search(terms, ["Name"]).Select(doc => doc[IdField]).ToList();
    }

    // ── Search ───────────────────────────────────────────────────────────────────

    [Fact]
    public void Search_FindsByExactName_AndReturnsStoredFields()
    {
        Upsert("1", "Rumours");

        var hit = Assert.Single(_index.Search("Rumours", ["Name"]));
        Assert.Equal("1", hit[IdField]);
        Assert.Equal("Rumours", hit["Name"]);
    }

    [Fact]
    public void Search_FindsByPrefix()
    {
        Upsert("1", "Nevermind");

        Assert.Contains("1", SearchIds("Never"));
    }

    [Fact]
    public void Search_ToleratesSingleCharacterTypo()
    {
        Upsert("1", "Thriller");

        // "Thrillar" is edit-distance 1, within the fuzzy query's tolerance.
        Assert.Contains("1", SearchIds("Thrillar"));
    }

    [Fact]
    public void Search_IsCaseInsensitive()
    {
        Upsert("1", "Rumours");

        Assert.Contains("1", SearchIds("RUMOURS"));
    }

    [Fact]
    public void Search_MatchesAcrossMultipleFields()
    {
        _index.Upsert(IdField, "1",
        [
            new LuceneField("Name", "Some Record", true),
            new LuceneField("Artist", "Fleetwood Mac", true)
        ]);
        _index.Commit();

        Assert.Contains("1", _index.Search("Fleetwood", ["Name", "Artist"]).Select(d => d[IdField]));
    }

    [Fact]
    public void Search_NoMatch_ReturnsEmpty()
    {
        Upsert("1", "Rumours");

        Assert.Empty(SearchIds("Zzzqqq"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Search_BlankQuery_ReturnsEmpty(string query)
    {
        Upsert("1", "Rumours");

        Assert.Empty(_index.Search(query, ["Name"]));
    }

    [Fact]
    public void Search_RespectsMaxResults()
    {
        for (var i = 0; i < 10; i++)
        {
            _index.Upsert(IdField, i.ToString(), [new LuceneField("Name", "Common", true)]);
        }

        _index.Commit();

        Assert.Equal(3, _index.Search("Common", ["Name"], 3).Count);
    }

    [Fact]
    public void Upsert_SameId_UpdatesInPlace()
    {
        Upsert("1", "Old Name");
        Upsert("1", "Brand New Name");

        Assert.Contains("1", SearchIds("Brand"));
        Assert.Empty(SearchIds("Old"));
    }

    [Fact]
    public void Delete_RemovesFromResults()
    {
        Upsert("1", "Removable");

        _index.Delete(IdField, "1");
        _index.Commit();

        Assert.Empty(SearchIds("Removable"));
    }

    // ── Clear (force rebuild) ──────────────────────────────────────────────────────

    [Fact]
    public void Clear_RemovesEveryDocumentFromResults()
    {
        Upsert("1", "Rumours");
        Upsert("2", "Thriller");

        _index.Clear();

        Assert.Empty(SearchIds("Rumours"));
        Assert.Empty(SearchIds("Thriller"));
    }

    [Fact]
    public void Clear_MakesIndexedIdsAbsent_SoARebuildReindexesEverything()
    {
        Upsert("A", "Alpha");
        Upsert("B", "Beta");

        _index.Clear();

        // The resumable build skips ids it finds present; after a clear none are present, so every id is
        // re-indexed — the whole point of the force-rebuild button.
        Assert.Empty(_index.GetIndexedIds(IdField, ["A", "B"]));
    }

    [Fact]
    public void Clear_LeavesIndexUsable_ForSubsequentUpserts()
    {
        Upsert("1", "Rumours");
        _index.Clear();

        Upsert("2", "Reindexed");

        Assert.Equal("2", Assert.Single(SearchIds("Reindexed")));
    }

    // ── GetIndexedIds (resume) ─────────────────────────────────────────────────────

    [Fact]
    public void GetIndexedIds_EmptyIndex_ReturnsNonePresent()
    {
        Assert.Empty(_index.GetIndexedIds(IdField, ["1", "2"]));
    }

    [Fact]
    public void GetIndexedIds_ReturnsOnlyIndexedCandidates()
    {
        Upsert("A", "Alpha");
        Upsert("B", "Beta");

        var present = _index.GetIndexedIds(IdField, ["A", "B", "C"]);

        Assert.Equal(new HashSet<string>
        {
            "A",
            "B"
        }, present);
    }

    [Fact]
    public void GetIndexedIds_ReflectsIncrementalAdds_AsAResumeWould()
    {
        Upsert("A", "Alpha");
        Upsert("B", "Beta");
        Assert.Equal(new HashSet<string>
        {
            "A",
            "B"
        }, _index.GetIndexedIds(IdField, ["A", "B", "C", "D"]));

        Upsert("C", "Gamma");
        Upsert("D", "Delta");
        Assert.Equal(new HashSet<string>
            {
                "A",
                "B",
                "C",
                "D"
            },
            _index.GetIndexedIds(IdField, ["A", "B", "C", "D"]));
    }

    [Fact]
    public void GetIndexedIds_ExcludesDeleted()
    {
        Upsert("A", "Alpha");
        Upsert("B", "Beta");

        _index.Delete(IdField, "B");
        _index.Commit();

        Assert.Equal(new HashSet<string>
        {
            "A"
        }, _index.GetIndexedIds(IdField, ["A", "B"]));
    }

    [Fact]
    public void GetIndexedIds_SurvivesReopen()
    {
        Upsert("A", "Alpha");
        Upsert("B", "Beta");
        _index.Dispose();

        using var reopened = new LuceneTextIndex(_indexRoot, "items");

        Assert.Equal(new HashSet<string>
        {
            "A",
            "B"
        }, reopened.GetIndexedIds(IdField, ["A", "B"]));
    }
}