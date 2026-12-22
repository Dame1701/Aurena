// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;
using Albums.Plugin.Albums;
using System.Windows.Input;
using Albums.Plugin.MediaScan;
using ReactiveUI;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.Tracks;

// The optimistic-concurrency guard shared by the metadata editor's write commands (save and
// write-tags). Owns the pre-write version check, the dismissable "changed elsewhere" notice the view
// shows, and the post-conflict message — so both commands gate and report identically rather than each
// re-implementing the check and duplicating the notice text.
internal sealed class AlbumSaveConflictGate : ReactiveObject
{
    private readonly IEditorDialogs _dialogs;
    private readonly IAlbumEditStore _albumEditStore;

    public AlbumSaveConflictGate(IAlbumEditStore albumEditStore, IEditorDialogs dialogs)
    {
        _albumEditStore = albumEditStore;
        _dialogs = dialogs;
        DismissCommand = ReactiveCommand.Create(Clear);
    }

    // Set when a write is rejected because another writer changed the album during the edit session. The
    // view binds it as a dismissable notice; cleared when the next write starts.
    public string? Notice
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ICommand DismissCommand { get; }

    public void Clear()
    {
        Notice = null;
    }

    // The standard post-conflict message: the library was reloaded to the other writer's version, so the
    // user must review and save again to re-apply their edits.
    public void RaiseReloaded()
    {
        Notice =
            "This album was changed elsewhere while you were editing, so it wasn't updated in the " +
            "library. It's been reloaded to the latest version — review and save again to re-apply.";
    }

    // Pre-write conflict gate: before any sidecars are written or folders moved, check whether the
    // album's DB row changed since the editor loaded it. If so, ask the user — continuing overwrites the
    // other writer's changes; cancelling aborts having touched nothing. Returns true to proceed. Adopting
    // the current version on "continue" lets the version-checked DB write through.
    public async Task<bool> ConfirmNoConflictAsync(Models.Album album)
    {
        if (await FindChangedVersionAsync(album) is not { } changedVersion)
        {
            return true;
        }

        var overwrite = await _dialogs.ConfirmAsync(
            "Album Changed Elsewhere",
            "This album was modified by another process since you opened it. Continuing will overwrite " +
            "those changes. Continue?",
            "Overwrite");
        if (!overwrite)
        {
            return false;
        }

        // The user accepted overwriting; adopt the current version so the save's concurrency check passes.
        album.Version = changedVersion;
        return true;
    }

    // The album's version in the database when it is not the one the editor loaded; null when it is unchanged
    // or the album is not there to compare.
    private async Task<Guid?> FindChangedVersionAsync(Models.Album album)
        => await _albumEditStore.GetAlbumVersionAsync(album.Id) is { } current && current != album.Version
            ? current
            : null;
}
