// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using Aurena.Workflow.Abstractions;

namespace AudioTransformation.Plugin.Workflow;

/// <summary>
///     Template for the <c>zip-bundle</c> node: the <c>.zip</c> to write and the exact files that go in it, each
///     with the name it takes inside the archive (docs/workflow-engine-plan.md §12.6). Runs last in an export,
///     after the audio and any playlist are in place, and bundles <b>only the files this export produced</b> —
///     an explicit list rather than "zip the folder", so it can never sweep in an unrelated file that already
///     sat in the destination.
///     <para>
///         Bundling is a transport convenience (one file to hand over), not a playable format — no player reads
///         a zip as a playlist, so the recipient extracts first. It is produced <i>alongside</i> the loose files,
///         never in place of them, so the export is never left with only an archive. Internal and beside its
///         node: export owns this end to end (§17.4).
///     </para>
/// </summary>
internal sealed record ZipBundleNodeParameters(
    string ZipFilePath,
    ImmutableArray<ZipBundleEntry> Entries) : IWorkflowNodeParameters;

/// <summary>
///     One file to place in the bundle: where it is on disk now, and the path it takes inside the archive.
/// </summary>
/// <param name="SourcePath">The absolute path of an already-exported file (a media file or the playlist).</param>
/// <param name="EntryName">
///     The archive-relative path, forward-slashed and rooted at a folder named after the collection, so
///     extracting the zip yields a tidy self-contained folder in which the playlist's relative paths resolve.
/// </param>
internal readonly record struct ZipBundleEntry(string SourcePath, string EntryName);