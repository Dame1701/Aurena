// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Text;

namespace AudioTransformation.Plugin.Workflow;

/// <summary>
///     Renders export entries as extended-M3U (<c>.m3u8</c>) text — the one playlist format every mainstream
///     player reads (VLC, foobar2000, Plex, car head units). Each track is an <c>#EXTINF</c> line (length +
///     display title) followed by its file path. Pure and filesystem-free so the exact bytes are unit-testable;
///     the node owns writing them.
/// </summary>
internal static class M3uPlaylistFormatter
{
    // LF, not the platform newline: an .m3u8 is a portable document that may be read on a different OS than the
    // one that wrote it, and every player accepts LF.
    private const string LineEnding = "\n";

    public static string Build(ImmutableArray<PlaylistFileEntry> entries)
    {
        var builder = new StringBuilder();
        builder.Append("#EXTM3U").Append(LineEnding);

        foreach (var entry in entries)
        {
            // -1 is the M3U convention for an unknown length; a produced tune can reach here without one.
            var duration = entry.DurationSeconds > 0 ? entry.DurationSeconds : -1;
            builder.Append("#EXTINF:").Append(duration).Append(',')
                .Append(Flatten(entry.Title)).Append(LineEnding);
            builder.Append(Flatten(entry.RelativePath)).Append(LineEnding);
        }

        return builder.ToString();
    }

    // A title or file name is user/tag text; a stray newline in it would forge an extra playlist line, so any
    // line break is flattened to a space before it is written.
    private static string Flatten(string value) =>
        value.Replace("\r", " ").Replace("\n", " ");
}