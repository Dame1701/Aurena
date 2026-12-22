// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Metadata;

// The editor's user-facing prompts behind one seam, so the save/write-tags/filename-sync workflows and the
// view models that open dialogs can be driven and unit-tested without the real Avalonia windows. It lives
// here, under both the track editor and the sidecar editors, so neither has to reach into the other for it.
// The production implementation (Tracks/EditorDialogs) forwards to the static dialog windows; tests
// substitute a fake.
internal interface IEditorDialogs
{
    // A yes/no prompt. Returns true when the user accepts (the confirm button), false otherwise.
    Task<bool> ConfirmAsync(string title, string message, string confirmText);

    // A single-button acknowledgement, shown when a save could not complete.
    Task AlertAsync(string title, string message);

    // Asks which MusicBrainz release the scanned tracks belong to, seeded with the album's current fields.
    // Returns null when the user keeps the current album details or dismisses the picker.
    Task<ReleaseCandidate?> PickReleaseAsync(
        IReadOnlyList<ReleaseCandidate> releases, string currentName, string currentArtist, string currentYear);

    // The unsaved-changes guard: true when the user chooses to leave and discard, false to stay.
    Task<bool> ConfirmLeaveAsync();

    // The read-only details of one track's file and sidecar.
    Task ShowTrackInfoAsync(
        string trackName, string absoluteFilePath, TrackSidecar? sidecar, string albumName, string artistName);
}
