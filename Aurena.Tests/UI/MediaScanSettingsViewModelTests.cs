// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.UI.Editors;

namespace Aurena.Tests.UI;

// The Media Scan section auto-saves: picking a preset or nudging the manual core count persists on change,
// with no Save button.
public sealed class MediaScanSettingsViewModelTests
{
    private readonly SyncBus _bus = new();

    private MediaScanSettingsViewModel CreateViewModel(MediaScanSettings? settings = null)
        => new(_bus, settings ?? new MediaScanSettings());

    [Fact]
    public void PickingAPreset_PersistsImmediately()
    {
        var vm = CreateViewModel(new MediaScanSettings
        {
            ConcurrencyMode = MediaScanConcurrencyMode.Low
        });

        vm.Levels.First(l => l.Mode == MediaScanConcurrencyMode.High).IsSelected = true;

        var published = _bus.Published.OfType<MediaScanSettingsChangedEvent>().Last();
        Assert.Equal(MediaScanConcurrencyMode.High, published.ConcurrencyMode);
    }

    [Fact]
    public void ChangingTheManualCoreCount_PersistsImmediately()
    {
        var vm = CreateViewModel(new MediaScanSettings
        {
            ConcurrencyMode = MediaScanConcurrencyMode.Manual,
            ManualConcurrency = 2
        });

        vm.ConcurrencyValue = 3;

        var published = _bus.Published.OfType<MediaScanSettingsChangedEvent>().Last();
        Assert.Equal(MediaScanConcurrencyMode.Manual, published.ConcurrencyMode);
        Assert.Equal(3, published.ManualConcurrency);
    }

    [Fact]
    public void Construction_DoesNotPersist()
    {
        _ = CreateViewModel(new MediaScanSettings
        {
            ConcurrencyMode = MediaScanConcurrencyMode.High
        });

        Assert.Empty(_bus.Published);
    }
}