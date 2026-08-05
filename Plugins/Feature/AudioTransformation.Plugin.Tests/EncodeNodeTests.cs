// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Text.Json;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Workflow;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AudioTransformation.Plugin.Tests;

// EncodeNode transcodes a set of files to an encoding profile, one at a time, via the shared IAudioEncoder.
// These pin the orchestration (skip existing outputs, atomic publish, missing-profile fault) without touching
// real GStreamer — the encoder is substituted and "produces" its output file.
public sealed class EncodeNodeTests : IDisposable
{
    private readonly IAudioEncoder _encoder = Substitute.For<IAudioEncoder>();

    // Deliberately NOT under Path.GetTempPath() — this stands in for a media pool, and the whole point of the
    // guard is that a path outside temp is never deleted whatever the parameters say.
    private readonly string _libraryRoot =
        Path.Combine(AppContext.BaseDirectory, $"aurena-library-{Guid.NewGuid():N}");
    private readonly EncodingProfileItem _profile = new()
    {
        Id = Guid.NewGuid(),
        Name = "FLAC",
        Format = EncodingFormat.Flac
    };
    private readonly IEncodingProfileService _profiles = Substitute.For<IEncodingProfileService>();
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-encode-{Guid.NewGuid():N}");

    public EncodeNodeTests()
    {
        Directory.CreateDirectory(_root);
        _profiles.GetAllAsync().Returns(new List<EncodingProfileItem>
        {
            _profile
        });
        // The substituted encoder "produces" its output so the node's atomic rename succeeds.
        _encoder.When(e => e.EncodeAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<EncodingProfileItem>(),
                Arg.Any<IProgress<double>?>(), Arg.Any<CancellationToken>()))
            .Do(ci => File.WriteAllText(ci.ArgAt<string>(1), "encoded"));
    }

    public void Dispose()
    {
        foreach (var directory in new[]
                 {
                     _root,
                     _libraryRoot
                 }.Where(Directory.Exists))
        {
            Directory.Delete(directory, true);
        }
    }

    private EncodeNode CreateBoundNode(params WorkflowFileMapping[] files)
        => CreateBoundNode(false, files);

    private EncodeNode CreateBoundNode(bool deleteSources, params WorkflowFileMapping[] files)
    {
        var node = new EncodeNode(_encoder, _profiles, NullLogger<EncodeNode>.Instance);
        ((IParameterisedWorkflowNode)node).BindParameters(
            JsonSerializer.Serialize(new EncodeNodeParameters([.. files], _profile.Id, deleteSources)));
        return node;
    }

    // A rip's scratch source: under the temp directory, like the WAVs CdRipNode lays down.
    private WorkflowFileMapping Mapping(string sourceName, string destName)
    {
        var source = Path.Combine(_root, "src", sourceName);
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        File.WriteAllText(source, "audio");
        return new WorkflowFileMapping(source, Path.Combine(_root, "out", destName));
    }

    // An export's source: a file in the user's library, deliberately outside the temp directory. Deleting one
    // of these would destroy the very thing the user asked to export.
    private WorkflowFileMapping LibraryMapping(string sourceName, string destName)
    {
        var source = Path.Combine(_libraryRoot, sourceName);
        Directory.CreateDirectory(_libraryRoot);
        File.WriteAllText(source, "audio");
        return new WorkflowFileMapping(source, Path.Combine(_root, "out", destName));
    }

    [Fact]
    public async Task StartAsync_EncodesEachFile_ToItsDestination_AndSucceeds()
    {
        var one = Mapping("01.wav", "01.flac");
        var two = Mapping("02.wav", "02.flac");

        var outcome = await CreateBoundNode(one, two).StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Succeeded, outcome);
        Assert.True(File.Exists(one.DestinationPath));
        Assert.True(File.Exists(two.DestinationPath));
        await _encoder.Received(1).EncodeAsync(
            one.SourcePath, Arg.Any<string>(), _profile, Arg.Any<IProgress<double>?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartAsync_SkipsOutputsThatAlreadyExist()
    {
        var one = Mapping("01.wav", "01.flac");
        Directory.CreateDirectory(Path.GetDirectoryName(one.DestinationPath)!);
        File.WriteAllText(one.DestinationPath, "already encoded");

        await CreateBoundNode(one).StartAsync(new NoopContext(), CancellationToken.None);

        await _encoder.DidNotReceive().EncodeAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<EncodingProfileItem>(),
            Arg.Any<IProgress<double>?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartAsync_ProfileNotFound_Faults()
    {
        _profiles.GetAllAsync().Returns(new List<EncodingProfileItem>()); // the profile id resolves to nothing

        var outcome = await CreateBoundNode(Mapping("01.wav", "01.flac"))
            .StartAsync(new NoopContext(), CancellationToken.None);

        Assert.Equal(WorkflowOutcome.Faulted, outcome);
    }

    // ─── Reclaiming scratch sources ───────────────────────────────────────────
    // A CD rip stages a whole disc of uncompressed WAV in the temp directory, and /tmp is commonly a tmpfs, so
    // leaving it behind holds hundreds of MB of RAM per rip until reboot. Encode is the last node that needs
    // those files, so it reclaims each one the moment it has been consumed.

    [Fact]
    public async Task StartAsync_AskedToDeleteSources_RemovesEachOneOnceEncoded()
    {
        var one = Mapping("01.wav", "01.flac");
        var two = Mapping("02.wav", "02.flac");

        await CreateBoundNode(true, one, two).StartAsync(new NoopContext(), CancellationToken.None);

        Assert.False(File.Exists(one.SourcePath), "01.wav survived its encode");
        Assert.False(File.Exists(two.SourcePath), "02.wav survived its encode");
        Assert.True(File.Exists(one.DestinationPath));
        Assert.True(File.Exists(two.DestinationPath));
    }

    // The scratch folder is per-album, so once its last WAV goes it is litter too.
    [Fact]
    public async Task StartAsync_AskedToDeleteSources_RemovesTheEmptiedScratchDirectory()
    {
        var one = Mapping("01.wav", "01.flac");

        await CreateBoundNode(true, one).StartAsync(new NoopContext(), CancellationToken.None);

        Assert.False(Directory.Exists(Path.GetDirectoryName(one.SourcePath)!));
    }

    // The guard that matters: export encodes straight out of the user's library, so a mapping whose source is
    // not scratch must survive even when the caller asked for deletion.
    [Fact]
    public async Task StartAsync_AskedToDeleteSources_LeavesAnythingOutsideTheTempDirectoryAlone()
    {
        var library = LibraryMapping("Dogs.flac", "Dogs.mp3");

        await CreateBoundNode(true, library).StartAsync(new NoopContext(), CancellationToken.None);

        Assert.True(File.Exists(library.SourcePath), "an export deleted the user's library file");
        Assert.True(File.Exists(library.DestinationPath));
    }

    [Fact]
    public async Task StartAsync_ByDefault_LeavesEvenAScratchSourceInPlace()
    {
        var one = Mapping("01.wav", "01.flac");

        await CreateBoundNode(one).StartAsync(new NoopContext(), CancellationToken.None);

        Assert.True(File.Exists(one.SourcePath));
    }

    // A re-run skips the encode itself, but the scratch file still has no further use — otherwise a workflow
    // that resumed past this node would leave the whole disc behind.
    [Fact]
    public async Task StartAsync_AskedToDeleteSources_ReclaimsScratchEvenWhenTheOutputAlreadyExists()
    {
        var one = Mapping("01.wav", "01.flac");
        Directory.CreateDirectory(Path.GetDirectoryName(one.DestinationPath)!);
        File.WriteAllText(one.DestinationPath, "already encoded");

        await CreateBoundNode(true, one).StartAsync(new NoopContext(), CancellationToken.None);

        Assert.False(File.Exists(one.SourcePath));
    }

    private sealed class NoopContext : IWorkflowNodeContext
    {
        public WorkflowId WorkflowId => default;

        public void ReportProgress(WorkflowNodeProgress progress)
        {
        }
    }
}