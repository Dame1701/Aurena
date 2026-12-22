// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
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

// Ripping needs three things: tracks ticked, a pool to put them in, and a profile to encode them with. The
// last two are null only when none are configured at all, which the user cannot discover by pressing a button
// that then reports an error — so the button is disabled and the empty combos beside it say why.
public sealed class RipCommandAvailabilityTests : IDisposable
{
    private readonly IMediaPoolService _pools = Substitute.For<IMediaPoolService>();
    private readonly IEncodingProfileService _profiles = Substitute.For<IEncodingProfileService>();
    private RipperPluginViewModel? _vm;

    public void Dispose() => _vm?.Dispose();

    [Fact]
    public async Task RipSelected_withEverythingConfigured_isEnabled()
    {
        await ArrangeAsync(true, true);

        Assert.True(await CanRipAsync());
    }

    [Fact]
    public async Task RipSelected_withNoEncodingProfile_isDisabled()
    {
        await ArrangeAsync(true, false);

        Assert.False(await CanRipAsync());
    }

    [Fact]
    public async Task RipSelected_withNoMediaPool_isDisabled()
    {
        await ArrangeAsync(false, true);

        Assert.False(await CanRipAsync());
    }

    [Fact]
    public async Task RipSelected_withNoTracksTicked_isDisabled()
    {
        await ArrangeAsync(true, true);

        foreach (var track in _vm!.Tracks)
        {
            track.IsIncluded = false;
        }

        Assert.False(await CanRipAsync());
    }

    // The combos are re-driven whenever the editors change, so enablement has to track them live rather than
    // being decided once when the disc loaded.
    [Fact]
    public async Task RipSelected_whenAProfileIsChosenLater_becomesEnabled()
    {
        await ArrangeAsync(true, false);
        Assert.False(await CanRipAsync());

        _vm!.SelectedProfile = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "FLAC",
            Format = EncodingFormat.Flac
        };

        Assert.True(await CanRipAsync());
    }

    private async Task ArrangeAsync(bool withPool, bool withProfile)
    {
        _pools.GetAllAsync().Returns(withPool
            ?
            [
                new MediaPool
                {
                    Id = MediaPoolId.Generate(),
                    Name = "Test",
                    RootPath = "/music",
                    IsDefault = true
                }
            ]
            : []);

        _profiles.GetAllAsync().Returns(withProfile
            ?
            [
                new EncodingProfileItem
                {
                    Id = Guid.NewGuid(),
                    Name = "FLAC",
                    Format = EncodingFormat.Flac
                }
            ]
            : []);

        var discService = Substitute.For<IDiscService>();
        discService.LoadDiscAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(new Disc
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

        _vm = new RipperPluginViewModel(
            discService, Substitute.For<ICdRipSubmissionService>(), Substitute.For<IWorkflowEngine>(),
            _profiles, _pools, new SyncBus(), new CdRipperSettings
            {
                Device = "/dev/sr0"
            },
            new ImmediateDispatcher(), NullLogger<RipperPluginViewModel>.Instance);

        // Activation loads the pool and profile lists; loading the disc gives the tab something to tick.
        _vm.Activator.Activate();
        await ((ReactiveCommand<Unit, Unit>)_vm.LoadDiscCommand)
            .Execute().FirstAsync();

        foreach (var track in _vm.Tracks)
        {
            track.IsIncluded = true;
        }
    }

    private async Task<bool> CanRipAsync() =>
        await ((ReactiveCommand<Unit, Unit>)_vm!.RipSelectedCommand)
            .CanExecute.FirstAsync();
}