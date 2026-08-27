// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Aurena.UI.Common;

// A generic "remove this collection from the library, optionally deleting its files from disk too"
// confirmation, shared by the feature plugins that own a browsable collection (Albums, Retro). Public
// because it is shown from those out-of-assembly plugins. The message and the checkbox label are supplied
// per caller so each reads in its own domain vocabulary ("album" / "collection").
public partial class DeleteCollectionDialog : WindowDialog
{
    public DeleteCollectionDialog() : this("This will be removed from the library.", "Delete files from disk")
    {
    }

    public DeleteCollectionDialog(string message, string deleteFilesLabel)
    {
        InitializeComponent();
        Body.Message = message;
        DeleteFilesCheckBox.Content = deleteFilesLabel;
    }

    private void ConfirmButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(new DeleteCollectionOptions(DeleteFilesCheckBox.IsChecked == true));
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(null);
    }

    public static async Task<DeleteCollectionOptions?> ShowAsync(
        Control owner, string title, string message, string deleteFilesLabel)
    {
        if (GetTopLevel(owner) is not Window parentWindow)
        {
            return null;
        }

        return await new DeleteCollectionDialog(message, deleteFilesLabel)
            {
                Title = title
            }
            .ShowDialog<DeleteCollectionOptions?>(parentWindow);
    }
}