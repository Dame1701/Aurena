// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Concurrency;
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Aurena.Testing;

namespace Albums.Plugin.Tests;

// The AcoustID media-scan section auto-saves once an edit settles, with no Save button.
public sealed class MediaScanSettingsViewModelTests
{
    private readonly SyncBus _bus = new();
    private readonly HistoricalScheduler _clock = new();

    private MediaScanSettingsViewModel CreateViewModel(AcoustIdSettings? settings = null)
        => new(_bus, settings ?? new AcoustIdSettings(), _clock);

    private void LetEditSettle() => _clock.AdvanceBy(MediaScanSettingsViewModel.SettleDelay);

    [Fact]
    public void EditingTheApiKey_PersistsOnceTheEditSettles()
    {
        var vm = CreateViewModel();

        vm.ApiKey = "abc123";
        LetEditSettle();

        Assert.Equal("abc123", _bus.Published.OfType<AcoustIdSettingsChangedEvent>().Last().ApiKey);
    }

    [Fact]
    public void EditingTheConfidence_PersistsOnceTheEditSettles()
    {
        var vm = CreateViewModel();

        vm.MinimumConfidence = 0.9;
        LetEditSettle();

        Assert.Equal(0.9, _bus.Published.OfType<AcoustIdSettingsChangedEvent>().Last().MinimumConfidence);
    }

    [Fact]
    public void DraggingTheSlider_PersistsOnceNotPerTick()
    {
        var vm = CreateViewModel();

        foreach (var tick in new[] { 0.55, 0.6, 0.65, 0.7 })
        {
            vm.MinimumConfidence = tick;
            _clock.AdvanceBy(TimeSpan.FromMilliseconds(50));
        }

        Assert.Empty(_bus.Published);
        LetEditSettle();
        var saved = Assert.Single(_bus.Published.OfType<AcoustIdSettingsChangedEvent>());
        Assert.Equal(0.7, saved.MinimumConfidence);
    }

    [Fact]
    public void Construction_DoesNotPersist()
    {
        _ = CreateViewModel(new AcoustIdSettings
        {
            ApiKey = "seed",
            MinimumConfidence = 0.7
        });
        LetEditSettle();

        Assert.Empty(_bus.Published);
    }
}
