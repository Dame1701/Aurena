// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.CdRipper;
using AudioTransformation.Plugin.Events;
using Aurena.Testing;
using NSubstitute;

namespace AudioTransformation.Plugin.Tests;

// The CD Ripper editor auto-saves: choosing a drive or paranoia mode persists on change, with no Apply
// button. Loading the drive list (async, on open) selects the saved drive, which must not persist as if the
// user had picked it.
public sealed class CdRipperSettingsEditorViewModelTests
{
    private readonly SyncBus _bus = new();

    private CdRipperSettingsEditorViewModel CreateViewModel(
        CdRipperSettings? settings = null, params CdDriveInfo[] drives)
    {
        var discService = Substitute.For<IDiscService>();
        discService.GetAvailableDrivesAsync().Returns(Task.FromResult<IReadOnlyList<CdDriveInfo>>(drives));
        return new CdRipperSettingsEditorViewModel(discService, settings ?? new CdRipperSettings(), _bus);
    }

    [Fact]
    public void ChangingTheParanoiaMode_PersistsImmediately()
    {
        var vm = CreateViewModel();

        vm.ParanoiaModeIndex = 2;

        Assert.Equal(ParanoiaMode.None, _bus.Published.OfType<CdRipperSettingsChangedEvent>().Last().ParanoiaMode);
    }

    [Fact]
    public async Task SelectingADrive_PersistsImmediately()
    {
        var vm = CreateViewModel(null, new CdDriveInfo("/dev/sr0", "Drive 0"), new CdDriveInfo("/dev/sr1", "Drive 1"));
        await vm.InitialiseAsync();

        vm.SelectedDrive = vm.AvailableDrives.First(d => d.Device == "/dev/sr1");

        Assert.Equal("/dev/sr1", _bus.Published.OfType<CdRipperSettingsChangedEvent>().Last().Device);
    }

    [Fact]
    public async Task ConstructionAndDriveLoad_DoNotPersist()
    {
        var vm = CreateViewModel(new CdRipperSettings
            {
                Device = "/dev/sr0"
            },
            new CdDriveInfo("/dev/sr0", "Drive 0"));

        await vm.InitialiseAsync();

        Assert.Empty(_bus.Published);
    }
}