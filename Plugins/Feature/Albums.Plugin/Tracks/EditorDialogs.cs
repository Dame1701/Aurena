// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Aurena.UI.Common;

namespace Albums.Plugin.Tracks;

// Forwards each prompt to the corresponding static dialog window. The only place those statics are
// referenced from the editor, keeping the workflows free of direct UI dependencies.
internal sealed class EditorDialogs(IAudioFileProbe audioFileProbe) : IEditorDialogs
{
    public Task<bool> ConfirmAsync(string title, string message, string confirmText)
        => ConfirmDialog.ShowAsync(title, message, confirmText);

    public async Task AlertAsync(string title, string message)
    {
        if (WindowDialog.MainWindow is { } owner)
        {
            await MessageDialog.ShowAsync(owner, title, message, DialogSeverity.Error);
        }
        else
        {
            await ConfirmDialog.ShowNoticeAsync(title, message);
        }
    }

    public Task<ReleaseCandidate?> PickReleaseAsync(
        IReadOnlyList<ReleaseCandidate> releases, string currentName, string currentArtist, string currentYear)
        => AlbumPickerDialog.ShowAsync(releases, currentName, currentArtist, currentYear);

    public Task<bool> ConfirmLeaveAsync()
        => UnsavedChangesDialog.ShowAsync();

    public Task ShowTrackInfoAsync(
        string trackName, string absoluteFilePath, TrackSidecar? sidecar, string albumName, string artistName)
        => TrackInfoDialog.ShowAsync(audioFileProbe, trackName, absoluteFilePath, sidecar, albumName, artistName);
}
