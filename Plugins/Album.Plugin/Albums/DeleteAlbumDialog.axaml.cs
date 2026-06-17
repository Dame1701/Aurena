// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Common;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using IconPacks.Avalonia.PhosphorIcons;

namespace Album.Plugin.Albums;

internal partial class DeleteAlbumDialog : WindowDialog
{
    public DeleteAlbumDialog() : this("Unknown Album")
    {
    }

    public DeleteAlbumDialog(string albumName)
    {
        InitializeComponent();
        MessageText.Text =
            $"\"{albumName}\" will be removed from the library. Optionally delete the files from disk too.";

        SeverityIcon.Kind = PackIconPhosphorIconsKind.Warning;
        if (this.TryFindResource("AurenaWarningForegroundBrush", ActualThemeVariant, out var brush))
        {
            SeverityIcon.Foreground = (IBrush)brush!;
        }
    }

    private void ConfirmButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(new DeleteAlbumOptions(DeleteFilesCheckBox.IsChecked == true));
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(null);
    }

    public static async Task<DeleteAlbumOptions?> ShowAsync(Control owner, string albumName)
    {
        if (GetTopLevel(owner) is not Window parentWindow)
        {
            return null;
        }

        return await new DeleteAlbumDialog(albumName).ShowDialog<DeleteAlbumOptions?>(parentWindow);
    }
}