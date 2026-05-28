// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Album.Plugin.Search;
using Album.Plugin.Shared;
using Audora.Core.TypedIds;
using Audora.UI;
using Audora.UI.Common;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Microsoft.Extensions.DependencyInjection;

namespace Album.Plugin.Tools.MergeAlbum;

public partial class AlbumSearchDialog : WindowDialog
{
    public AlbumSearchDialog()
    {
        InitializeComponent();
    }

    public static async Task<AlbumId?> ShowAsync(
        AlbumId excludeId,
        ISearchService searchService,
        IServiceScopeFactory scopeFactory,
        IAlbumArtworkCacheService artworkCache)
    {
        var vm = new AlbumPickerViewModel(artworkCache, searchService, scopeFactory, excludeId);
        var dialog = new AlbumSearchDialog { DataContext = vm };

        AlbumId? result = null;

        vm.SelectCommand.Subscribe(_ =>
        {
            result = vm.SelectedResult?.Id;
            dialog.Close();
        });

        vm.CancelCommand.Subscribe(_ => dialog.Close());

        var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)
            ?.MainWindow;

        if (owner is not null)
        {
            await dialog.ShowDialog(owner);
        }
        else
        {
            var tcs = new TaskCompletionSource();
            dialog.Closed += (_, _) => tcs.TrySetResult();
            dialog.Show();
            await tcs.Task;
        }

        return result;
    }
}