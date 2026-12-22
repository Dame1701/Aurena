// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using AudioTransformation.Plugin.CdRipper;
using AudioTransformation.Plugin.Data.Models;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Workflow;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.Workflow.Abstractions;
using NSubstitute;

namespace AudioTransformation.Plugin.Tests;

// The submitter resolves every path once, up front — there is no blackboard, so whatever it computes here is
// what every downstream node acts on. These pin the one thing it cannot get wrong: two rips must never be
// pointed at the same folder. When the MusicBrainz lookup fails, every disc arrives titled "Unknown Album" by
// "Unknown Artist", so that collision stops being a rare same-name coincidence and becomes routine.
public sealed class CdRipSubmissionServiceTests : IDisposable
{
    private const string Device = "/dev/sr0";
    private readonly IWorkflowEngine _engine = Substitute.For<IWorkflowEngine>();
    private readonly RecordingIngestionContributor _ingestion = new();
    private readonly MediaPool _pool;
    private readonly EncodingProfileItem _profile = new()
    {
        Id = Guid.NewGuid(),
        Name = "FLAC"
    };
    private readonly string _root;
    private readonly CdRipSubmissionService _service;

    private readonly List<WorkflowDefinition> _submitted = [];

    public CdRipSubmissionServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"aurena-submit-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
        _pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Test",
            RootPath = _root
        };

        _engine.SubmitAsync(Arg.Any<WorkflowDefinition>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _submitted.Add(call.Arg<WorkflowDefinition>());
                return Task.FromResult(WorkflowId.Generate());
            });

        _service = new CdRipSubmissionService(_engine, _ingestion);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    // Two different discs, both unnamed because the lookup failed, must not be aimed at one folder. Without a
    // conflict check the second submission reuses "Unknown Artist/Unknown Album": album-db-store then finds the
    // first rip's row already claiming that location and returns early, and encode skips every destination as
    // "already produced" — so the second disc is silently never ripped and the workflow reports success.
    [Fact]
    public async Task SubmitRip_ForASecondUnnamedDisc_ClaimsADifferentDirectory()
    {
        await SubmitAsync(UnnamedDisc(trackCount: 2));

        // The first rip's folder now exists on disk, exactly as album-db-store would have created it.
        var firstDirectory = DirectoryOf(0);
        Directory.CreateDirectory(FileUtilities.ToAbsolutePath(_root, firstDirectory));
        File.WriteAllText(Path.Combine(FileUtilities.ToAbsolutePath(_root, firstDirectory), "01 - Track 01.flac"), "audio");

        await SubmitAsync(UnnamedDisc(trackCount: 2));

        var secondDirectory = DirectoryOf(1);
        Assert.NotEqual(firstDirectory, secondDirectory);
    }

    // The encode destinations are computed from the same directory, so they have to move with it — otherwise
    // the row is claimed in one folder while the audio lands in another.
    [Fact]
    public async Task SubmitRip_ForASecondUnnamedDisc_WritesAudioIntoTheDirectoryItClaimed()
    {
        await SubmitAsync(UnnamedDisc(trackCount: 2));

        var firstDirectory = DirectoryOf(0);
        Directory.CreateDirectory(FileUtilities.ToAbsolutePath(_root, firstDirectory));
        File.WriteAllText(Path.Combine(FileUtilities.ToAbsolutePath(_root, firstDirectory), "01 - Track 01.flac"), "audio");

        await SubmitAsync(UnnamedDisc(trackCount: 2));

        var claimed = FileUtilities.ToAbsolutePath(_root, DirectoryOf(1));
        var encode = Parameters<EncodeNodeParameters>(_submitted[1]);

        Assert.All(encode.Files, f => Assert.Equal(claimed, Path.GetDirectoryName(f.DestinationPath)));
    }

    // The conflict check must not disturb the ordinary case: a disc that resolved cleanly keeps its own name,
    // and re-submitting the same album into an untouched pool is not a conflict.
    [Fact]
    public async Task SubmitRip_ForANamedDisc_UsesTheAlbumsOwnDirectory()
    {
        await SubmitAsync(new Disc
        {
            Title = "Animals",
            Artist = "Pink Floyd",
            Year = 1977
        });

        // Stored relative paths use '/' on every OS, so a library database stays portable.
        Assert.Equal("Pink Floyd/Animals", DirectoryOf(0));
    }

    private Task SubmitAsync(Disc disc) =>
        _service.SubmitRipAsync(disc, disc.Tracks, _pool, _profile, "flac", Device);

    private static Disc UnnamedDisc(int trackCount)
    {
        // Exactly what LinuxDiscService produces from the TOC alone when the MusicBrainz lookup throws.
        var disc = new Disc();
        for (var i = 1; i <= trackCount; i++)
        {
            disc.Tracks.Add(new DiscTrack
            {
                Number = i,
                Title = $"Track {i:D2}"
            });
        }

        return disc;
    }

    // The submitter resolves the directory and hands it to the album contributor in the ingestion request; the
    // album node parameters are that plugin's internal concern, so the directory is read where it crosses the
    // boundary. Requests are recorded in submission order, in lock-step with _submitted.
    private string DirectoryOf(int submissionIndex) => _ingestion.Requests[submissionIndex].DirectoryPath;

    private static T Parameters<T>(WorkflowDefinition definition) where T : IWorkflowNodeParameters =>
        definition.Nodes.Select(n => n.Parameters).OfType<T>().Single();

    // Stands in for Albums.Plugin's contributor: it records what the submitter asked to ingest and returns no
    // album nodes, since these tests are about what the submitter computes, not what the album half builds.
    private sealed class RecordingIngestionContributor : IAlbumIngestionContributor
    {
        public List<AlbumIngestionRequest> Requests { get; } = [];

        public AlbumIngestionNodes Prepare(AlbumIngestionRequest request)
        {
            Requests.Add(request);
            return new AlbumIngestionNodes(
                ImmutableArray<WorkflowNodeDefinition>.Empty, ImmutableArray<WorkflowNodeDefinition>.Empty);
        }
    }
}