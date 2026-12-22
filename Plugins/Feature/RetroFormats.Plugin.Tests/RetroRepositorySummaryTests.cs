// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Platforms;
using Aurena.Core.TypedIds;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Registry;

namespace RetroFormats.Plugin.Tests;

// The grid summary carries the distinct machines a collection spans (for the artwork tiling) and the distinct
// chiptune formats it contains (for the grid's format filter). Both are read as an in-memory-grouped pre-pass;
// these exercise that against a real (in-memory) SQLite database so the queries are proven to translate, not
// just compile.
public sealed class RetroRepositorySummaryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<RetroContext> _options;

    public RetroRepositorySummaryTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<RetroContext>().UseSqlite(_connection).Options;

        using var context = new RetroContext(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Summary_carries_the_distinct_machines_a_collection_spans_in_enum_order()
    {
        var collection = RetroCollectionId.Generate();
        await SeedAsync(
            Collection(collection),
            // A mixed collection: two Amiga tracks and one C64 — the summary reports each machine once.
            Track("mix/song1.mod", collection, ComputerPlatform.Amiga),
            Track("mix/song2.mod", collection, ComputerPlatform.Amiga),
            Track("mix/tune.sid", collection, ComputerPlatform.C64));

        var summary = Assert.Single(await SummariesAsync());

        // Ordered by enum value: C64 (1) before Amiga (4). The explicit element type selects xUnit's
        // sequence comparison rather than ImmutableArray's reference equality.
        Assert.Equal<ComputerPlatform>([ComputerPlatform.C64, ComputerPlatform.Amiga], summary.Platforms);
    }

    [Fact]
    public async Task Summary_of_a_single_machine_collection_lists_only_that_machine()
    {
        var collection = RetroCollectionId.Generate();
        await SeedAsync(
            Collection(collection),
            Track("atari/a.sap", collection, ComputerPlatform.Atari800),
            Track("atari/b.sap", collection, ComputerPlatform.Atari800));

        var summary = Assert.Single(await SummariesAsync());

        Assert.Equal<ComputerPlatform>([ComputerPlatform.Atari800], summary.Platforms);
    }

    [Fact]
    public async Task Summary_by_ids_also_carries_the_machines()
    {
        var collection = RetroCollectionId.Generate();
        await SeedAsync(
            Collection(collection),
            Track("c/tune.sid", collection, ComputerPlatform.C64));

        await using var context = new RetroContext(_options);
        var summaries = await new RetroRepository(context)
            .GetCollectionSummariesByIdsAsync([collection]);

        Assert.Equal<ComputerPlatform>([ComputerPlatform.C64], Assert.Single(summaries).Platforms);
    }

    [Fact]
    public async Task Summary_carries_the_distinct_formats_a_collection_contains_in_label_order()
    {
        var collection = RetroCollectionId.Generate();
        await SeedAsync(
            Collection(collection),
            // Two SID files and one MOD — each format reported once, upper-cased, ordered by label.
            Track("mix/song1.mod", collection, ComputerPlatform.Amiga),
            Track("mix/a.sid", collection, ComputerPlatform.C64),
            Track("mix/b.sid", collection, ComputerPlatform.C64));

        var summary = Assert.Single(await SummariesAsync());

        // Explicit element type selects xUnit's sequence comparison over ImmutableArray's reference equality.
        Assert.Equal<string>(["MOD", "SID"], summary.Formats);
    }

    [Fact]
    public async Task Summary_reports_a_beeper_tune_as_its_own_format_distinct_from_ay()
    {
        // A .ay beeper tune and a .ay chip tune share the extension but read as different formats, so a filter
        // can pick beeper music out — the exact distinction the row badge and search hit make.
        var collection = RetroCollectionId.Generate();
        await SeedAsync(
            Collection(collection),
            Beeper("spectrum/ManicMiner.ay", collection, ComputerPlatform.ZxSpectrum),
            Track("cpc/Burnin.ay", collection, ComputerPlatform.AmstradCpc));

        var summary = Assert.Single(await SummariesAsync());

        Assert.Equal<string>(["AY", "BEEPER"], summary.Formats);
    }

    [Fact]
    public async Task Summary_by_ids_also_carries_the_formats()
    {
        var collection = RetroCollectionId.Generate();
        await SeedAsync(
            Collection(collection),
            Track("c/tune.sid", collection, ComputerPlatform.C64));

        await using var context = new RetroContext(_options);
        var summaries = await new RetroRepository(context)
            .GetCollectionSummariesByIdsAsync([collection]);

        Assert.Equal<string>(["SID"], Assert.Single(summaries).Formats);
    }

    [Fact]
    public async Task Restamp_fixes_platforms_that_a_format_gained_after_the_library_was_scanned()
    {
        // A SAP file scanned before ASAP mapped to the Atari 800 sits in the DB as Unknown; a genuinely
        // machine-less format (an unrecognised extension here) and an already-correct row must be left alone.
        var collection = RetroCollectionId.Generate();
        var stale = Track("atari/legacy.sap", collection, ComputerPlatform.Unknown);
        var genuinelyUnknown = Track("misc/whatever.xyz", collection, ComputerPlatform.Unknown);
        var alreadyCorrect = Track("c/tune.sid", collection, ComputerPlatform.C64);
        await SeedAsync(Collection(collection), stale, genuinelyUnknown, alreadyCorrect);

        var registry = new RetroAgentRegistry();
        int restamped;
        await using (var context = new RetroContext(_options))
        {
            restamped = await new RetroRepository(context)
                .RestampResolvablePlatformsAsync(registry.PlatformForExtension);
        }

        Assert.Equal(1, restamped);
        await using var verify = new RetroContext(_options);
        Assert.Equal(ComputerPlatform.Atari800, (await verify.Tracks.FindAsync(stale.Id))!.Platform);
        Assert.Equal(ComputerPlatform.Unknown, (await verify.Tracks.FindAsync(genuinelyUnknown.Id))!.Platform);
        Assert.Equal(ComputerPlatform.C64, (await verify.Tracks.FindAsync(alreadyCorrect.Id))!.Platform);
    }

    [Fact]
    public async Task Correcting_beeper_machines_moves_amstrad_beeper_rows_to_spectrum()
    {
        // A pure ZX Spectrum beeper tune (Manic Miner) mis-detected as Amstrad by older logic: the signature
        // skip never re-parses the untouched file, so the invariant "a beeper subsong is Spectrum, never CPC"
        // is applied to the stored row directly. An AY tune already correctly on the CPC is left alone.
        var collection = RetroCollectionId.Generate();
        var beeperOnAmstrad = Beeper("spectrum/ManicMiner.ay", collection, ComputerPlatform.AmstradCpc);
        var beeperOnSpectrum = Beeper("spectrum/Athena.ay", collection, ComputerPlatform.ZxSpectrum);
        var ayOnAmstrad = Track("cpc/Burnin.ay", collection, ComputerPlatform.AmstradCpc);
        await SeedAsync(Collection(collection), beeperOnAmstrad, beeperOnSpectrum, ayOnAmstrad);

        int corrected;
        await using (var context = new RetroContext(_options))
        {
            corrected = await new RetroRepository(context).CorrectBeeperMachinesAsync();
        }

        Assert.Equal(1, corrected);
        await using var verify = new RetroContext(_options);
        Assert.Equal(ComputerPlatform.ZxSpectrum, (await verify.Tracks.FindAsync(beeperOnAmstrad.Id))!.Platform);
        Assert.Equal(ComputerPlatform.ZxSpectrum, (await verify.Tracks.FindAsync(beeperOnSpectrum.Id))!.Platform);
        Assert.Equal(ComputerPlatform.AmstradCpc, (await verify.Tracks.FindAsync(ayOnAmstrad.Id))!.Platform);
    }

    private async Task<List<RetroCollectionSummary>> SummariesAsync()
    {
        await using var context = new RetroContext(_options);
        var repo = new RetroRepository(context);
        var list = new List<RetroCollectionSummary>();
        await foreach (var summary in repo.GetAllCollectionSummariesAsyncEnumerable(minDurationSeconds: 0))
        {
            list.Add(summary);
        }

        return list;
    }

    private static RetroCollection Collection(RetroCollectionId id)
        => new()
        {
            Id = id,
            Name = "Disk",
            DirectoryPath = "Disk"
        };

    private static RetroTrack Track(string filePath, RetroCollectionId collection, ComputerPlatform platform)
        => new(filePath)
        {
            CollectionId = collection,
            Platform = platform
        };

    private static RetroTrack Beeper(string filePath, RetroCollectionId collection, ComputerPlatform platform)
        => new(filePath)
        {
            CollectionId = collection,
            Platform = platform,
            IsBeeper = true
        };

    private async Task SeedAsync(RetroCollection collection, params RetroTrack[] tracks)
    {
        await using var context = new RetroContext(_options);
        context.Collections.Add(collection);
        context.Tracks.AddRange(tracks);
        await context.SaveChangesAsync();
    }
}