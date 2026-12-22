// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Models = Albums.Plugin.Data.Models;

namespace Albums.Plugin.MediaScan;

/// <summary>
///     Streams scan progress out of <see cref="TrackScanService" /> to the central scan hub. Passed
///     only by the full-library walk (<c>AlbumMediaLibrary.ScanItems</c>); the rescan / rip / merge
///     paths share the same scanner but pass <c>null</c>, so they never emit hub progress.
///     <para>
///         <see cref="OnFileProcessed" /> ticks the numeric progress bar once per file. <see cref="OnTrackFound" />
///         surfaces a found-list row per <em>changed track</em> (added or genuinely updated) — carrying the track
///         and its album — so the Scan tab lists individual files as they are found, matching the loudness pass's
///         per-file granularity. An unchanged file the re-scan skips reports neither.
///     </para>
/// </summary>
internal sealed record ScanProgressReporter(
    Action OnFileProcessed,
    Action<Models.Album, Models.AlbumTrack, MediaScanItemStatus> OnTrackFound);