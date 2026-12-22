// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using Microsoft.Extensions.Primitives;

namespace Subsonic.Plugin;

// Stateless protocol formatting: query parsing and the date / content-type conventions Subsonic
// clients expect. Shared by the endpoint handlers and the DTO mappers.
internal static class SubsonicFormat
{
    public static int ParseInt(StringValues value, int fallback)
        => int.TryParse(value.FirstOrDefault(), out var parsed) ? parsed : fallback;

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

    // Every extension the library scans needs a type here: the application/octet-stream fallback is one
    // some clients refuse outright, so an unlisted format serves bytes nothing will play. mp4 and wma were
    // already in that state before the lossless formats joined them.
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
            ".mp4" => "audio/mp4",
            ".wma" => "audio/x-ms-wma",
            ".aiff" or ".aif" => "audio/aiff",
            ".wv" => "audio/x-wavpack",
            ".ape" => "audio/x-ape",
            ".mpc" or ".mpp" => "audio/x-musepack",
            ".tta" => "audio/x-tta",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "application/octet-stream"
        };
    }
}