// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Album.Plugin.MediaScan;
using ReactiveUI;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.Tracks;

// The optimistic-concurrency guard shared by the metadata editor's write workflows (save and
// write-tags). Owns the pre-write version check, the dismissable "changed elsewhere" notice the view
// shows, and the post-conflict message — so both workflows gate and report identically rather than each
// re-implementing the check and duplicating the notice text.
internal sealed class AlbumSaveConflictGate : ReactiveObject
{
    private readonly ITrackIdentificationService _trackIdentificationService;

    public AlbumSaveConflictGate(ITrackIdentificationService trackIdentificationService)
    {
        _trackIdentificationService = trackIdentificationService;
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
    // the current version on "continue" lets the version-checked DB write through. An Empty loaded
    // version (pre-token row) opts out of the check.
    public async Task<bool> ConfirmNoConflictAsync(Models.Album album)
    {
        if (album.Version == Guid.Empty)
        {
            return true;
        }

        var current = await _trackIdentificationService.GetAlbumVersionAsync(album.Id);
        if (current is not { } currentVersion || currentVersion == album.Version)
        {
            return true;
        }

        var overwrite = await ConfirmDialog.ShowAsync(
            "Album Changed Elsewhere",
            "This album was modified by another process since you opened it. Continuing will overwrite " +
            "those changes. Continue?",
            "Overwrite");
        if (!overwrite)
        {
            return false;
        }

        // The user accepted overwriting; adopt the current version so the save's concurrency check passes.
        album.Version = currentVersion;
        return true;
    }
}
