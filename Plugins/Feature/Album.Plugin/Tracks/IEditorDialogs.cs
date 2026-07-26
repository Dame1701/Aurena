// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Album.Plugin.Tracks;

// The metadata editor's user-facing prompts behind one seam, so the save/write-tags/filename-sync
// workflows can be driven and unit-tested without the real Avalonia dialogs. The production
// implementation forwards to the static dialog windows; tests substitute a fake.
internal interface IEditorDialogs
{
    // A yes/no prompt. Returns true when the user accepts (the confirm button), false otherwise.
    Task<bool> ConfirmAsync(string title, string message, string confirmText);

    // Runs a save behind the staged save-progress dialog, handing the work a progress reporter.
    Task RunSaveAsync(bool includesFolderMove, Func<ISaveAlbumProgressReporter, Task> work);
}

// Forwards each prompt to the corresponding static dialog window. The only place those statics are
// referenced from the editor, keeping the workflows free of direct UI dependencies.
internal sealed class EditorDialogs : IEditorDialogs
{
    public Task<bool> ConfirmAsync(string title, string message, string confirmText)
        => ConfirmDialog.ShowAsync(title, message, confirmText);

    public Task RunSaveAsync(bool includesFolderMove, Func<ISaveAlbumProgressReporter, Task> work)
        => SaveAlbumProgressDialog.ShowAsync(includesFolderMove, work);
}