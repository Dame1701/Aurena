// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Playlists.Plugin.Shared;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveUI.Avalonia;

namespace Playlists.Plugin.MainView;

public partial class PlaylistsView : ReactiveUserControl<PlaylistsViewModel>
{
    public PlaylistsView()
    {
        InitializeComponent();
    }

    // Commit on Enter, cancel on Escape — handlers live here now that the inline rename field is hosted
    // in the shared CollectionTile's caption slot rather than a per-item view. They act on the row's own
    // PlaylistViewModel (the TextBox DataContext), not this view's VM.
    // ReSharper disable once UnusedMember.Local
    private void PlaylistRenameTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: PlaylistViewModel vm })
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Return or Key.Enter:
                vm.CommitRenameCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Escape:
                vm.CancelRenameCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }

    // ReSharper disable once UnusedMember.Local
    private void PlaylistRenameTextBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: PlaylistViewModel vm } && vm.IsRenaming)
        {
            vm.CommitRenameCommand.Execute(null);
        }
    }
}
