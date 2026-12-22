// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tests;

// The fingerprint scan runs behind an ICommand, so nobody can subscribe to its ThrownExceptions: anything
// RunAsync lets escape goes to ReactiveUI's default handler, which takes the exception to the UI scheduler.
// A MusicBrainz or network failure mid-scan must therefore be dealt with inside the scan itself.
public sealed class TrackFingerprintViewModelTests
{
    private readonly IEditorDialogs _dialogs = Substitute.For<IEditorDialogs>();
    private readonly ITrackFingerprintCoordinator _coordinator = Substitute.For<ITrackFingerprintCoordinator>();
    private readonly IAlbumEditorHost _host = EditorWorkflowTestDoubles.Host();
    private readonly CapturingLogger _logger = new();
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly ITrackIdentifier _trackIdentification = Substitute.For<ITrackIdentifier>();
    private readonly TrackEditSession _session;
    private readonly TrackFingerprintViewModel _viewModel;

    public TrackFingerprintViewModelTests()
    {
        _session = new TrackEditSession(_host.Tracks, _host.MoveTrack);
        _viewModel = new TrackFingerprintViewModel(
            _host, _session, new ImmediateDispatcher(), _mediaPool,
            _coordinator, _trackIdentification, _dialogs, _logger);
    }

    [Fact]
    public void A_failure_while_identifying_is_logged_and_the_scan_stops_cleanly()
    {
        // Arrange
        var track = new Models.AlbumTrack("Artist/Album/01.flac") { MediaPoolId = MediaPoolId.Generate() };
        var row = new TrackViewModel(track);
        _host.Rows().Add(row);
        _mediaPool.GetById(track.MediaPoolId).Returns(new MediaPool());
        _mediaPool.Resolve(track.MediaPoolId, track.FilePath).Returns("/pool/Artist/Album/01.flac");
        var failure = new HttpRequestException("MusicBrainz is unreachable");
        _trackIdentification
            .IdentifyTracksAsync(default!, default, default, default, default)
            .ThrowsAsyncForAnyArgs(failure);

        // Act
        _viewModel.RunCommand.Execute(null);

        // Assert
        Assert.Same(failure, _logger.LastError);
        Assert.False(_viewModel.IsRunning);
        Assert.False(row.Fingerprint.IsScanning);
    }

    [Fact]
    public void The_release_the_user_picks_is_the_one_the_outcome_is_resolved_for()
    {
        // Arrange
        _session.EditCollectionName = "Current Name";
        _session.EditCollectionArtist = "Current Artist";
        _session.EditCollectionYear = "1999";
        var track = new Models.AlbumTrack("Artist/Album/01.flac") { MediaPoolId = MediaPoolId.Generate() };
        _host.Rows().Add(new TrackViewModel(track));
        _mediaPool.GetById(track.MediaPoolId).Returns(new MediaPool());
        _mediaPool.Resolve(track.MediaPoolId, track.FilePath).Returns("/pool/Artist/Album/01.flac");
        var candidate = new ReleaseCandidate(
            "release-id", "Picked Release", "Picked Artist", 1, 1, 10, "2001-05-01", "Official", "GB",
            "group-id", ReleaseGroupPrimaryType.Album, [], "2001-05-01");
        _coordinator.FindCandidates(default!, default).ReturnsForAnyArgs([candidate]);
        _dialogs
            .PickReleaseAsync(default!, default!, default!, default!)
            .ReturnsForAnyArgs(candidate);
        _coordinator
            .ResolveOutcomeAsync(default, default!, default)
            .ReturnsForAnyArgs(new FingerprintOutcome(null, null, null, null, []));

        // Act
        _viewModel.RunCommand.Execute(null);

        // Assert
        _dialogs.Received(1).PickReleaseAsync(
            Arg.Any<IReadOnlyList<ReleaseCandidate>>(), "Current Name", "Current Artist", "1999");
        _coordinator.Received(1).ResolveOutcomeAsync(candidate, Arg.Any<IReadOnlyList<FingerprintTrackInput>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public void Only_tracks_that_matched_a_recording_are_handed_to_the_coordinator_in_scan_order()
    {
        // Arrange
        var matched = Row("Artist/Album/01.flac", "/pool/01.flac", index: 1);
        var unmatched = Row("Artist/Album/02.flac", "/pool/02.flac", index: 2);
        _host.Rows().Add(matched);
        _host.Rows().Add(unmatched);
        matched.Edit.Index = "1";
        ScanReports(Result("/pool/01.flac", Recording("rec-a")), Result("/pool/02.flac", null));
        _coordinator
            .ResolveOutcomeAsync(default, default!, default)
            .ReturnsForAnyArgs(new FingerprintOutcome(null, null, null, null, []));

        // Act
        _viewModel.RunCommand.Execute(null);

        // Assert
        var inputs = (IReadOnlyList<FingerprintTrackInput>)_coordinator.ReceivedCalls()
            .Single(c => c.GetMethodInfo().Name == nameof(ITrackFingerprintCoordinator.ResolveOutcomeAsync))
            .GetArguments()[1]!;
        var input = Assert.Single(inputs);
        Assert.Equal("/pool/01.flac", input.Key);
        Assert.Equal("rec-a", input.Recording.MbRecordingId);
        Assert.Equal("1", input.EditIndex);
    }

    [Fact]
    public void A_resolved_release_updates_the_album_fields_and_the_matched_rows()
    {
        // Arrange
        var row = Row("Artist/Album/01.flac", "/pool/01.flac");
        _host.Rows().Add(row);
        ScanReports(Result("/pool/01.flac", Recording("rec-a")));
        _coordinator
            .ResolveOutcomeAsync(default, default!, default)
            .ReturnsForAnyArgs(new FingerprintOutcome(
                "Resolved Album", "Resolved Artist", "1999", new AlbumSidecar { ReleaseName = "Resolved Album" },
                [new FingerprintTrackOutcome("/pool/01.flac", "Resolved Title",
                    new TrackSidecar { Title = "Resolved Title" })]));

        // Act
        _viewModel.RunCommand.Execute(null);

        // Assert
        Assert.Equal("Resolved Album", _session.EditCollectionName);
        Assert.Equal("Resolved Artist", _session.EditCollectionArtist);
        Assert.Equal("1999", _session.EditCollectionYear);
        Assert.NotNull(_session.ProposedAlbumSidecar);
        Assert.Equal("Resolved Title", row.Edit.Name);
        Assert.Equal("Resolved Title", row.ProposedSidecar!.Title);
    }

    [Fact]
    public void An_outcome_without_a_release_leaves_the_album_fields_alone_but_still_applies_the_track_result()
    {
        // Arrange
        _session.EditCollectionName = "Current Name";
        var row = Row("Artist/Album/01.flac", "/pool/01.flac");
        _host.Rows().Add(row);
        ScanReports(Result("/pool/01.flac", Recording("rec-a")));
        _coordinator
            .ResolveOutcomeAsync(default, default!, default)
            .ReturnsForAnyArgs(new FingerprintOutcome(
                null, null, null, null,
                [new FingerprintTrackOutcome("/pool/01.flac", "Track Only",
                    new TrackSidecar { Title = "Track Only" })]));

        // Act
        _viewModel.RunCommand.Execute(null);

        // Assert
        Assert.Equal("Current Name", _session.EditCollectionName);
        Assert.Null(_session.ProposedAlbumSidecar);
        Assert.Equal("Track Only", row.Edit.Name);
    }

    [Fact]
    public void An_outcome_for_a_file_that_is_not_a_row_is_skipped()
    {
        // Arrange
        var row = Row("Artist/Album/01.flac", "/pool/01.flac");
        _host.Rows().Add(row);
        ScanReports(Result("/pool/01.flac", Recording("rec-a")));
        _coordinator
            .ResolveOutcomeAsync(default, default!, default)
            .ReturnsForAnyArgs(new FingerprintOutcome(
                null, null, null, null,
                [new FingerprintTrackOutcome("/pool/missing.flac", "Ghost",
                    new TrackSidecar { Title = "Ghost" })]));

        // Act
        _viewModel.RunCommand.Execute(null);

        // Assert
        Assert.Equal("song", row.Edit.Name);
        Assert.Null(row.ProposedSidecar);
    }

    // A row over a pooled track whose file resolves to absolutePath.
    private TrackViewModel Row(string relativePath, string absolutePath, int index = 1)
    {
        var track = new Models.AlbumTrack(relativePath)
        {
            MediaPoolId = MediaPoolId.Generate(), Name = "song", Index = index, DiscNumber = 1
        };
        _mediaPool.GetById(track.MediaPoolId).Returns(new MediaPool());
        _mediaPool.Resolve(track.MediaPoolId, track.FilePath).Returns(absolutePath);
        return new TrackViewModel(track);
    }

    // The identifier reports each of these as the scan's result for its file.
    private void ScanReports(params FileScanResult[] results)
        => _trackIdentification
            .IdentifyTracksAsync(default!, default, default, default, default)
            .ReturnsForAnyArgs(call =>
            {
                var onResult = call.ArgAt<Action<FileScanResult>?>(3);
                foreach (var result in results)
                {
                    onResult?.Invoke(result);
                }

                return Task.CompletedTask;
            });

    private static MusicBrainzRecording Recording(string id)
        => new(id, "Title", "Artist", "Album", 2000, 1, 0.9, [], []);

    private static FileScanResult Result(string path, MusicBrainzRecording? recording)
        => new(path, "tag title", "tag artist", recording,
            recording is null ? FileScanStatus.NoMatch : FileScanStatus.Matched);

    private sealed class CapturingLogger : ILogger<TrackFingerprintViewModel>
    {
        public Exception? LastError { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                LastError = exception;
            }
        }
    }
}
