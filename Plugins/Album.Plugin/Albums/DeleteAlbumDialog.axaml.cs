// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Common;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Material.Icons;

namespace Album.Plugin.Albums;

public partial class DeleteAlbumDialog : WindowDialog
{
    public DeleteAlbumDialog() : this("Unknown Album")
    {
    }

    public DeleteAlbumDialog(string albumName)
    {
        InitializeComponent();
        MessageText.Text = $"\"{albumName}\" will be removed from the library. Optionally delete the files from disk too.";

        SeverityIcon.Kind = MaterialIconKind.Alert;
        if (this.TryFindResource("AudoraWarningForegroundBrush", ActualThemeVariant, out var brush))
        {
            SeverityIcon.Foreground = (IBrush)brush!;
        }
    }

    private void ConfirmButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(new DeleteAlbumOptions(DeleteFiles: DeleteFilesCheckBox.IsChecked == true));
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(null as DeleteAlbumOptions);
    }

    public static async Task<DeleteAlbumOptions?> ShowAsync(Control owner, string albumName)
    {
        if (TopLevel.GetTopLevel(owner) is not Window parentWindow)
        {
            return null;
        }

        return await new DeleteAlbumDialog(albumName).ShowDialog<DeleteAlbumOptions?>(parentWindow);
    }
}
