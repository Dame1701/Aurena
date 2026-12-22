// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Podcast.Plugin.Settings;

namespace Podcast.Plugin.Tests;

// The Podcast settings editor auto-saves: editing a field persists on change, with no Apply button. Loading
// the media-pool list (async, on open and on any pool change) selects the saved default, which must not be
// mistaken for a user edit — so a reload does not persist.
public sealed class PodcastSettingsEditorViewModelTests
{
    private readonly SyncBus _bus = new();

    private PodcastSettingsEditorViewModel CreateViewModel(
        PodcastSettings? settings = null,
        params MediaPool[] pools)
        => new(_bus, new StubPoolService(pools), new ImmediateDispatcher(), settings ?? new PodcastSettings(),
            NullLogger<PodcastSettingsEditorViewModel>.Instance);

    private static MediaPool Pool(string name, bool isDefault = false)
        => new()
        {
            Name = name,
            IsDefault = isDefault
        };

    [Fact]
    public void EditingTheApiKey_PersistsImmediately()
    {
        var vm = CreateViewModel();

        vm.ApiKey = "key";

        Assert.Equal("key", _bus.Published.OfType<PodcastSettingsChangedEvent>().Last().ApiKey);
    }

    [Fact]
    public void EditingTheRefreshInterval_PersistsImmediately()
    {
        var vm = CreateViewModel();

        vm.RefreshIntervalMinutes = 30;

        Assert.Equal(30, _bus.Published.OfType<PodcastSettingsChangedEvent>().Last().RefreshIntervalMinutes);
    }

    [Fact]
    public void ConstructionAndPoolLoad_DoNotPersist()
    {
        _ = CreateViewModel(new PodcastSettings
        {
            ApiKey = "seed"
        });

        Assert.Empty(_bus.Published);
    }

    [Fact]
    public void OpeningWithNoSavedPool_SelectsThePoolMarkedDefault()
    {
        var other = Pool("Other");
        var preferred = Pool("Preferred", true);

        var vm = CreateViewModel(pools: [other, preferred]);

        Assert.Equal(preferred.Id, vm.SelectedPool?.Id);
    }

    [Fact]
    public void OpeningWithASavedPool_KeepsTheUsersChoice()
    {
        var chosen = Pool("Chosen");
        var settings = new PodcastSettings
        {
            DefaultMediaPoolId = chosen.Id.ToString()
        };

        var vm = CreateViewModel(settings, chosen, Pool("App default", true));

        Assert.Equal(chosen.Id, vm.SelectedPool?.Id);
    }

    [Fact]
    public void EditingAnotherField_DoesNotPinTheAutoSelectedPool()
    {
        var vm = CreateViewModel(pools: [Pool("Preferred", true)]);

        vm.RefreshIntervalMinutes = 30;

        // The pool was never chosen by the user, so it stays unset and keeps following the app default.
        Assert.Equal(
            string.Empty,
            _bus.Published.OfType<PodcastSettingsChangedEvent>().Last().DefaultMediaPoolId);
    }

    [Fact]
    public void ChoosingAPool_PersistsIt()
    {
        var chosen = Pool("Chosen");
        var vm = CreateViewModel(pools: [Pool("Preferred", true), chosen]);

        vm.SelectedPool = vm.AvailablePools.Single(p => p.Id == chosen.Id);

        Assert.Equal(
            chosen.Id.ToString(),
            _bus.Published.OfType<PodcastSettingsChangedEvent>().Last().DefaultMediaPoolId);
    }

    // Serves a fixed pool list; the rest of IMediaPoolService is unreachable from the settings editor.
    private sealed class StubPoolService(IReadOnlyList<MediaPool> pools) : IMediaPoolService
    {
        public Task<IReadOnlyList<MediaPool>> GetAllAsync() => Task.FromResult(pools);
        public MediaPool? GetById(MediaPoolId id) => null;
        public string ResolvePath(ITrack track) => throw new NotSupportedException();
        public string Resolve(MediaPoolId mediaPoolId, string relativePath) => throw new NotSupportedException();
        public string ToRelative(MediaPoolId mediaPoolId, string absolutePath) => throw new NotSupportedException();
        public Task<MediaPool> AddAsync(string name, string rootPath, bool isDefault) => throw new NotSupportedException();
        public Task<MediaPool> AddAsync(MediaPool pool) => throw new NotSupportedException();
        public Task UpdateAsync(MediaPool pool) => throw new NotSupportedException();
        public Task SetLastScannedAsync(IReadOnlyCollection<MediaPoolId> ids, DateTime whenUtc) => throw new NotSupportedException();
        public Task SetRuntimeRootPathAsync(MediaPoolId id, string? rootPath) => throw new NotSupportedException();
        public Task DeleteAsync(MediaPoolId id) => throw new NotSupportedException();
        public Task SetDefaultAsync(MediaPoolId id) => throw new NotSupportedException();
    }
}