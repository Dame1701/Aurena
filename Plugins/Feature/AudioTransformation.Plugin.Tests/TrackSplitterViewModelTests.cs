// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Events;
using AudioTransformation.Plugin.TrackSplitter;
using Aurena.Testing;
using NSubstitute;

namespace AudioTransformation.Plugin.Tests;

// The Track Splitter's analysis lifecycle and its encoding-profile list. LoadFile starts an analysis outside
// the command gate, so two can overlap; the profile list is fed on activation and by the editor's change event.
public sealed class TrackSplitterViewModelTests : IDisposable
{
    private readonly IEncodingProfileService _profiles = Substitute.For<IEncodingProfileService>();
    private readonly SyncBus _bus = new();
    private readonly List<TaskCompletionSource<(List<TimeSpan>, TimeSpan, float[])>> _runs = [];
    private readonly List<CancellationToken> _tokens = [];
    private readonly TrackSplitterViewModel _vm;

    public TrackSplitterViewModelTests()
    {
        _profiles.GetAllAsync().Returns([Profile("FLAC")]);
        _vm = new TrackSplitterViewModel(
            DetectAsync,
            (_, _, _, _, _, _) => Task.FromResult(new List<string>()),
            Substitute.For<ISegmentPreview>(),
            _profiles,
            new ImmediateDispatcher(),
            _bus);
    }

    public void Dispose() => _vm.Dispose();

    [Fact]
    public void LoadingASecondFile_CancelsTheAnalysisItReplaces()
    {
        _vm.LoadFile("/music/one.flac");
        _vm.LoadFile("/music/two.flac");

        Assert.True(_tokens[0].IsCancellationRequested);
        Assert.False(_tokens[1].IsCancellationRequested);
    }

    // The replaced run finishing must not take the live run's cancellation with it.
    [Fact]
    public void WhenTheReplacedAnalysisEnds_CancelStillReachesTheLiveOne()
    {
        _vm.LoadFile("/music/one.flac");
        _vm.LoadFile("/music/two.flac");
        _runs[0].TrySetResult(([], TimeSpan.FromMinutes(1), []));

        _vm.CancelCommand.Execute(null);

        Assert.True(_tokens[1].IsCancellationRequested);
    }

    [Fact]
    public void WhenTheReplacedAnalysisEnds_ItsResultDoesNotOverwriteTheLiveOne()
    {
        _vm.LoadFile("/music/one.flac");
        _vm.LoadFile("/music/two.flac");
        _runs[0].TrySetResult(([], TimeSpan.FromMinutes(1), []));

        Assert.Equal(SplitterState.Analysing, _vm.State);
    }

    [Fact]
    public void ProfilesAreNotDuplicated_WhenTheTabIsActivatedAgain()
    {
        Activate().Dispose();
        Activate().Dispose();
        Activate();

        Assert.Single(_vm.AvailableProfiles);
    }

    [Fact]
    public void ProfilesReload_WhenTheEncodingProfilesChange_KeepingTheSelection()
    {
        Activate();
        var chosen = _vm.SelectedProfile!;
        _profiles.GetAllAsync().Returns([Profile("Other"), chosen]);

        _bus.Publish(new EncodingProfilesChangedEvent());

        Assert.Equal(2, _vm.AvailableProfiles.Count);
        Assert.Same(chosen, _vm.SelectedProfile);
    }

    private IDisposable Activate() => _vm.Activator.Activate();

    private static EncodingProfileItem Profile(string name)
        => new()
        {
            Id = Guid.NewGuid(),
            Name = name,
            Format = EncodingFormat.Flac
        };

    private Task<(List<TimeSpan>, TimeSpan, float[])> DetectAsync(
        string path, double db, TimeSpan silence, TimeSpan track, bool wav, IProgress<double>? progress,
        CancellationToken token)
    {
        var run = new TaskCompletionSource<(List<TimeSpan>, TimeSpan, float[])>();
        token.Register(() => run.TrySetCanceled(token));
        _runs.Add(run);
        _tokens.Add(token);
        return run.Task;
    }
}
