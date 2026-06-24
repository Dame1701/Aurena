// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Playlists.Plugin.Shared;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ReactiveUI.Avalonia;

namespace Playlists.Plugin.Editor;

public partial class PlaylistsView : ReactiveUserControl<PlaylistsEditorViewModel>
{
    public PlaylistsView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is PlaylistsEditorViewModel vm)
        {
            vm.ScrollPlaylistIntoView = playlist => PlaylistListBox.ScrollIntoView(playlist);
            vm.FocusAiPrompt = () => AiPromptTextBox.Focus();
        }
    }

    // ReSharper disable once UnusedMember.Local
    private void PlaylistRenameTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox tb || tb.DataContext is not PlaylistViewModel vm)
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