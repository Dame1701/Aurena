// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.TypedIds;

namespace AudioTransformation.Plugin.Export;

/// <summary>
///     What the export dialog hands back once the user submits: the <see cref="ExportCollectionOptions" /> (how
///     to export) together with the track ids that survived any pruning in the file list (what to export). The
///     submitter narrows the collection to exactly these, so removing a row in the dialog drops it from both the
///     copied media and the written playlist.
/// </summary>
internal sealed record ExportDialogResult(
    ExportCollectionOptions Options,
    IReadOnlyList<TrackId> TrackIds);