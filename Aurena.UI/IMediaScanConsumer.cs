// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI.Icons;

namespace Aurena.UI;

/// <summary>
///     How a consumer wants the scan coordinator to feed it the files it claims in a directory.
///     <see cref="ByDirectory" /> hands over the whole directory's claimed files in one call (the
///     album library aggregates a folder into one album); <see cref="ByFile" /> hands over one file
///     per call (the retro library loads each module independently).
/// </summary>
public enum ScanMode
{
    ByDirectory,
    ByFile
}

/// <summary>
///     One unit of work handed to a consumer: the pool and directory being scanned, plus the files
///     in that directory the consumer claims. In <see cref="ScanMode.ByFile" /> mode
///     <see cref="Files" /> holds exactly one file.
/// </summary>
public sealed record ScanUnit(MediaPool Pool, string Directory, IReadOnlyList<string> Files);

/// <summary>
///     A plugin's hook into the central scan. The coordinator walks every media pool's directory
///     tree exactly once and, per directory, hands each consumer the files it claims (via
///     <see cref="FileExtensions" />) in the shape its <see cref="Mode" /> asks for. The consumer
///     keeps its own scope, persistence cadence, and post-scan work — only the file walk, the total,
///     and progress are centralised. A future scanning plugin joins the unified Scan tab simply by
///     registering one of these.
/// </summary>
public interface IMediaScanConsumer
{
    MediaLibraryId Id { get; }

    /// <summary>The display name for this source's found-rows and tally (e.g. "Retro Tracks").</summary>
    string Label { get; }

    /// <summary>
    ///     The owning plugin's tab name — matches its <c>MediaPluginViewModel.PluginName</c> and the
    ///     <c>Shell:PluginTabOrder</c> setting, so the Scan hub can order the per-source tallies to
    ///     match the plugin tab order. (Kept separate from <see cref="Label" />, which is a display
    ///     string and may differ.)
    /// </summary>
    string PluginName { get; }

    IconDescriptor Icon { get; }
    ScanMode Mode { get; }

    /// <summary>File extensions this consumer claims, lower-case and without the leading dot.</summary>
    IReadOnlySet<string> FileExtensions { get; }

    /// <summary>Open the scope / load caches / tune the change tracker for a scan run.</summary>
    Task BeginScanAsync(CancellationToken ct);

    /// <summary>Process one unit; report one tick of <paramref name="progress" /> per file handled.</summary>
    Task ConsumeAsync(ScanUnit unit, IProgress<int> progress, CancellationToken ct);

    /// <summary>Flush, prune orphans, save, and run any post-scan work; always called once per run.</summary>
    Task CompleteScanAsync(CancellationToken ct);
}
