// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveUI.Avalonia;

namespace RetroFormats.Plugin.Search;

internal partial class RetroSearchResultsView : ReactiveUserControl<RetroSearchResultsViewModel>
{
    public RetroSearchResultsView()
    {
        InitializeComponent();
    }

    // A tap on a result row opens it. The row's command knows whether it's a collection (open) or a
    // subsong (open focused on that subsong).
    private void OnResultTapped(object? sender, TappedEventArgs e)
    {
        switch ((sender as Control)?.DataContext)
        {
            case RetroCollectionSearchResultViewModel collection:
                collection.SelectCommand.Execute().Subscribe();
                break;
            case RetroTrackSearchResultViewModel track:
                track.SelectCommand.Execute().Subscribe();
                break;
        }
    }
}
