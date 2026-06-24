// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.MediaLibrary;
using Models = Album.Plugin.Data.Models;

namespace Album.Plugin.MediaScan;

/// <summary>
///     Streams scan progress out of <see cref="TrackScanService" /> to the central scan hub. Passed
///     only by the full-library walk (<c>AlbumMediaLibrary.ScanItems</c>); the rescan / rip / merge
///     paths share the same scanner but pass <c>null</c>, so they never emit hub progress.
/// </summary>
internal sealed record ScanProgressReporter(
    Action OnFileProcessed,
    Action<Models.Album, MediaScanItemStatus> OnItemFound);
