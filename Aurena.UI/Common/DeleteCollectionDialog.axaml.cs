// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Aurena.UI.Common;

// A generic "remove this collection from the library, optionally deleting its files from disk too"
// confirmation, shared by the feature plugins that own a browsable collection (Albums, Retro). Public
// because it is shown from those out-of-assembly plugins. The message and the checkbox label are supplied
// per caller so each reads in its own domain vocabulary ("album" / "collection").
//
// When the collection's folder also holds files it does not own, the caller passes a ForeignContentWarning
// and the dialog grows a second option: spare them (the default) or take the whole folder anyway.
public partial class DeleteCollectionDialog : WindowDialog
{
    public DeleteCollectionDialog() : this("This will be removed from the library.", "Delete files from disk")
    {
    }

    public DeleteCollectionDialog(
        string message, string deleteFilesLabel, ForeignContentWarning? foreignContent = null)
    {
        InitializeComponent();
        Body.Message = message;
        DeleteFilesCheckBox.Content = deleteFilesLabel;

        // Nothing foreign in the folder: the whole folder IS the collection, so deleting it entire is both
        // what the user means and what keeps the delete a single restorable item in the Trash. The option
        // stays hidden and checked. Otherwise it is offered, unchecked — sparing the strangers by default.
        ForeignContentPanel.IsVisible = foreignContent is not null;
        DeleteEverythingCheckBox.IsChecked = foreignContent is null;

        if (foreignContent is not null)
        {
            ForeignContentMessage.Text = foreignContent.Message;
            DeleteEverythingCheckBox.Content = foreignContent.DeleteEverythingLabel;
        }
    }

    private void ConfirmButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(new DeleteCollectionOptions(SelectedScope()));
    }

    private FileDeletionScope SelectedScope()
    {
        if (DeleteFilesCheckBox.IsChecked != true)
        {
            return FileDeletionScope.None;
        }

        return DeleteEverythingCheckBox.IsChecked == true
            ? FileDeletionScope.EntireFolder
            : FileDeletionScope.OwnedFilesOnly;
    }

    private void CancelButton_Click(object? sender, RoutedEventArgs e)
    {
        Close(null);
    }

    public static async Task<DeleteCollectionOptions?> ShowAsync(
        Control owner, string title, string message, string deleteFilesLabel,
        ForeignContentWarning? foreignContent = null)
    {
        if (GetTopLevel(owner) is not Window parentWindow)
        {
            return null;
        }

        return await new DeleteCollectionDialog(message, deleteFilesLabel, foreignContent)
            {
                Title = title
            }
            .ShowDialog<DeleteCollectionOptions?>(parentWindow);
    }
}
