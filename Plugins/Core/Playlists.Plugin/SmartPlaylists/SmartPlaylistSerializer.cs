// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;

namespace Playlists.Plugin.SmartPlaylists;

// The single place definitions cross the JSON boundary stored on Playlist.SmartRules.
internal static class SmartPlaylistSerializer
{
    public static string Serialize(SmartPlaylistDefinition definition)
        => JsonSerializer.Serialize(definition, SmartPlaylistJsonContext.Default.SmartPlaylistDefinition);

    public static SmartPlaylistDefinition? Deserialize(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(json, SmartPlaylistJsonContext.Default.SmartPlaylistDefinition);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}