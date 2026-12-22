// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Text.Json;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Export;
using AudioTransformation.Plugin.Workflow;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace AudioTransformation.Plugin.Tests;

// The export submitter (docs/workflow-engine-plan.md §12.6). What matters here is the workflow it builds:
// which node, what the destination paths are, and that "keep original format" takes the copy path. Real
// files on disk, because ExportableTracks asks the filesystem whether a track has anything to export.
public sealed class CollectionExportServiceTests : IDisposable
{
    private static readonly EncodingProfileItem FlacProfile =
        new()
        {
            Id = Guid.NewGuid(),
            Name = "FLAC",
            Format = EncodingFormat.Flac
        };

    private readonly IWorkflowEngine _engine = Substitute.For<IWorkflowEngine>();
    private readonly string _library;
    private readonly IMediaPoolService _pools = Substitute.For<IMediaPoolService>();
    private readonly IEncodingProfileService _profiles = Substitute.For<IEncodingProfileService>();
    private readonly ICollectionExportService _service;

    public CollectionExportServiceTests()
    {
        _library = Path.Combine(Path.GetTempPath(), $"aurena-export-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_library);

        _profiles.FindAsync(FlacProfile.Id).Returns(FlacProfile);
        _profiles.FileExtensionFor(FlacProfile).Returns("flac");
        _pools.ResolvePath(Arg.Any<ITrack>()).Returns(call =>
        {
            var track = call.Arg<ITrack>();
            return track is IFileTrack ? Path.Combine(_library, track.FilePath) : track.FilePath;
        });

        _service = CreateService();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_library, true);
        }
        catch (Exception)
        {
            // Fixture cleanup must not fail the run it was only supporting.
        }
    }

    [Fact]
    public async Task Exporting_SubmitsASingleEncodeNode_CarryingTheChosenProfile()
    {
        var collection = CollectionOf("Rumours", "Dreams", "The Chain");

        await _service.ExportAsync(collection, Options(FlacProfile.Id));

        var node = WorkNode();
        Assert.Equal(EncodeNode.LogicalName, node.LogicalName);
        Assert.Equal(FlacProfile.Id, Assert.IsType<EncodeNodeParameters>(node.Parameters).ProfileId);
    }

    // The sources are the user's library, so the encode node must never be told to reclaim them.
    [Fact]
    public async Task Exporting_NeverAsksTheEncodeNodeToDeleteTheSources()
    {
        var collection = CollectionOf("Rumours", "Dreams");

        await _service.ExportAsync(collection, Options(FlacProfile.Id));

        var parameters = Assert.IsType<EncodeNodeParameters>(WorkNode().Parameters);
        Assert.False(parameters.DeleteSourcesAfterEncode);
    }

    // "Keep original format" is a copy, not a transcode — a different node entirely.
    [Fact]
    public async Task KeepingTheOriginalFormat_SubmitsACopyNodeWithTheMappingsInItsPayload()
    {
        var collection = CollectionOf("Rumours", "Dreams", "The Chain");

        await _service.ExportAsync(collection, Options(profileId: null));

        var node = WorkNode();
        Assert.Equal(FileCopyNodeParameters.NodeName, node.LogicalName);

        var parameters = Assert.IsType<FileCopyNodeParameters>(node.Parameters);
        Assert.Equal(ExplicitFileMappingPayload.DescriptorKey, parameters.DescriptorKey);

        // Always streamed: an export destination is commonly a USB disk or a network share.
        Assert.Equal(0, parameters.ResumableCopyThreshold);

        var payload = JsonSerializer.Deserialize<ExplicitFileMappingPayload>(parameters.PayloadJson);
        Assert.NotNull(payload);
        Assert.Equal(2, payload.Files.Length);
    }

    [Fact]
    public async Task KeepingTheOriginalFormat_KeepsEachSourcesOwnExtension()
    {
        var collection = CollectionOf("Rumours", "Dreams");

        await _service.ExportAsync(collection, Options(profileId: null));

        var payload = JsonSerializer.Deserialize<ExplicitFileMappingPayload>(
            ((FileCopyNodeParameters)WorkNode().Parameters).PayloadJson);

        Assert.Equal(".mp3", Path.GetExtension(payload!.Files[0].DestinationPath));
    }

    // The dialog promises its file list is exactly what will be written; these hold it to that.
    [Fact]
    public async Task TheDialogsPreviewNames_AreTheFilesTheEncodeWrites()
    {
        var collection = CollectionOf("Rumours", "Go Your Own Way", "Don't Stop", "Songbird");
        var preview = PreviewFor(collection, keepOriginalFormat: false);

        await _service.ExportAsync(collection, Options(FlacProfile.Id));

        var written = Assert.IsType<EncodeNodeParameters>(WorkNode().Parameters).Files
            .Select(f => Path.GetFileName(f.DestinationPath));
        Assert.Equal(preview, written);
    }

    [Fact]
    public async Task TheDialogsPreviewNames_AreTheFilesTheCopyWrites()
    {
        var collection = CollectionOf("Rumours", "Go Your Own Way", "Don't Stop", "Songbird");
        var preview = PreviewFor(collection, keepOriginalFormat: true);

        await _service.ExportAsync(collection, Options(profileId: null));

        var payload = JsonSerializer.Deserialize<ExplicitFileMappingPayload>(
            ((FileCopyNodeParameters)WorkNode().Parameters).PayloadJson);
        Assert.Equal(preview, payload!.Files.Select(f => Path.GetFileName(f.DestinationPath)));
    }

    [Fact]
    public async Task Exporting_NamesFilesFromTheDatabaseEntry_NumberedByPositionInTheCollection()
    {
        var collection = CollectionOf("Rumours", "Dreams", "The Chain");

        await _service.ExportAsync(collection, Options(FlacProfile.Id));

        var files = ((EncodeNodeParameters)WorkNode().Parameters).Files;
        Assert.Equal("01 - Dreams.flac", Path.GetFileName(files[0].DestinationPath));
        Assert.Equal("02 - The Chain.flac", Path.GetFileName(files[1].DestinationPath));
    }

    // A name straight from the database can hold anything a filesystem refuses.
    [Fact]
    public async Task Exporting_SanitisesBothTheTrackNameAndTheSubfolder()
    {
        var collection = CollectionOf("AC/DC: Live", "Hells Bells: Pt. 1");

        await _service.ExportAsync(collection, Options(FlacProfile.Id));

        var destination = ((EncodeNodeParameters)WorkNode().Parameters).Files[0].DestinationPath;
        Assert.Equal("01 - Hells Bells_ Pt. 1.flac", Path.GetFileName(destination));
        Assert.Equal("AC_DC_ Live", Path.GetFileName(Path.GetDirectoryName(destination)));
    }

    [Fact]
    public async Task WithoutTheSubfolderOption_FilesLandDirectlyInTheChosenFolder()
    {
        var collection = CollectionOf("Rumours", "Dreams");

        await _service.ExportAsync(
            collection, new ExportCollectionOptions("/dest", FlacProfile.Id, false));

        var destination = ((EncodeNodeParameters)WorkNode().Parameters).Files[0].DestinationPath;
        Assert.Equal(Path.Combine("/dest", "01 - Dreams.flac"), destination);
    }

    // A podcast episode that was never downloaded has no file. Exporting it would fault the workflow on a
    // source that does not exist, so it is filtered out — and the numbering closes up behind it.
    [Fact]
    public async Task TracksWithNoFileOnDisk_AreLeftOut()
    {
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "Mixed",
            OrderedTracks =
            [
                TrackWithFile("Downloaded"),
                TrackWithoutFile("Not downloaded"),
                TrackWithFile("Also downloaded")
            ]
        };

        await _service.ExportAsync(collection, Options(FlacProfile.Id));

        var files = ((EncodeNodeParameters)WorkNode().Parameters).Files;
        Assert.Equal(2, files.Length);
        Assert.Equal("01 - Downloaded.flac", Path.GetFileName(files[0].DestinationPath));
        Assert.Equal("02 - Also downloaded.flac", Path.GetFileName(files[1].DestinationPath));
    }

    [Fact]
    public async Task ExportableTracks_CountsOnlyTheOnesWithAFile()
    {
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "Mixed",
            OrderedTracks = [TrackWithFile("Here"), TrackWithoutFile("Missing")]
        };

        Assert.Single(_service.ExportableTracks(collection));
    }

    [Fact]
    public void ASelection_NarrowsTheExport_ToJustThoseTracks()
    {
        var first = TrackWithFile("First");
        var second = TrackWithFile("Second");
        var third = TrackWithFile("Third");
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "Picked",
            OrderedTracks = [first, second, third]
        };

        var exportable = _service.ExportableTracks(collection, [first.Id, third.Id]);

        Assert.Equal(["First", "Third"], exportable.Select(t => t.Name));
    }

    [Fact]
    public void ASelection_IsReturnedInCollectionOrder_NotTheOrderItWasClickedIn()
    {
        // A ctrl-click selection arrives in click order, and a contributor names its scratch files by
        // position — retro's "000.wav" — so a reordered subset would pair the wrong tune with the wrong file.
        var first = TrackWithFile("First");
        var second = TrackWithFile("Second");
        var third = TrackWithFile("Third");
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "Picked",
            OrderedTracks = [first, second, third]
        };

        var exportable = _service.ExportableTracks(collection, [third.Id, first.Id]);

        Assert.Equal(["First", "Third"], exportable.Select(t => t.Name));
    }

    [Fact]
    public void AnEmptySelection_MeansTheWholeCollection()
    {
        // The property the whole feature rests on: every existing caller passes nothing and must keep
        // exporting everything.
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "All",
            OrderedTracks = [TrackWithFile("First"), TrackWithFile("Second")]
        };

        Assert.Equal(2, _service.ExportableTracks(collection, []).Count);
        Assert.Equal(2, _service.ExportableTracks(collection).Count);
    }

    // A playlist can mix ordinary files with a retro tune. The tune is exportable — its owner produces it —
    // even though no contributor claims the collection as a whole (docs §12.7). Both come back.
    [Fact]
    public void AProduceOnlyTrackInAnUnclaimedCollection_IsStillExportable()
    {
        var ordinary = TrackWithFile("Dreams");
        var tune = TrackWithFile("SID Tune");
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "My Mix",
            OrderedTracks = [ordinary, tune]
        };

        var service = CreateServiceWith(new ProduceOnlyContributor(tune.Id));

        Assert.Equal(["Dreams", "SID Tune"], service.ExportableTracks(collection).Select(t => t.Name));
    }

    // The heterogeneous case: a playlist with one ordinary file and one produced tune. The produced track gets
    // its owner's producer node and is encoded from the scratch it makes; the ordinary track passes straight
    // through as its own file. Sources stay in collection order (positional), so each output pairs correctly.
    [Fact]
    public async Task AMixedCollection_ProducesOnlyItsProducedTracks_AndPassesTheRestThrough()
    {
        var ordinary = TrackWithFile("Dreams");
        var tune = TrackWithFile("SID Tune");
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "My Mix",
            OrderedTracks = [ordinary, tune]
        };

        var service = CreateServiceWith(new ProduceOnlyContributor(tune.Id));

        await service.ExportAsync(collection, Options(FlacProfile.Id));

        var nodes = Captured().Nodes;
        Assert.Equal(
            new[]
            {
                VerifySourcesNodeParameters.NodeName,
                ProduceOnlyContributor.ProducerNode,
                EncodeNode.LogicalName
            },
            nodes.Select(n => n.LogicalName).ToArray());

        var files = ((EncodeNodeParameters)nodes[2].Parameters).Files;
        Assert.EndsWith(".mp3", files[0].SourcePath); // ordinary track: its own library file
        Assert.EndsWith(".wav", files[1].SourcePath); // produced tune: the producer's scratch
    }

    // A mixed collection cannot keep original format — the produced tune has no copyable file — so the dialog's
    // copy option is suppressed for the whole export, exactly as it is for a wholly retro collection.
    [Fact]
    public void PolicyFor_AMixedCollection_ForbidsKeepOriginal()
    {
        var ordinary = TrackWithFile("Dreams");
        var tune = TrackWithFile("SID Tune");
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "My Mix",
            OrderedTracks = [ordinary, tune]
        };

        var service = CreateServiceWith(new ProduceOnlyContributor(tune.Id));

        Assert.False(service.PolicyFor(collection, service.ExportableTracks(collection)).AllowsKeepOriginalFormat);
    }

    [Fact]
    public void ASelectedTrackWithNoFile_IsStillExcluded()
    {
        // Selection narrows; it does not override the "has a file" gate, or an export would be submitted
        // for a track with nothing behind it.
        var present = TrackWithFile("Here");
        var missing = TrackWithoutFile("Missing");
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "Mixed",
            OrderedTracks = [present, missing]
        };

        Assert.Equal(["Here"], _service.ExportableTracks(collection, [present.Id, missing.Id])
            .Select(t => t.Name));
    }

    // Exclusive on collection + destination, so the same export cannot run twice at once while a different
    // destination overlaps freely.
    [Fact]
    public async Task Exporting_IsExclusiveOnTheCollectionAndDestination()
    {
        var collection = CollectionOf("Rumours", "Dreams");

        await _service.ExportAsync(collection, Options(FlacProfile.Id));

        var definition = Captured();
        Assert.Equal($"collection-export:{collection.CollectionId}:/dest", definition.ExclusiveKey?.Value);
        Assert.Equal("Export — Rumours", definition.Kind);
    }

    [Fact]
    public async Task ExportingSomethingWithNoFiles_IsRefusedRatherThanSubmittingAnEmptyWorkflow()
    {
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "Nothing here",
            OrderedTracks = [TrackWithoutFile("Missing")]
        };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.ExportAsync(collection, Options(FlacProfile.Id)));

        await _engine.DidNotReceive().SubmitAsync(Arg.Any<WorkflowDefinition>(), Arg.Any<CancellationToken>());
    }

    // A profile deleted between opening the dialog and pressing Export must not silently become a copy.
    [Fact]
    public async Task AProfileThatNoLongerExists_IsRefused()
    {
        var collection = CollectionOf("Rumours", "Dreams");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.ExportAsync(collection, Options(Guid.NewGuid())));
    }


    // Album tracks store a POOL-RELATIVE FilePath — every other consumer resolves it against the pool root
    // (AlbumSaveCoordinator, FixDurationsAction, AlbumFolderSyncService). Reading it raw finds no file, so an
    // album export silently had nothing to export. IMediaPoolService.ResolvePath is the canonical resolver and
    // handles non-pooled tracks by passing them straight through.
    [Fact]
    public void PoolRelativeTracks_AreCounted_ByResolvingAgainstTheirPool()
    {
        var collection = PooledCollectionOf("Rumours", "Dreams", "The Chain");

        Assert.Equal(2, _service.ExportableTracks(collection).Count);
    }

    [Fact]
    public async Task PoolRelativeTracks_AreExportedFromTheirResolvedAbsolutePath()
    {
        var collection = PooledCollectionOf("Rumours", "Dreams");

        await _service.ExportAsync(collection, Options(FlacProfile.Id));

        var files = ((EncodeNodeParameters)WorkNode().Parameters).Files;
        Assert.All(files, f => Assert.True(
            Path.IsPathRooted(f.SourcePath), $"source '{f.SourcePath}' was not resolved to an absolute path"));
        Assert.All(files, f => Assert.True(
            File.Exists(f.SourcePath), $"source '{f.SourcePath}' does not exist"));
    }


    // Source runs first so a library that moved between submit and run stops the export cleanly, instead of
    // failing partway through the encode with some of the output already written.
    [Fact]
    public async Task Exporting_VerifiesTheSourcesBeforeDoingAnyWork()
    {
        var collection = CollectionOf("Rumours", "Dreams", "The Chain");

        await _service.ExportAsync(collection, Options(FlacProfile.Id));

        var nodes = Captured().Nodes;
        Assert.Equal(2, nodes.Length);
        Assert.Equal(VerifySourcesNodeParameters.NodeName, nodes[0].LogicalName);
        Assert.Equal(EncodeNode.LogicalName, nodes[1].LogicalName);
    }

    // It has to check the same paths the work node will read, or it is verifying nothing that matters.
    [Fact]
    public async Task TheSourceStep_ChecksExactlyTheFilesTheWorkNodeWillRead()
    {
        var collection = CollectionOf("Rumours", "Dreams", "The Chain");

        await _service.ExportAsync(collection, Options(FlacProfile.Id));

        var verified = ((VerifySourcesNodeParameters)Captured().Nodes[0].Parameters).Paths;
        var encoded = ((EncodeNodeParameters)WorkNode().Parameters).Files.Select(f => f.SourcePath);

        Assert.Equal(encoded, verified);
    }

    // The copy path gets the same protection — its sources are the user's library too.
    [Fact]
    public async Task TheCopyPath_IsAlsoPrecededByTheSourceStep()
    {
        var collection = CollectionOf("Rumours", "Dreams");

        await _service.ExportAsync(collection, Options(profileId: null));

        var nodes = Captured().Nodes;
        Assert.Equal(VerifySourcesNodeParameters.NodeName, nodes[0].LogicalName);
        Assert.Equal(FileCopyNodeParameters.NodeName, nodes[1].LogicalName);
    }

    // A produced collection (retro) inserts its producer node between verify and encode, and the encode is told
    // to reclaim the sources — they are scratch the producer just made, not the user's library.
    [Fact]
    public async Task AProducingCollection_RunsItsProducerBetweenVerifyAndEncode_AndReclaimsTheScratch()
    {
        var service = CreateServiceWith(new StubContributor());
        var collection = CollectionOf("Chiptunes", "Tune A", "Tune B");

        await service.ExportAsync(collection, Options(FlacProfile.Id));

        var nodes = Captured().Nodes;
        Assert.Equal(
            new[]
            {
                VerifySourcesNodeParameters.NodeName,
                StubContributor.ProducerNode,
                EncodeNode.LogicalName
            },
            nodes.Select(n => n.LogicalName).ToArray());
        Assert.True(((EncodeNodeParameters)nodes[2].Parameters).DeleteSourcesAfterEncode);
    }

    // The encode reads exactly what the producer promised to make — the scratch WAVs, not the tracks' own
    // (undecodable) files.
    [Fact]
    public async Task AProducingCollection_EncodesTheProducersScratch()
    {
        var service = CreateServiceWith(new StubContributor());
        var collection = CollectionOf("Chiptunes", "Tune A", "Tune B");

        await service.ExportAsync(collection, Options(FlacProfile.Id));

        var sources = ((EncodeNodeParameters)Captured().Nodes[2].Parameters).Files.Select(f => f.SourcePath);
        Assert.All(sources, s => Assert.Equal(".wav", Path.GetExtension(s)));
    }

    // verify-sources still checks the ORIGINAL files, which do exist at submit — not the scratch, which does
    // not exist yet. What is worth verifying is that the library has not moved since the dialog opened.
    [Fact]
    public async Task AProducingCollection_VerifiesTheOriginalSources_NotTheScratch()
    {
        var service = CreateServiceWith(new StubContributor());
        var collection = CollectionOf("Chiptunes", "Tune A");

        await service.ExportAsync(collection, Options(FlacProfile.Id));

        var verified = ((VerifySourcesNodeParameters)Captured().Nodes[0].Parameters).Paths;
        Assert.All(verified, p => Assert.NotEqual(".wav", Path.GetExtension(p)));
    }

    // A produced collection cannot be copied as-is (a copy cannot express a subsong), and its owner may refuse
    // the export outright (an unknown tune length). The dialog needs both, so the service surfaces both.
    [Fact]
    public void PolicyFor_AProducingCollection_ForbidsKeepOriginal_AndSurfacesTheBlock()
    {
        var service = CreateServiceWith(new StubContributor
        {
            Block = "2 tunes have no known length."
        });
        var collection = CollectionOf("Chiptunes", "Tune A");

        var policy = service.PolicyFor(collection, service.ExportableTracks(collection));

        Assert.False(policy.AllowsKeepOriginalFormat);
        Assert.Equal("2 tunes have no known length.", policy.BlockingReason);
    }

    [Fact]
    public void PolicyFor_AnOrdinaryCollection_AllowsKeepOriginal_AndHasNoBlock()
    {
        var collection = CollectionOf("Rumours", "Dreams");

        var policy = _service.PolicyFor(collection, _service.ExportableTracks(collection));

        Assert.True(policy.AllowsKeepOriginalFormat);
        Assert.Null(policy.BlockingReason);
    }

    // The playlist manifest goes last, after the copy/encode node has put the audio in place — a player opening
    // the folder then finds a playlist whose relative paths already resolve.
    [Fact]
    public async Task WithThePlaylistOption_AWritePlaylistNodeIsAppendedLast()
    {
        var collection = CollectionOf("Rumours", "Dreams", "The Chain");

        await _service.ExportAsync(collection, OptionsWithPlaylist(FlacProfile.Id));

        Assert.Equal(WritePlaylistFileNode.LogicalName, Captured().Nodes[^1].LogicalName);
    }

    // Beside the files (same folder, so relative paths are bare file names), named after the collection, and
    // listing exactly the destinations the encode node writes.
    [Fact]
    public async Task ThePlaylist_LandsBesideTheFiles_AndListsThemByRelativeName()
    {
        var collection = CollectionOf("Rumours", "Dreams", "The Chain");

        await _service.ExportAsync(collection, OptionsWithPlaylist(FlacProfile.Id));

        var parameters = Assert.IsType<WritePlaylistFileNodeParameters>(Captured().Nodes[^1].Parameters);
        Assert.Equal(Path.Combine("/dest", "Rumours", "Rumours.m3u8"), parameters.PlaylistFilePath);
        Assert.Equal(
            new[]
            {
                "01 - Dreams.flac",
                "02 - The Chain.flac"
            },
            parameters.Entries.Select(e => e.RelativePath).ToArray());
        Assert.All(parameters.Entries, e => Assert.Equal(180, e.DurationSeconds));
    }

    [Fact]
    public async Task ThePlaylistTitle_IsArtistDashTrack_WhenTheTrackKnowsItsArtist()
    {
        var collection = new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = "Mix",
            OrderedTracks = [DescribedTrackWithFile("Dreams", "Fleetwood Mac")]
        };

        await _service.ExportAsync(collection, OptionsWithPlaylist(FlacProfile.Id));

        var entries = ((WritePlaylistFileNodeParameters)Captured().Nodes[^1].Parameters).Entries;
        Assert.Equal("Fleetwood Mac - Dreams", entries[0].Title);
    }

    [Fact]
    public async Task ThePlaylistTitle_IsJustTheTrack_WhenNoArtistIsKnown()
    {
        var collection = CollectionOf("Mix", "Dreams");

        await _service.ExportAsync(collection, OptionsWithPlaylist(FlacProfile.Id));

        var entries = ((WritePlaylistFileNodeParameters)Captured().Nodes[^1].Parameters).Entries;
        Assert.Equal("Dreams", entries[0].Title);
    }

    // The default (existing callers, and an unticked box) adds nothing — export behaves exactly as before.
    [Fact]
    public async Task WithoutThePlaylistOption_NoWritePlaylistNodeIsAdded()
    {
        var collection = CollectionOf("Rumours", "Dreams");

        await _service.ExportAsync(collection, Options(FlacProfile.Id));

        Assert.DoesNotContain(Captured().Nodes, n => n.LogicalName == WritePlaylistFileNode.LogicalName);
    }

    // The zip bundles the lot, so it goes dead last — after the media and after the playlist it also archives.
    [Fact]
    public async Task WithTheBundleOption_AZipNodeIsAppendedLast()
    {
        var collection = CollectionOf("Rumours", "Dreams", "The Chain");

        await _service.ExportAsync(collection, OptionsWithPlaylistAndZip(FlacProfile.Id));

        var nodes = Captured().Nodes;
        Assert.Equal(ZipBundleNode.LogicalName, nodes[^1].LogicalName);
        Assert.Equal(WritePlaylistFileNode.LogicalName, nodes[^2].LogicalName);
    }

    // The zip lands beside the loose output (in the destination root, not inside the collection's own subfolder),
    // and bundles exactly the exported media plus the playlist, each rooted under a collection-named folder.
    [Fact]
    public async Task TheZip_LandsInTheDestinationRoot_AndBundlesTheMediaAndPlaylist()
    {
        var collection = CollectionOf("Rumours", "Dreams", "The Chain");

        await _service.ExportAsync(collection, OptionsWithPlaylistAndZip(FlacProfile.Id));

        var parameters = Assert.IsType<ZipBundleNodeParameters>(Captured().Nodes[^1].Parameters);
        Assert.Equal(Path.Combine("/dest", "Rumours.zip"), parameters.ZipFilePath);
        Assert.Equal(
            new[]
            {
                "Rumours/01 - Dreams.flac",
                "Rumours/02 - The Chain.flac",
                "Rumours/Rumours.m3u8"
            },
            parameters.Entries.Select(e => e.EntryName).ToArray());
    }

    // Without the playlist, the bundle is just the media — no phantom .m3u8 entry.
    [Fact]
    public async Task TheZip_OmitsThePlaylist_WhenNoneWasWritten()
    {
        var collection = CollectionOf("Rumours", "Dreams");

        await _service.ExportAsync(
            collection, new ExportCollectionOptions("/dest", FlacProfile.Id, true, false, true));

        var parameters = Assert.IsType<ZipBundleNodeParameters>(Captured().Nodes[^1].Parameters);
        Assert.DoesNotContain(parameters.Entries, e => e.EntryName.EndsWith(".m3u8"));
        Assert.Equal(["Rumours/01 - Dreams.flac"], parameters.Entries.Select(e => e.EntryName).ToArray());
    }

    [Fact]
    public async Task WithoutTheBundleOption_NoZipNodeIsAdded()
    {
        var collection = CollectionOf("Rumours", "Dreams");

        await _service.ExportAsync(collection, OptionsWithPlaylist(FlacProfile.Id));

        Assert.DoesNotContain(Captured().Nodes, n => n.LogicalName == ZipBundleNode.LogicalName);
    }

    private ICollectionExportService CreateService()
    {
        // The implementation is internal to Aurena.UI; InternalsVisibleTo makes it reachable without
        // widening its visibility. Resolved through the registration extension for the same reason.
        var services = new ServiceCollection();
        services.AddSingleton(_engine);
        services.AddSingleton(_profiles);
        services.AddSingleton(_pools);
        services.AddCollectionExport();
        return services.BuildServiceProvider().GetRequiredService<ICollectionExportService>();
    }

    private ICollectionExportService CreateServiceWith(ICollectionExportContributor contributor)
    {
        var services = new ServiceCollection();
        services.AddSingleton(_engine);
        services.AddSingleton(_profiles);
        services.AddSingleton(_pools);
        services.AddSingleton(contributor);
        services.AddCollectionExport();
        return services.BuildServiceProvider().GetRequiredService<ICollectionExportService>();
    }

    // The node that does the work — Source always leads the chain now.
    private WorkflowNodeDefinition WorkNode() => Captured().Nodes[1];

    private WorkflowDefinition Captured() =>
        (WorkflowDefinition)_engine.ReceivedCalls()
            .Single(c => c.GetMethodInfo().Name == nameof(IWorkflowEngine.SubmitAsync))
            .GetArguments()[0]!;

    private IReadOnlyList<string> PreviewFor(TrackCollection collection, bool keepOriginalFormat)
    {
        using var dialog = new ExportCollectionDialogViewModel(
            collection.Name, _service.ExportableTracks(collection), collection.OrderedTracks.Count, [FlacProfile],
            _profiles.FileExtensionFor)
        {
            KeepOriginalFormat = keepOriginalFormat
        };
        return dialog.PreviewFileNames;
    }

    private static ExportCollectionOptions Options(Guid? profileId) =>
        new("/dest", profileId, true);

    private static ExportCollectionOptions OptionsWithPlaylist(Guid? profileId) =>
        new("/dest", profileId, true, true);

    private static ExportCollectionOptions OptionsWithPlaylistAndZip(Guid? profileId) =>
        new("/dest", profileId, true, true, true);

    private TrackCollection CollectionOf(string name, params string[] trackNames) =>
        new()
        {
            CollectionId = Guid.NewGuid(),
            Name = name,
            OrderedTracks = [.. trackNames.Select(TrackWithFile)]
        };

    private ITrack TrackWithFile(string name)
    {
        var path = Path.Combine(_library, $"{Guid.NewGuid():N}.mp3");
        File.WriteAllText(path, "audio");
        return new FakeTrack(name, path);
    }

    private static ITrack TrackWithoutFile(string name) =>
        new FakeTrack(name, Path.Combine(Path.GetTempPath(), $"aurena-absent-{Guid.NewGuid():N}.mp3"));

    // A track that hydrates its artist, as a source does when it resolves a playlist row — the playlist's
    // #EXTINF title reads "Artist - Track" for it.
    private ITrack DescribedTrackWithFile(string name, string artist)
    {
        var path = Path.Combine(_library, $"{Guid.NewGuid():N}.mp3");
        File.WriteAllText(path, "audio");
        return new FakeDescribedTrack(name, path, artist);
    }


    // A track as an album stores one: FilePath relative to its media pool's root.
    private TrackCollection PooledCollectionOf(string name, params string[] trackNames)
    {
        var tracks = new List<ITrack>();
        foreach (var trackName in trackNames)
        {
            var relative = $"{Guid.NewGuid():N}.mp3";
            File.WriteAllText(Path.Combine(_library, relative), "audio");
            tracks.Add(new FakePooledTrack(trackName, relative));
        }

        return new TrackCollection
        {
            CollectionId = Guid.NewGuid(),
            Name = name,
            OrderedTracks = tracks
        };
    }

    // Stands in for a producing plugin (retro): it claims every collection, renders each track to a scratch
    // WAV the encode then reads, and can refuse the export with a blocking reason.
    private sealed class StubContributor : ICollectionExportContributor
    {
        public const string ProducerNode = "fake-produce";

        public string? Block { get; init; }

        public bool CanContribute(TrackCollection collection) => true;

        // It produces every track — and claims the collection, so the export renders them all. This also
        // guards the "keep when claimed" direction: were the produce-only exclusion to fire on a claimed
        // collection, this would drop every track and the producing tests below would fail.
        public bool Produces(ITrack track) => true;

        public string? DescribeExportBlock(IReadOnlyList<ITrack> tracks) => Block;

        public CollectionExportContribution Prepare(IReadOnlyList<ITrack> tracks, string scratchDirectory)
        {
            var wavs = tracks
                .Select((_, i) => Path.Combine(scratchDirectory, $"{i:D3}.wav"))
                .ToImmutableArray();

            return new CollectionExportContribution(
                [new WorkflowNodeDefinition(ProducerNode, new StubParameters())], wavs);
        }
    }

    private sealed record StubParameters : IWorkflowNodeParameters;

    // Stands in for retro when its tunes have strayed into another plugin's collection: it claims no
    // collection kind, but names specific tracks it must produce. It is handed only the subset it produces,
    // and renders each to a scratch WAV the encode then reads — the ordinary tracks around them pass through.
    private sealed class ProduceOnlyContributor(params TrackId[] produces) : ICollectionExportContributor
    {
        public const string ProducerNode = "fake-produce-subset";

        private readonly HashSet<TrackId> _produces = [.. produces];

        public bool CanContribute(TrackCollection collection) => false;

        public bool Produces(ITrack track) => _produces.Contains(track.Id);

        public string? DescribeExportBlock(IReadOnlyList<ITrack> tracks) => null;

        public CollectionExportContribution Prepare(IReadOnlyList<ITrack> tracks, string scratchDirectory)
        {
            var wavs = tracks
                .Select((_, i) => Path.Combine(scratchDirectory, $"{i:D3}.wav"))
                .ToImmutableArray();

            return new CollectionExportContribution(
                [new WorkflowNodeDefinition(ProducerNode, new StubParameters())], wavs);
        }
    }

    private sealed record FakePooledTrack(string Name, string FilePath) : IFileTrack
    {
        public TrackId Id { get; } = TrackId.Generate();
        public SourceId SourceId => default;
        public MediaPoolId MediaPoolId { get; } = MediaPoolId.Generate();
        public int Index => 1;
        public int DiscNumber => 1;
        public TimeSpan Duration => TimeSpan.FromMinutes(3);
        public int SubsongIndex => 0;
    }

    private sealed record FakeTrack(string Name, string FilePath) : ITrack
    {
        public TrackId Id { get; } = TrackId.Generate();
        public SourceId SourceId => default;

        // Deliberately identical across tracks: export numbers by position in the collection, not by this,
        // because a playlist draws from many albums where track numbers collide.
        public int Index => 1;
        public int DiscNumber => 1;
        public TimeSpan Duration => TimeSpan.FromMinutes(3);
        public int SubsongIndex => 0;
    }

    private sealed record FakeDescribedTrack(string Name, string FilePath, string ArtistName) : IDescribedTrack
    {
        public TrackId Id { get; } = TrackId.Generate();
        public SourceId SourceId => default;
        public string AlbumName => "Album";
        public int Index => 1;
        public int DiscNumber => 1;
        public TimeSpan Duration => TimeSpan.FromMinutes(3);
        public int SubsongIndex => 0;
    }
}