// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Testing;
using Podcast.Plugin.Settings;

namespace Podcast.Plugin.Tests;

// The Podcast settings editor auto-saves: editing a field persists on change, with no Apply button. Loading
// the media-pool list (async, on open and on any pool change) selects the saved default, which must not be
// mistaken for a user edit — so a reload does not persist.
public sealed class PodcastSettingsEditorViewModelTests
{
    private readonly SyncBus _bus = new();

    private PodcastSettingsEditorViewModel CreateViewModel(PodcastSettings? settings = null)
        => new(_bus, new EmptyPoolService(), new ImmediateDispatcher(), settings ?? new PodcastSettings());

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

    // Loads no pools, so opening the editor selects nothing — enough to exercise the reload path without
    // constructing MediaPool aggregates.
    private sealed class EmptyPoolService : IMediaPoolService
    {
        public Task<IReadOnlyList<MediaPool>> GetAllAsync() => Task.FromResult<IReadOnlyList<MediaPool>>([]);
        public MediaPool? GetById(MediaPoolId id) => null;
        public string ResolvePath(ITrack track) => throw new NotSupportedException();
        public string Resolve(MediaPoolId mediaPoolId, string relativePath) => throw new NotSupportedException();
        public string ToRelative(MediaPoolId mediaPoolId, string absolutePath) => throw new NotSupportedException();
        public Task<MediaPool> AddAsync(string name, string rootPath, bool isDefault) => throw new NotSupportedException();
        public Task<MediaPool> AddAsync(MediaPool pool) => throw new NotSupportedException();
        public Task UpdateAsync(MediaPool pool) => throw new NotSupportedException();
        public Task SetRuntimeRootPathAsync(MediaPoolId id, string? rootPath) => throw new NotSupportedException();
        public Task DeleteAsync(MediaPoolId id) => throw new NotSupportedException();
        public Task SetDefaultAsync(MediaPoolId id) => throw new NotSupportedException();
    }
}