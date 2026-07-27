// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI.Common;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace Album.Plugin.Tracks;

// The metadata editor's user-facing prompts behind one seam, so the save/write-tags/filename-sync
// workflows can be driven and unit-tested without the real Avalonia dialogs. The production
// implementation forwards to the static dialog windows; tests substitute a fake.
internal interface IEditorDialogs
{
    // A yes/no prompt. Returns true when the user accepts (the confirm button), false otherwise.
    Task<bool> ConfirmAsync(string title, string message, string confirmText);

    // A single-button acknowledgement, shown when a save could not complete.
    Task AlertAsync(string title, string message);
}

// Forwards each prompt to the corresponding static dialog window. The only place those statics are
// referenced from the editor, keeping the workflows free of direct UI dependencies.
internal sealed class EditorDialogs : IEditorDialogs
{
    public Task<bool> ConfirmAsync(string title, string message, string confirmText)
        => ConfirmDialog.ShowAsync(title, message, confirmText);

    public async Task AlertAsync(string title, string message)
    {
        if ((Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
            is { } owner)
        {
            await MessageDialog.ShowAsync(owner, title, message, DialogSeverity.Error);
        }
    }
}
