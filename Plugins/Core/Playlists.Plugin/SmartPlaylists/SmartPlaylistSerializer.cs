// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Aurena.Core.SmartPlaylists;

namespace Playlists.Plugin.SmartPlaylists;

// The single place definitions cross the JSON boundary stored on Playlist.DefinitionJson.
internal static class SmartPlaylistSerializer
{
    public static string Serialize(SmartPlaylistDefinition definition)
    {
        return JsonSerializer.Serialize(definition, SmartPlaylistJsonContext.Default.SmartPlaylistDefinition);
    }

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