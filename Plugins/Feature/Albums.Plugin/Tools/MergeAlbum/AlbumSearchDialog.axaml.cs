// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Linq;
using Albums.Plugin.Search;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Aurena.UI.Common;
using Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using ReactiveUI.Avalonia;

namespace Albums.Plugin.Tools.MergeAlbum;

internal partial class AlbumSearchDialog : WindowDialog
{
    private const int MaxMergeTargets = 5;

    private IDisposable? _loadingSubscription;

    public AlbumSearchDialog()
    {
        InitializeComponent();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);

        if (DataContext is AlbumPickerViewModel vm)
        {
            _loadingSubscription = vm.WhenAnyValue(x => x.IsLoading)
                .ObserveOn(AvaloniaScheduler.Instance)
                .Subscribe(loading => LoadingOverlay.Opacity = loading ? 1 : 0);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _loadingSubscription?.Dispose();
        _loadingSubscription = null;
    }

    public static async Task<IReadOnlyList<AlbumId>> ShowAsync(
        AlbumId excludeId,
        IAlbumSearch searchService,
        IServiceScopeFactory scopeFactory,
        IAlbumArtworkCacheService artworkCache,
        ILogger logger)
    {
        var vm = new AlbumPickerViewModel(artworkCache, searchService, scopeFactory, excludeId, MaxMergeTargets, logger);
        var dialog = new AlbumSearchDialog
        {
            DataContext = vm
        };

        IReadOnlyList<AlbumId> result = [];

        vm.SelectCommand.Subscribe(_ =>
        {
            result = vm.SelectedIds;
            dialog.Close();
        });

        vm.CancelCommand.Subscribe(_ => dialog.Close());

        await dialog.ShowModalAsync();

        return result;
    }
}