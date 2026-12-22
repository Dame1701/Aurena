// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;

namespace Playlists.Plugin.Import;

/// <summary>
///     One parsed line of an imported <c>.m3u8</c>: the audio file's path <b>exactly as written</b> (usually
///     relative to the playlist), plus the <c>#EXTINF</c> facts. Resolving the path against the playlist's own
///     folder and checking existence is the caller's job — this parser is pure and filesystem-free so the exact
///     parse is unit-testable.
/// </summary>
/// <param name="RawPath">The path as it appears in the file (relative or absolute).</param>
/// <param name="DurationSeconds">Whole seconds from <c>#EXTINF</c>; -1 when unknown.</param>
/// <param name="Title">The track title (the part after "Artist - " when an artist prefix is present).</param>
/// <param name="Artist">The artist parsed from an "Artist - Title" <c>#EXTINF</c> label, else empty.</param>
internal readonly record struct M3uEntry(string RawPath, int DurationSeconds, string Title, string Artist);

/// <summary>
///     Reads extended-M3U (<c>.m3u8</c>) text into <see cref="M3uEntry" /> values — the read counterpart to the
///     export side's <c>M3uPlaylistFormatter</c>. Plugins never reference each other, so the M3U format is
///     re-stated here rather than shared: a small, deliberate duplication that keeps the Playlists plugin
///     self-contained. Pure and filesystem-free; the import service owns reading the bytes and resolving paths.
/// </summary>
internal static class M3uPlaylistParser
{
    private const string ExtInfPrefix = "#EXTINF:";

    // The de-facto "Artist - Title" separator in #EXTINF labels: a hyphen padded by spaces, so a hyphenated
    // title ("Jack-in-the-box") isn't mis-split.
    private const string ArtistTitleSeparator = " - ";

    public static ImmutableArray<M3uEntry> Parse(string content)
    {
        var entries = ImmutableArray.CreateBuilder<M3uEntry>();

        // The #EXTINF facts precede their path line, so they are held here until the path arrives.
        var pendingDuration = -1;
        var pendingTitle = string.Empty;
        var pendingArtist = string.Empty;

        // Split on either line ending — an .m3u8 written on one OS is commonly read on another.
        foreach (var raw in content.Split('\n'))
        {
            var line = raw.Trim('\r', ' ', '\t');
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith(ExtInfPrefix, StringComparison.Ordinal))
            {
                (pendingDuration, pendingArtist, pendingTitle) = ParseExtInf(line);
                continue;
            }

            // Any other directive (#EXTM3U, #PLAYLIST, comments) carries no path — skip it without disturbing
            // the pending #EXTINF, which belongs to the next path line.
            if (line.StartsWith('#'))
            {
                continue;
            }

            entries.Add(new M3uEntry(line, pendingDuration, pendingTitle, pendingArtist));
            pendingDuration = -1;
            pendingTitle = string.Empty;
            pendingArtist = string.Empty;
        }

        return entries.ToImmutable();
    }

    // "#EXTINF:213,Radiohead - Karma Police" -> (213, "Radiohead", "Karma Police").
    private static (int Duration, string Artist, string Title) ParseExtInf(string line)
    {
        var body = line[ExtInfPrefix.Length..];

        // The label is everything after the first comma; the seconds are the leading run before it. A
        // malformed line without a comma yields an unknown duration and treats the whole body as the title.
        var comma = body.IndexOf(',');
        var secondsText = comma >= 0 ? body[..comma] : string.Empty;
        var label = comma >= 0 ? body[(comma + 1)..].Trim() : body.Trim();

        var duration = int.TryParse(secondsText.Trim(), out var seconds) && seconds > 0 ? seconds : -1;

        var separator = label.IndexOf(ArtistTitleSeparator, StringComparison.Ordinal);
        if (separator > 0)
        {
            return (duration, label[..separator].Trim(), label[(separator + ArtistTitleSeparator.Length)..].Trim());
        }

        return (duration, string.Empty, label);
    }
}