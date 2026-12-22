// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI.Icons;

namespace Aurena.UI;

/// <summary>
///     One unit of work handed to a consumer: the pool and directory being scanned, plus every file
///     in that directory the consumer claims. A consumer that aggregates the folder reads them as a
///     whole (the album library builds one album from it); one that treats them independently loops,
///     and is free to do so in parallel (the retro library).
/// </summary>
public sealed record ScanUnit(MediaPool Pool, string Directory, IReadOnlyList<string> Files);

/// <summary>
///     A plugin's hook into the central scan. The coordinator walks every media pool's directory
///     tree exactly once and, per directory, hands each consumer the files it claims (via
///     <see cref="FileExtensions" />) as one <see cref="ScanUnit" />. The consumer
///     keeps its own scope, persistence cadence, and post-scan work — only the file walk, the total,
///     and progress are centralised. A future scanning plugin joins the unified Scan tab simply by
///     registering one of these.
/// </summary>
public interface IMediaScanConsumer
{
    MediaLibraryId Id { get; }

    /// <summary>The display name for this source's found-rows and tally (e.g. "Retro Collections").</summary>
    string Label { get; }

    /// <summary>
    ///     The owning plugin's tab name — matches its <c>MediaPluginViewModel.PluginName</c> and the
    ///     <c>Shell:PluginTabOrder</c> setting, so the Scan hub can order the per-source tallies to
    ///     match the plugin tab order. (Kept separate from <see cref="Label" />, which is a display
    ///     string and may differ.)
    /// </summary>
    string PluginName { get; }

    IconDescriptor Icon { get; }

    /// <summary>File extensions this consumer claims, lower-case and without the leading dot.</summary>
    IReadOnlySet<string> FileExtensions { get; }

    /// <summary>
    ///     Opens the scope / loads caches / tunes the change tracker, and returns the session that
    ///     carries that per-scan state. The coordinator owns the returned session for the whole run and
    ///     disposes it in a <c>finally</c>, so the consumer's scope is freed even if the walk faults or
    ///     <see cref="IMediaScanSession.CompleteScanAsync" /> is never reached.
    ///     <para>
    ///         <paramref name="scannedPoolIds" /> is the set of pools this run will actually walk — the
    ///         caller's selection, narrowed to those whose root exists on disk. A consumer <b>must</b>
    ///         scope its orphan pruning to these: a configured pool absent from this set was not scanned,
    ///         so its items were never offered for matching and must be left untouched — never mistaken
    ///         for "everything deleted". Pruning all pools on a partial scan silently wipes the libraries
    ///         of every pool the user didn't select.
    ///     </para>
    /// </summary>
    Task<IMediaScanSession> BeginScanAsync(IReadOnlyCollection<MediaPoolId> scannedPoolIds, CancellationToken ct);
}

/// <summary>
///     The per-scan state a consumer opens in <see cref="IMediaScanConsumer.BeginScanAsync" /> — its
///     DI scope, repository, unit of work, and accumulated results. The coordinator drives one session
///     per consumer through the walk and disposes it once the run ends, which is what makes the scope's
///     lifetime structurally bounded rather than convention-bound.
/// </summary>
public interface IMediaScanSession : IAsyncDisposable
{
    /// <summary>Process one unit; report one tick of <paramref name="progress" /> per file handled.</summary>
    Task ConsumeAsync(ScanUnit unit, IProgress<int> progress, CancellationToken ct);

    /// <summary>Flush, prune orphans, save, and run any post-scan work; always called once per run.</summary>
    Task CompleteScanAsync(CancellationToken ct);
}

/// <summary>
///     A session that does nothing — returned by a consumer that opts out of a run (e.g. its index is
///     mid-rebuild), so the coordinator can drive and dispose it uniformly without a null check.
/// </summary>
public sealed class NoOpMediaScanSession : IMediaScanSession
{
    public static readonly NoOpMediaScanSession Instance = new();

    private NoOpMediaScanSession()
    {
    }

    public Task ConsumeAsync(ScanUnit unit, IProgress<int> progress, CancellationToken ct)
        => Task.CompletedTask;

    public Task CompleteScanAsync(CancellationToken ct)
        => Task.CompletedTask;

    public ValueTask DisposeAsync()
        => ValueTask.CompletedTask;
}