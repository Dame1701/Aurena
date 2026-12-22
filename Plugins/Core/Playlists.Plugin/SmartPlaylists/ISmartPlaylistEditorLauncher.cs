// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Playlists.Plugin.SmartPlaylists;

// The result of a successful edit: the name and the serialised query to store on the playlist.
public sealed record SmartPlaylistEditResult(string Name, string DefinitionJson);

// Shows the smart-playlist editor dialog and returns the edited query, or null if the user cancelled.
// Public so the (public) playlists editor view model can depend on it without exposing the internal
// editor view models; the implementation owns the dialog and view-model wiring.
public interface ISmartPlaylistEditorLauncher
{
    Task<SmartPlaylistEditResult?> LaunchAsync(string name, string? definitionJson);
}