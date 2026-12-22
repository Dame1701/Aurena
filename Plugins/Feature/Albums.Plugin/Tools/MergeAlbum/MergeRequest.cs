// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Tools.MergeAlbum;

// One track going into the merged album: the file it is copied from, the name it gets in the new folder
// (the original's, for a source track) and the numbering and title its new sidecar carries.
internal sealed record MergeTrackPlan(
    string OriginalFilePath,
    string TargetFileName,
    uint TrackNumber,
    uint DiscNumber,
    string TrackName);

// Everything a merge needs, fixed at the moment the user confirms, so the copy can run off the UI thread
// without touching the dialog's view-models.
internal sealed record MergeRequest(
    string SourceDirectory,
    IReadOnlyList<string> AdditionalDirectories,
    string AlbumName,
    string Artist,
    string Year,
    IReadOnlyList<MergeTrackPlan> Tracks);
