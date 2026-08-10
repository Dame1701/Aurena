// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Events;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Aurena.Testing;

namespace Albums.Plugin.Tests;

// The AcoustID media-scan section auto-saves: editing the API key or confidence threshold persists on change,
// with no Save button.
public sealed class MediaScanSettingsViewModelTests
{
    private readonly SyncBus _bus = new();

    private MediaScanSettingsViewModel CreateViewModel(AcoustIdSettings? settings = null)
        => new(_bus, settings ?? new AcoustIdSettings());

    [Fact]
    public void EditingTheApiKey_PersistsImmediately()
    {
        var vm = CreateViewModel();

        vm.ApiKey = "abc123";

        Assert.Equal("abc123", _bus.Published.OfType<MediaScanSettingsChangedEvent>().Last().ApiKey);
    }

    [Fact]
    public void EditingTheConfidence_PersistsImmediately()
    {
        var vm = CreateViewModel();

        vm.MinimumConfidence = 0.8;

        Assert.Equal(0.8, _bus.Published.OfType<MediaScanSettingsChangedEvent>().Last().MinimumConfidence);
    }

    [Fact]
    public void Construction_DoesNotPersist()
    {
        _ = CreateViewModel(new AcoustIdSettings
        {
            ApiKey = "seed",
            MinimumConfidence = 0.7
        });

        Assert.Empty(_bus.Published);
    }
}