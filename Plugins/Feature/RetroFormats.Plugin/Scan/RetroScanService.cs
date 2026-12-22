// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.Platforms;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Interfaces;
using Polycode.NostalgicPlayer.Kit.Streams;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Data.Repository;
using RetroFormats.Plugin.Engine;
using RetroFormats.Plugin.Events;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Search;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Scan;

internal sealed class RetroScanService(
    RetroAgentRegistry registry,
    IServiceScopeFactory serviceScopeFactory,
    IMediaPoolService mediaPoolService,
    IMemoryMessageBus messageBus,
    RetroSearchService searchService,
    RetroFormatsSettings settings,
    MediaScanSettings mediaScanSettings,
    ILogger<RetroScanService> logger)
{
    // Flush the staged tracks to disk and clear the change tracker this often (in files), so a full
    // HVSC ingest keeps a small tracked graph instead of accumulating ~58k entities for one final save.
    internal const int FlushInterval = 500;

    // How many files the walk reads at once — the user's Media Scan concurrency setting, resolved against
    // the current CPU (so a preset scales with the machine). Reading a module is CPU-bound and independent per
    // file — its own agent, loader and stream — which is what makes the concurrency safe; the database work it
    // feeds stays on one lane regardless. mediaScanSettings is the live singleton the host's
    // MediaScanSettingsCoordinator keeps current from MediaScanSettingsChangedEvent.
    internal int MaxParseConcurrency => MediaScanConcurrency.Resolve(mediaScanSettings);

    // The retro file extensions, exposed as this consumer's file-type filter for the scan coordinator.
    public IReadOnlySet<string> Extensions => registry.Extensions;

    // Opens the scan scope, loads the find-or-update caches and snapshots the pools, and returns the
    // session that carries that state. The caller (the coordinator, via the library) owns the returned
    // session and disposes it; the scope is freed even if the scan never completes. <paramref
    // name="buildIndex" /> re-indexes the newly-scanned collections on a full run; <paramref
    // name="onDisposed" /> runs when the session is disposed (the library clears its scanning flag).
    public async Task<RetroScanSession> BeginScanAsync(
        IReadOnlyCollection<MediaPoolId> scannedPoolIds,
        Func<CancellationToken, Task> buildIndex, Action onDisposed, CancellationToken ct)
    {
        var scope = ScanScope<RetroContext>.Open(serviceScopeFactory);
        try
        {
            var repo = scope.Services.GetRequiredService<RetroRepository>();
            var context = scope.Services.GetRequiredService<RetroContext>();

            // Bulk-ingest tuning: detect changes manually right before each flush rather than on every
            // Add, so a 58k-subsong scan doesn't re-scan a growing graph per entity.
            context.ChangeTracker.AutoDetectChangesEnabled = false;

            // Only the pools this run actually walks are in scope for pruning. A configured pool the
            // caller didn't select is excluded here, so its collections are never seen as "scanned but
            // untouched" and wrongly pruned — the bug that wiped the library on a single-pool scan.
            var pools = (await mediaPoolService.GetAllAsync())
                .Where(p => scannedPoolIds.Contains(p.Id))
                .ToList();

            // Fill the HVSC path from a scanned pool before any file is loaded, so this same run gets
            // song lengths and STIL — the SID worker reads HvscPath live per file (see SetBaseDir in
            // SidPlayWorker), so a value set here is picked up by every subsequent .sid load.
            TryAutoDetectHvsc(pools);

            var existing = await repo.GetAllCollectionsAsync(ct);
            var collectionCache = existing
                .GroupBy(c => (c.DirectoryPath, c.MediaPoolId))
                .ToDictionary(g => g.Key, g => g.First());

            // A pool with no track rows yet is a first scan, so we can skip the per-subsong existence
            // lookup for it entirely; pools that already have rows still need find-or-update.
            var poolsWithTracks = await repo.GetPoolIdsWithTracksAsync(ct);

            // One signature per already-scanned module, so the walk can skip re-parsing a file that hasn't
            // changed. Grouped defensively (all a file's subsongs share the signature, so DISTINCT already
            // collapses them, but a partially-written row must not throw on a duplicate key).
            var fileSignatures = (await repo.GetFileSignaturesInPoolsAsync(scannedPoolIds.ToHashSet(), ct))
                .GroupBy(s => (s.PoolId, s.FilePath))
                .ToDictionary(g => g.Key, g => g.First());

            // Some durations come from outside the file — SID lengths from the HVSC database, an .ay's
            // fallback length from a setting — so when one of those inputs changes, the stored durations are
            // stale while the files themselves are untouched, and the signature skip above would preserve
            // that forever. Forget the affected formats' signatures so the walk re-parses them this run.
            var staleFormats = ExternalDurationRefresh.StaleFormats(settings);
            if (ExternalDurationRefresh.DropSignatures(fileSignatures, staleFormats) is var refreshed and > 0)
            {
                logger.LogInformation(
                    "Retro: duration inputs changed for {Formats} — re-reading {Count} module(s)",
                    string.Join(", ", staleFormats), refreshed);
            }

            // A format that has since gained a ComputerPlatform member (SAP → Atari 800) left older rows
            // stamped Unknown; the signature skip never re-parses those untouched files, so correct the
            // stored machine directly here — cheap, idempotent, and independent of which files this run walks.
            var restamped = await repo.RestampResolvablePlatformsAsync(registry.PlatformForExtension, ct);
            if (restamped > 0)
            {
                logger.LogInformation("Retro: re-stamped the machine on {Count} track(s)", restamped);
            }

            // A beeper tune is a Spectrum, never a CPC; older detection tagged a few as Amstrad and the
            // signature skip won't re-parse them, so correct those stored rows directly (matches the fixed
            // AyMachineDetector invariant).
            var beeperCorrected = await repo.CorrectBeeperMachinesAsync(ct);
            if (beeperCorrected > 0)
            {
                logger.LogInformation(
                    "Retro: corrected {Count} beeper track(s) mis-tagged as Amstrad", beeperCorrected);
            }

            var state = new RetroScanState(collectionCache, fileSignatures, context, scope.UnitOfWork);

            // Only pools whose root exists on disk are in scope for collection pruning — including one
            // that is now empty (its stale collections must still be pruned). An unmounted/inaccessible
            // pool is left out so its untouched collections are never mistaken for "all deleted". A pool
            // with no retro files never reaches ConsumeAsync, so record the scanned set here, not per file.
            foreach (var pool in pools.Where(p => Directory.Exists(p.RootPath)))
            {
                state.ScannedPoolIds.Add(pool.Id);
            }

            return new RetroScanSession(
                this, scope, repo, state, pools, poolsWithTracks, messageBus, logger, buildIndex, onDisposed);
        }
        catch
        {
            await scope.DisposeAsync();
            throw;
        }
    }

    // Sets HvscPath from a scanned pool that carries the HVSC layout, but only when the current value is
    // blank or no longer a valid HVSC base — an explicit, working choice is never overwritten, while a
    // path left over from a moved/deleted collection self-heals. Silent: the settings field updating is
    // the only user-visible trace. Publishes the change so it persists and the editor/consumers stay in
    // sync; the write is on the scan's own flow, ahead of the file walk, so no in-flight handler races it.
    private void TryAutoDetectHvsc(IReadOnlyCollection<MediaPool> pools)
    {
        if (!string.IsNullOrWhiteSpace(settings.HvscPath) && HvscDetector.IsHvscBase(settings.HvscPath))
        {
            return;
        }

        var detected = HvscDetector.Detect(pools);
        if (detected is null || string.Equals(detected, settings.HvscPath, StringComparison.Ordinal))
        {
            return;
        }

        settings.HvscPath = detected;
        messageBus.PublishLatest(RetroSettingsChangedEvent.From(settings));
        logger.LogInformation("Retro: auto-detected HVSC at {Path}", detected);
    }

    // Records the duration inputs this run actually read against, so the next scan re-reads only when one
    // changes again. Called on completion rather than at the start: a cancelled scan never reached every
    // module, so the next run must still treat their durations as stale.
    internal void RecordDurationInputsScanned()
    {
        if (ExternalDurationRefresh.RecordScanned(settings))
        {
            messageBus.PublishLatest(RetroSettingsChangedEvent.From(settings));
        }
    }

    // Persist what's been staged since the last flush, then detach it so the tracked graph (and thus
    // the cost of the next DetectChanges) stays bounded. New collections are saved before they are
    // detached, so later tracks in the same directory still reference them by id from the cache.
    internal static async Task FlushAsync(RetroScanState state, CancellationToken ct)
    {
        var flushStart = Stopwatch.GetTimestamp();
        state.FilesSinceFlush = 0;
        state.Context.ChangeTracker.DetectChanges();
        await state.UnitOfWork.SaveChangesAsync(ct);
        state.Context.ChangeTracker.Clear();
        state.FlushMs += (long)Stopwatch.GetElapsedTime(flushStart).TotalMilliseconds;
    }

    // Returns the ids of the tracks it removed, so the caller can drop them from the search index once the
    // delete is committed.
    internal static async Task<List<TrackId>> RemoveOrphanedTracksAsync(RetroRepository repo,
        List<MediaPool> pools, CancellationToken ct)
    {
        // Only pools whose root exists on disk are reconciled. A track whose pool is gone from config
        // (removed, perhaps by mistake) or unmounted this scan is left alone — a config edit or an
        // ejected drive must not delete a library. Such a track can't be resolved to a path, so it won't
        // play until its pool returns; a future pass may surface these as offline rather than missing.
        var poolLookup = pools.Where(p => Directory.Exists(p.RootPath)).ToDictionary(p => p.Id);
        if (poolLookup.Count == 0)
        {
            return [];
        }

        // Find the orphans over a slim, untracked projection of just the on-disk pools rather than the whole
        // tracked library: a re-scan of a 150k-subsong collection otherwise materialises every track (and pays
        // DetectChanges over all of them at the save) merely to test each for existence. And because all of a
        // module's subsongs share one file, each distinct absolute path is stat'd once — roughly one File.Exists
        // per module, not per subsong — which is what kept a large re-scan sitting for minutes before it moved on.
        var candidates = await repo.GetLoudnessTracksInPoolsAsync(poolLookup.Keys.ToHashSet(), ct);
        var existenceByPath = new Dictionary<string, bool>(StringComparer.Ordinal);
        var orphanIds = new List<TrackId>();

        foreach (var track in candidates)
        {
            var pool = poolLookup[track.MediaPoolId!.Value];
            var absolutePath = Path.GetFullPath(pool.ToAbsolute(track.FilePath));
            if (!existenceByPath.TryGetValue(absolutePath, out var exists))
            {
                exists = File.Exists(absolutePath);
                existenceByPath[absolutePath] = exists;
            }

            if (!exists)
            {
                orphanIds.Add(track.Id);
            }
        }

        if (orphanIds.Count == 0)
        {
            return [];
        }

        // Track only the orphans to stage their deletion — a handful of rows, not the whole library.
        foreach (var track in await repo.GetTracksByIdsTrackedAsync(orphanIds, ct))
        {
            repo.RemoveTrack(track);
        }

        return orphanIds;
    }

    // Returns the ids of the collections it removed, so the caller can drop them (and their track docs)
    // from the search index once the delete is committed.
    internal static async Task<List<RetroCollectionId>> RemoveOrphanedCollectionsAsync(RetroRepository repo,
        RetroScanState state, CancellationToken ct)
    {
        var orphaned = await repo.GetOrphanedCollectionsAsync(state.ScannedPoolIds, state.TouchedCollectionIds, ct);
        repo.RemoveCollections(orphaned);
        return orphaned.Select(c => c.Id).ToList();
    }

    // Mirrors the committed DB prune in the search index. Run after the DB save (never before), so the
    // index only ever loses what the database actually dropped. The resumable index build only adds, so
    // without this a pruned collection/track keeps matching searches that then fail to hydrate.
    internal void RemoveFromSearchIndex(
        IReadOnlyCollection<RetroCollectionId> removedCollectionIds, IReadOnlyCollection<TrackId> removedTrackIds)
    {
        searchService.RemoveCollections(removedCollectionIds);
        searchService.RemoveTracks(removedTrackIds);
    }

    // Reads one module file into a RetroFileParse — the scan's parallel stage. Pure by construction: it stats
    // the file, checks it against the signatures loaded at scan start, and for a new or changed file runs the
    // emulator parse (and, for .ay, the replay-based machine/beeper detection). It touches no repository and
    // no RetroScanState field the walk mutates, which is what lets RetroScanSession read several files at once
    // while every database write stays on one lane. Null means the path resolved outside the pool — there is
    // nothing for the apply stage to do with it.
    internal RetroFileParse? ParseFile(MediaPool pool, string absolutePath, RetroScanState state,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var normalisedRoot = Path.GetFullPath(pool.RootPath).TrimEnd(Path.DirectorySeparatorChar) +
                             Path.DirectorySeparatorChar;
        if (!Path.GetFullPath(absolutePath).StartsWith(normalisedRoot, StringComparison.Ordinal))
        {
            return null;
        }

        var relativePath = pool.ToRelative(absolutePath);

        // One stat of the backing file (modified-ticks + size come from the same FileInfo). If it matches the
        // signature stored at the last scan the module is unchanged, so its titles/subsongs/durations are still
        // current and there is nothing to re-read — skip the emulator load entirely. The module is still on
        // disk, so the apply stage marks its collection touched to keep the orphan prune from dropping it. This
        // is what turns a full HVSC re-scan from minutes of re-parsing into a cheap stat-and-skip per file.
        var backingFile = new FileInfo(absolutePath);
        var modifiedTicks = backingFile.LastWriteTimeUtc.Ticks;
        var sizeBytes = backingFile.Length;
        if (state.FileSignatures.TryGetValue((pool.Id, relativePath), out var signature)
            && signature.ModifiedTicks == modifiedTicks
            && signature.SizeBytes == sizeBytes)
        {
            return new RetroFileParse(
                RetroParseOutcome.Unchanged, absolutePath, relativePath, modifiedTicks, sizeBytes)
            {
                UnchangedCollectionId = signature.CollectionId
            };
        }

        RetroFileParse Unreadable(string reason) =>
            new(RetroParseOutcome.Warning, absolutePath, relativePath, modifiedTicks, sizeBytes)
            {
                WarningReason = reason
            };

        // Every new or changed module is loaded and initialised through its emulator agent to read its title,
        // subsong count and per-subsong durations. Timed so the completion summary can show how much of a slow
        // scan is this CPU cost versus the DB.
        var parseStart = Stopwatch.GetTimestamp();

        var agent = registry.CreateAgent(absolutePath);
        if (agent is null)
        {
            logger.LogWarning("Retro: no agent for {Path}", absolutePath);
            return Unreadable("No player for this format");
        }

        using var loader = new SimpleLoader(absolutePath);
        using var fileStream = loader.OpenFile();
        var moduleStream = new ModuleStream(fileStream, false);
        var fileInfo = new PlayerFileInfo(absolutePath, moduleStream, loader);

        if (agent.Load(fileInfo, out var loadError) != AgentResult.Ok)
        {
            logger.LogWarning("Retro: Load() failed for {Path}: {Error}", absolutePath, loadError);
            return Unreadable($"Could not load: {loadError}".TrimEnd(':', ' '));
        }

        if (!agent.InitPlayer(out var initError))
        {
            logger.LogWarning("Retro: InitPlayer() failed for {Path}: {Error}", absolutePath, initError);
            return Unreadable($"Could not initialise: {initError}".TrimEnd(':', ' '));
        }

        var dummyChannels = new DirectPcmChannel[IChannel.MaxNumberOfChannels];
        for (var i = 0; i < dummyChannels.Length; i++)
        {
            dummyChannels[i] = new DirectPcmChannel();
        }

        agent.VirtualChannels = dummyChannels;

        DurationInfo[]? durationInfo = null;
        if (agent is IDuration durationAgent)
        {
            durationInfo = durationAgent.CalculateDuration();
        }

        var subsongCount = durationInfo?.Length ?? agent.SubSongs?.Number ?? 1;
        if (subsongCount == 0)
        {
            logger.LogWarning("Retro: subsong count is 0 for {Path}, skipping", absolutePath);
            agent.CleanupPlayer();
            return Unreadable("No playable subsongs");
        }

        var baseName = string.IsNullOrWhiteSpace(agent.Title)
            ? Path.GetFileNameWithoutExtension(absolutePath)
            : agent.Title;

        var subsongNames = new string[subsongCount];
        var durations = new TimeSpan[subsongCount];
        for (var i = 0; i < subsongCount; i++)
        {
            // Untitled subsongs (the common case for SID tunes) take the parent tune's name — its
            // embedded title, or the file name when it has none — disambiguated by the row's subsong
            // number in the UI, rather than a generic "Subtune" placeholder.
            var title = subsongCount > 1 ? agent.SubSongs?.GetSongTitle(i) : null;
            subsongNames[i] = title.OrFallback(baseName);
            durations[i] = durationInfo != null && i < durationInfo.Length
                ? durationInfo[i].TotalTime
                : TimeSpan.Zero;
        }

        agent.CleanupPlayer();

        // The target machine is a property of the file, so resolve it once for all its subsongs. Fixed for
        // every format bar .ay, whose Spectrum-vs-CPC split lives only in the replay code — for those, run a
        // bounded replay to detect it (the file is tiny; only .ay pays this, once, here at scan). The same
        // replay also tells us, per subsong, which are beeper rather than AY (one .ay can hold both), badged
        // "BEEPER" instead of "AY". An AY-chip subsong resolves in a frame or two, but a beeper or silent one
        // runs the full cap — seconds on some tunes, which is what makes reading files in parallel worth it.
        var platform = registry.PlatformForExtension(absolutePath);
        var beeperBySubsong = ImmutableArray<bool>.Empty;
        var extension = Path.GetExtension(absolutePath);
        if (platform == ComputerPlatform.Unknown && extension.Equals(".ay", StringComparison.OrdinalIgnoreCase))
        {
            var ayDetection = AyMachineDetector.Detect(File.ReadAllBytes(absolutePath));
            beeperBySubsong = [..ayDetection.BeeperBySubsong];
            platform = ayDetection.Machine switch
            {
                AyTargetMachine.Cpc => ComputerPlatform.AmstradCpc,
                // Spectrum, or a valid .ay we couldn't classify — default to the far more common Spectrum.
                _ => ComputerPlatform.ZxSpectrum
            };
        }
        else if (extension.Equals(".psg", StringComparison.OrdinalIgnoreCase))
        {
            // A .psg holds no replay code, so there is nothing to detect — but its writer may have stamped
            // the machine in the header's reserved bytes, and a file that says so outranks the extension's
            // fallback stamp. Header only: no replay, no parse.
            platform = PsgMachineDetector.Detect(ReadHeader(absolutePath)) switch
            {
                AyTargetMachine.Cpc => ComputerPlatform.AmstradCpc,
                AyTargetMachine.Spectrum => ComputerPlatform.ZxSpectrum,
                _ => platform // unmarked: keep the extension's fallback
            };
        }

        return new RetroFileParse(
            RetroParseOutcome.Parsed, absolutePath, relativePath, modifiedTicks, sizeBytes)
        {
            BaseName = baseName,
            SubsongNames = [..subsongNames],
            Durations = [..durations],
            Platform = platform,
            BeeperBySubsong = beeperBySubsong,
            DateAdded = File.GetCreationTime(absolutePath),
            ParseMs = (long)Stopwatch.GetElapsedTime(parseStart).TotalMilliseconds
        };
    }

    // The first bytes of a file, for a header-only check. A .psg is read for its machine marker alone, so
    // there is no reason to pull a whole dump into memory the way the .ay detector (which replays it) must.
    private static byte[] ReadHeader(string path, int bytes = 16)
    {
        using var stream = File.OpenRead(path);
        var header = new byte[bytes];
        var read = stream.ReadAtLeast(header, bytes, false);
        return read == bytes ? header : header[..read];
    }

    // Stages one already-read module into the database — the scan's serial stage. Everything here touches the
    // repository, the change tracker or the shared RetroScanState, so it runs on one lane and in file order
    // however many files were read in parallel to feed it.
    internal async Task ApplyParsedFileAsync(RetroRepository repo, MediaPool pool, RetroFileParse parse,
        RetroScanState state, CancellationToken ct)
    {
        if (parse.Outcome == RetroParseOutcome.Unchanged)
        {
            // The module is still on disk, so keep its collection out of the orphan prune.
            if (parse.UnchangedCollectionId is { } unchangedCollectionId)
            {
                state.TouchedCollectionIds.Add(unchangedCollectionId);
            }

            return;
        }

        if (parse.Outcome == RetroParseOutcome.Warning)
        {
            PublishScanWarning(
                pool, parse.AbsolutePath, parse.RelativePath, parse.WarningReason ?? "Could not be read", state);
            return;
        }

        state.ParseMs += parse.ParseMs;
        state.FilesParsed++;

        var collection = GetOrCreateCollection(repo, pool, parse.RelativePath, state);

        // Tracks whether this file added or genuinely altered a subsong (fileChanged), and whether any of its
        // subsongs already existed (fileExisted), so the module surfaces as one found-list row — Added for a
        // brand-new file, Updated for a pre-existing one the scan changed. Compared in-memory (not via the
        // change tracker) because the batch flush clears the tracker mid-scan.
        var fileChanged = false;
        var fileExisted = false;

        for (var i = 0; i < parse.SubsongNames.Length; i++)
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            var duration = parse.Durations[i];
            var name = parse.SubsongNames[i];

            // Per-subsong: one .ay can mix AY and beeper tunes, and each subsong is its own row/badge.
            var isBeeper = parse.IsBeeper(i);

            // First scan of this pool: nothing to find, so skip the per-subsong SELECT and just add. On a
            // re-scan this SELECT runs once per subsong; timed so the summary shows its share of the cost.
            RetroTrack? existing = null;
            if (!state.SkipFindForCurrentPool)
            {
                var findStart = Stopwatch.GetTimestamp();
                existing = await repo.FindTrackAsync(pool.Id, parse.RelativePath, i, ct);
                state.FindMs += (long)Stopwatch.GetElapsedTime(findStart).TotalMilliseconds;
            }

            if (existing is null)
            {
                repo.AddTrack(new RetroTrack(parse.RelativePath)
                {
                    Name = name,
                    Index = i + 1,
                    SubsongIndex = i,
                    Duration = duration,
                    MediaPoolId = pool.Id,
                    DateAdded = parse.DateAdded,
                    CollectionId = collection.Id,
                    Platform = parse.Platform,
                    IsBeeper = isBeeper,
                    FileModifiedTicks = parse.ModifiedTicks,
                    FileSizeBytes = parse.SizeBytes
                });
                fileChanged = true;
            }
            else
            {
                fileExisted = true;
                if (existing.Name != name || existing.Duration != duration)
                {
                    fileChanged = true;
                }

                existing.Name = name;
                existing.Duration = duration;
                existing.MediaPoolId = pool.Id;
                existing.CollectionId = collection.Id;
                // Assigned unconditionally so a rescan back-fills the platform onto rows that pre-date it,
                // without counting as a user-visible collection change.
                existing.Platform = parse.Platform;
                existing.IsBeeper = isBeeper;
                // Refresh the signature so the next scan recognises this now-current file and skips it. Set on
                // every subsong (we only reach here because the file was new or changed), back-filling legacy
                // rows that had no signature.
                existing.FileModifiedTicks = parse.ModifiedTicks;
                existing.FileSizeBytes = parse.SizeBytes;
            }
        }

        // Surface this module as its own found-list row — one row per file, not per collection — matching the
        // album scanner's per-file rows. A file nothing changed in yields no row, so a clean re-scan stays
        // silent (an unchanged file is already skipped by the signature check before it is ever parsed).
        if (RetroScanFoundRow.For(
                MediaLibraryIds.RetroMediaLibraryId, pool.Id, parse.BaseName, collection.Name,
                parse.RelativePath, fileExisted, fileChanged) is { } found)
        {
            messageBus.Publish(found);
            state.FoundItemCount++;
        }
    }

    // Surfaces a file the scan could not turn into any track as an amber Warning row in the scan hub, and
    // counts it, so a "no agent" / load failure is visible to the user rather than buried in the log. A skip
    // is non-fatal (the rest of the scan is unaffected), so it warns rather than reads as a failure. The reason
    // is short (it reads in the row's subtitle). One row per file, keyed on the file's own relative path.
    private void PublishScanWarning(MediaPool pool, string absolutePath, string relativePath, string reason,
        RetroScanState state)
    {
        messageBus.Publish(RetroScanFoundRow.Warning(
            MediaLibraryIds.RetroMediaLibraryId, pool.Id, Path.GetFileName(absolutePath), reason, relativePath));
        state.WarnedItemCount++;
    }

    private RetroCollection GetOrCreateCollection(RetroRepository repo, MediaPool pool,
        string relativePath, RetroScanState state)
    {
        var rawDir = Path.GetDirectoryName(relativePath) ?? string.Empty;
        var dirPath = rawDir.Replace('\\', '/');
        var key = (dirPath, (MediaPoolId?)pool.Id);

        if (!state.CollectionCache.TryGetValue(key, out var collection))
        {
            var name = string.IsNullOrEmpty(dirPath)
                ? pool.Name
                : dirPath.Split('/', StringSplitOptions.RemoveEmptyEntries).Last();
            collection = new RetroCollection
            {
                Name = name,
                DirectoryPath = dirPath,
                MediaPoolId = pool.Id
            };
            repo.AddCollection(collection);
            state.CollectionCache[key] = collection;
        }

        state.TouchedCollectionIds.Add(collection.Id);
        return collection;
    }

    // Streams track-less grid summaries (no pool lookup needed — summaries carry no file paths).
    public async IAsyncEnumerable<RetroCollectionSummary> StreamCollectionSummariesAsync(
        int minSubsongDurationSeconds,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<RetroRepository>();

        await foreach (var summary in repo
                           .GetAllCollectionSummariesAsyncEnumerable(minSubsongDurationSeconds)
                           .WithCancellation(ct))
        {
            yield return summary;
        }
    }

    // Hydrates one collection on open: loads its tracks, resolves paths to absolute via the pool, and
    // applies the same ordering + min-duration filter the old load-everything path did per collection.
    // exemptTrackId, when set, is kept in the result regardless of the minimum-duration filter. The
    // open path passes the currently-playing subsong so a live filter change can never drop the track
    // under the user's feet — it stays visible (and the playing snapshot stays consistent) until the
    // track changes, after which it is filtered like any other.
    public async Task<RetroCollection?> LoadCollectionWithTracksAsync(RetroCollectionId id,
        IReadOnlyDictionary<MediaPoolId, MediaPool> pools, int minSubsongDurationSeconds = 0,
        TrackId? exemptTrackId = null)
    {
        using var scope = serviceScopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<RetroRepository>();

        var collection = await repo.GetCollectionWithTracksAsync(id);
        if (collection is null)
        {
            return null;
        }

        if (collection.MediaPoolId.HasValue && pools.TryGetValue(collection.MediaPoolId.Value, out var pool))
        {
            foreach (var track in collection.Tracks)
            {
                track.FilePath = pool.ToAbsolute(track.FilePath);
            }
        }

        var minDuration = minSubsongDurationSeconds > 0
            ? TimeSpan.FromSeconds(minSubsongDurationSeconds)
            : TimeSpan.Zero;

        var ordered = collection.Tracks.OrderBy(t => t.Index).ThenBy(t => t.SubsongIndex);
        collection.Tracks = minDuration > TimeSpan.Zero
            ?
            [
                .. ordered.Where(t =>
                    t.Duration == TimeSpan.Zero || t.Duration >= minDuration || t.Id == exemptTrackId)
            ]
            : [.. ordered];

        return collection;
    }
}