// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Aurena.Core;
using Aurena.Testing;
using Aurena.UI;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Albums.Plugin.Tests;

// Constructs a real AlbumsPluginViewModel over a synchronous bus and an inline dispatcher, so the artwork
// projection can be asserted through the actual view model. Every collaborator the projection does not touch
// is substituted; the tab's own TrackListViewModel comes from its existing harness rather than a second
// hand-built one.
internal sealed class AlbumsPluginViewModelHarness : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly TrackListViewModelHarness _trackList = new();

    public AlbumsPluginViewModelHarness()
    {
        _provider = new ServiceCollection().BuildServiceProvider();
        var scopeFactory = _provider.GetRequiredService<IServiceScopeFactory>();

        Engine.GetActiveAsync(Arg.Any<CancellationToken>()).Returns([]);

        Vm = new AlbumsPluginViewModel(
            Bus,
            MediaPool,
            Engine,
            snapshot => new AlbumGridItemViewModel(
                Substitute.For<IAlbumArtworkCacheService>(), MediaPool, Bus, [], [], scopeFactory, Engine,
                Substitute.For<IFolderContentRemover>(), snapshot),
            _trackList.Vm,
            new ImmediateDispatcher(),
            new ConfigurationBuilder().Build(),
            []);
    }

    public SyncBus Bus => _trackList.Bus;

    public IMediaPoolService MediaPool => _trackList.MediaPool;

    public IWorkflowEngine Engine { get; } = Substitute.For<IWorkflowEngine>();

    public AlbumsPluginViewModel Vm { get; }

    public void Dispose()
    {
        Vm.Dispose();
        _trackList.Dispose();
        _provider.Dispose();
    }

    /// <summary>Activation is what runs <c>InitialiseAsync</c> — where the catch-up query lives.</summary>
    public void Activate() => Vm.Activator.Activate();
}