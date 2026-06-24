// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Globalization;
using System.Linq;
using Microsoft.Extensions.Primitives;

namespace Subsonic.Plugin;

// Stateless protocol formatting: query parsing and the date / content-type conventions Subsonic
// clients expect. Shared by the endpoint handlers and the DTO mappers.
internal static class SubsonicFormat
{
    public static int ParseInt(StringValues value, int fallback)
    {
        return int.TryParse(value.FirstOrDefault(), out var parsed) ? parsed : fallback;
    }

    // Returns null (so the field is omitted) for an unset/implausible DateAdded — emitting a
    // year-0001 "created" makes strict OpenSubsonic clients reject the whole entry.
    public static string? FormatDate(DateTime value)
    {
        if (value.Year < 1900)
        {
            return null;
        }

        var utc = value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime();
        return utc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
    }

    public static string ContentTypeFor(string extension)
    {
        return extension.ToLowerInvariant() switch
        {
            ".flac" => "audio/flac",
            ".mp3" => "audio/mpeg",
            ".ogg" => "audio/ogg",
            ".m4a" => "audio/mp4",
            ".wav" => "audio/wav",
            ".aac" => "audio/aac",
            ".opus" => "audio/opus",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };
    }
}
