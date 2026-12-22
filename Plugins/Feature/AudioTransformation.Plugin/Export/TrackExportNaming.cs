// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;

namespace AudioTransformation.Plugin.Export;

/// <summary>
///     The one rule for what an exported track's file is called, shared by the export dialog's preview and the
///     workflow that writes the files, so the preview cannot drift from what lands on disk.
/// </summary>
internal static class TrackExportNaming
{
    /// <summary>
    ///     Names an exported file from the database entry rather than the source file, because the database holds
    ///     the authoritative metadata: a library still full of <c>track01.mp3</c> should not export that way.
    ///     <para>
    ///         The number is the track's <b>position in this export</b>, not its own track number: a playlist draws
    ///         from many albums, so track numbers collide there while positions cannot, which also makes the names
    ///         unique by construction.
    ///     </para>
    /// </summary>
    /// <param name="track">The track being exported.</param>
    /// <param name="position">Its one-based position in the export.</param>
    /// <param name="encodedExtension">The encoding profile's extension, or null when keeping the original format.</param>
    /// <param name="sourcePath">The file being exported, whose own extension is kept when nothing is encoded.</param>
    public static string ExportFileName(this ITrack track, int position, string? encodedExtension, string sourcePath) =>
        FileUtilities.FormatTrackFileName(
            position, track.Name, encodedExtension ?? Path.GetExtension(sourcePath).TrimStart('.'));
}
