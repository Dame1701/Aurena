// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
using System.Windows.Input;
using AudioTransformation.Plugin.CdRipper;
using AudioTransformation.Plugin.Data.Models;
using AudioTransformation.Plugin.Encoding;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using ReactiveUI;

namespace AudioTransformation.Plugin.Tests;

// A disc the MusicBrainz lookup could not identify still rips perfectly well — it just lands as "Unknown
// Album" by "Unknown Artist" with numbered tracks, which the user only discovers afterwards now that ripping
// is a background workflow. These pin the gate: confirm before submitting, don't fault the workflow later,
// and don't nag once the user has typed the names in themselves.
public sealed class UnnamedRipConfirmationTests : IDisposable
{
    private const string Device = "/dev/sr0";

    private readonly IDiscService _discService = Substitute.For<IDiscService>();
    private readonly ICdRipSubmissionService _submissions = Substitute.For<ICdRipSubmissionService>();
    private readonly RipperPluginViewModel _vm;

    public UnnamedRipConfirmationTests()
    {
        var pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Test",
            RootPath = "/music"
        };
        var pools = Substitute.For<IMediaPoolService>();
        pools.GetAllAsync().Returns([pool]);

        var profile = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "FLAC",
            Format = EncodingFormat.Flac
        };
        var profiles = Substitute.For<IEncodingProfileService>();
        profiles.GetAllAsync().Returns([profile]);

        _submissions.SubmitRipAsync(
                Arg.Any<Disc>(), Arg.Any<IReadOnlyList<DiscTrack>>(), Arg.Any<MediaPool>(),
                Arg.Any<EncodingProfileItem>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(WorkflowId.Generate());

        _vm = new RipperPluginViewModel(
            _discService, _submissions, Substitute.For<IWorkflowEngine>(), profiles, pools, new SyncBus(),
            new CdRipperSettings
            {
                Device = Device
            }, new ImmediateDispatcher(), NullLogger<RipperPluginViewModel>.Instance);
    }

    public void Dispose() => _vm.Dispose();

    [Fact]
    public async Task RipSelected_forAnUnidentifiedDisc_asksBeforeSubmitting()
    {
        LoadDisc(Unidentified());
        var asked = false;
        _vm.ConfirmUnnamedRip = () =>
        {
            asked = true;
            return Task.FromResult(true);
        };

        await RipAsync();

        Assert.True(asked, "an unidentified disc was submitted without confirmation");
        await AssertSubmissions(1);
    }

    [Fact]
    public async Task RipSelected_whenTheUserDeclines_submitsNothing()
    {
        LoadDisc(Unidentified());
        _vm.ConfirmUnnamedRip = () => Task.FromResult(false);

        await RipAsync();

        await AssertSubmissions(0);
    }

    // Declining is a change of mind, not an error state — the tab has to be left exactly as it was so the
    // user can type the names in and press rip again.
    [Fact]
    public async Task RipSelected_whenTheUserDeclines_leavesTheTabRippable()
    {
        LoadDisc(Unidentified());
        _vm.ConfirmUnnamedRip = () => Task.FromResult(false);

        await RipAsync();

        Assert.Equal(RipperState.DiscLoaded, _vm.State);
        Assert.True(_vm.IsNotRipping);
        Assert.True(_vm.Tracks.All(t => t.IsEditable), "track rows were locked by a rip that never started");
    }

    // Typing the album and artist in by hand is the fix we are nudging towards, so it has to clear the prompt.
    [Fact]
    public async Task RipSelected_afterTheUserNamesTheAlbum_doesNotAsk()
    {
        LoadDisc(Unidentified());
        await LoadAsync();

        _vm.DiscTitle = "Bootleg Recording";
        _vm.DiscArtist = "Some Band";
        _vm.ConfirmUnnamedRip = () => throw new InvalidOperationException("should not have asked");

        await ExecuteAsync(_vm.RipSelectedCommand);

        await AssertSubmissions(1);
    }

    [Fact]
    public async Task RipSelected_forAnIdentifiedDisc_doesNotAsk()
    {
        LoadDisc(new Disc
        {
            Title = "Animals",
            Artist = "Pink Floyd",
            Tracks =
            [
                new DiscTrack
                {
                    Number = 1,
                    Title = "Dogs"
                }
            ]
        });
        _vm.ConfirmUnnamedRip = () => throw new InvalidOperationException("should not have asked");

        await RipAsync();

        await AssertSubmissions(1);
    }

    // Design time and tests leave the Func null. A rip must still go through — a dialog that was never wired
    // up should not be able to disable ripping altogether.
    [Fact]
    public async Task RipSelected_withNoConfirmationWiredUp_stillSubmits()
    {
        LoadDisc(Unidentified());

        await RipAsync();

        await AssertSubmissions(1);
    }

    // What LinuxDiscService produces from the TOC alone when the lookup throws: no names anywhere.
    private static Disc Unidentified() => new()
    {
        Tracks =
        [
            new DiscTrack
            {
                Number = 1,
                Title = "Track 01"
            },
            new DiscTrack
            {
                Number = 2,
                Title = "Track 02"
            }
        ]
    };

    private void LoadDisc(Disc disc) =>
        _discService.LoadDiscAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(disc);

    // Loading is separate from ripping because it overwrites the editable metadata fields — a test that edits
    // the album name has to do it between the two, exactly as the user does.
    private async Task LoadAsync()
    {
        _vm.Activator.Activate();
        await ExecuteAsync(_vm.LoadDiscCommand);

        foreach (var track in _vm.Tracks)
        {
            track.IsIncluded = true;
        }
    }

    private async Task RipAsync()
    {
        await LoadAsync();
        await ExecuteAsync(_vm.RipSelectedCommand);
    }

    private Task AssertSubmissions(int expected) =>
        _submissions.Received(expected).SubmitRipAsync(
            Arg.Any<Disc>(), Arg.Any<IReadOnlyList<DiscTrack>>(), Arg.Any<MediaPool>(),
            Arg.Any<EncodingProfileItem>(), Arg.Any<string>(), Arg.Any<string>());

    private static async Task ExecuteAsync(ICommand command)
        => await ((ReactiveCommand<Unit, Unit>)command).Execute().FirstAsync();
}