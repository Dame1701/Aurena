// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Workflow.Abstractions;

namespace AudioTransformation.Plugin.Workflow;

/// <summary>
///     Template for the <c>write-playlist</c> node: the <c>.m3u8</c> to write and the ordered entries that go in
///     it. Runs last in an export, once the copy/encode node has put the audio files in place, so a music player
///     opening the folder finds a manifest that ties the exported tracks together (docs/workflow-engine-plan.md
///     §12.6). One M3U8 with relative paths is the de-facto interchange format every mainstream player reads;
///     the list is small (a collection's worth of tracks) so it lives directly in the persisted parameters, like
///     the encode node's own file list.
///     <para>
///         Internal, and beside its node: export owns this end to end (§17.4), and nothing in the engine names a
///         playlist. Each entry carries only display facts already known at submit — no domain object graph — so
///         the node re-runs cold from JSON alone.
///     </para>
/// </summary>
internal sealed record WritePlaylistFileNodeParameters(
    string PlaylistFilePath,
    ImmutableArray<PlaylistFileEntry> Entries) : IWorkflowNodeParameters;

/// <summary>
///     One line of the exported playlist: the audio file's path <b>relative to the playlist</b> (both land in
///     the same folder, so this is just the file name), and the <c>#EXTINF</c> facts — length and a display
///     title. Relative rather than absolute so the exported folder is portable: unzip it anywhere and the paths
///     still resolve.
/// </summary>
/// <param name="RelativePath">The audio file name, resolved against the playlist's own folder.</param>
/// <param name="DurationSeconds">Whole seconds for <c>#EXTINF</c>; a non-positive value is written as -1 (unknown).</param>
/// <param name="Title">The <c>#EXTINF</c> display title — "Artist - Track" when an artist is known, else the track.</param>
internal readonly record struct PlaylistFileEntry(string RelativePath, int DurationSeconds, string Title);