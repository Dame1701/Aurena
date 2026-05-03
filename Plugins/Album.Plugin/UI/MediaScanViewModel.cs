// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Album.Plugin.Repository;
using Album.Plugin.Services;
using Album.Plugin.Settings;
using Audora.Core.Events;
using Audora.Core.MediaLibrary;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Audora.Core.Services;
using Audora.Core.TypedIds;
using Audora.UI;
using Audora.UI.Icons;
using Avalonia.Threading;
using Material.Icons;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ReactiveUI;
using File = TagLib.File;

namespace Album.Plugin.UI;

public class MediaScanViewModel : MediaPluginViewModel
{
    // Only process AcoustID candidates above this score.
    private const double MinCandidateScore = 0.4;

    // Cap the number of MB recording lookups per file.
    private const int MaxCandidates = 3;

    // Only trigger the tag-based fallback when confidence is genuinely poor.
    private const double TagFallbackThreshold = 0.5;
    private readonly AlbumAssemblyService _assemblyService;
    private readonly FingerprintService _fingerprintService;
    private readonly ILogger<MediaScanViewModel> _logger;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly MediaScanSettings _settings;
    private CancellationTokenSource? _scanCts;

    public MediaScanViewModel(
        FingerprintService fingerprintService,
        AlbumAssemblyService assemblyService,
        IMediaPoolService mediaPoolService,
        IServiceScopeFactory scopeFactory,
        IMemoryMessageBus messageBus,
        MediaScanSettings settings,
        ILogger<MediaScanViewModel> logger)
    {
        _fingerprintService = fingerprintService;
        _assemblyService = assemblyService;
        _mediaPoolService = mediaPoolService;
        _scopeFactory = scopeFactory;
        _messageBus = messageBus;
        _settings = settings;
        _logger = logger;

        var notScanning = this.WhenAnyValue(x => x.IsScanning, s => !s);
        ApplyAllPendingCommand = ReactiveCommand.CreateFromTask(ApplyAllPendingAsync, notScanning);
        CancelScanCommand = ReactiveCommand.Create(CancelScan,
            this.WhenAnyValue(x => x.IsScanning));
        StartLibraryScanCommand = ReactiveCommand.Create(StartLibraryScan,
            this.WhenAnyValue(x => x.IsScanning, scanning => !scanning));
    }

    public override IconDescriptor Icon => MaterialIconKind.FolderMusic;
    public override string FriendlyName => "Media Management";
    public override string PluginName => "Albums";

    public bool HasApiKey => !string.IsNullOrWhiteSpace(_settings.AcoustIdApiKey);

    public bool ForceRescan
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ObservableCollection<MediaScanResultItemViewModel> Results { get; } = [];

    public bool IsScanning
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int Total
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int Processed
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int Matched
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int LowConfidenceCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int FailedCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int PendingCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int SweepPendingCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsSweeping
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string SweepStatusMessage
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public ReactiveCommand<Unit, Unit> StartLibraryScanCommand { get; }
    public ReactiveCommand<Unit, Unit> ApplyAllPendingCommand { get; }
    public ReactiveCommand<Unit, Unit> CancelScanCommand { get; }

    public override void PerformSearch(string searchTerms)
    {
    }

    protected override void ScanForMedia()
    {
    }

    protected override void SortByAlbum()
    {
    }

    protected override void SortByArtist()
    {
    }

    protected override void SortByYear()
    {
    }

    protected override void SortByDateAdded()
    {
    }

    private void StartLibraryScan()
    {
        _ = Task.Run(RunLibraryScanAsync);
    }

    public void StartAlbumScan(string albumPath, AlbumId albumId, bool forceRescan = false)
    {
        _ = Task.Run(async () =>
        {
            var files = CollectAudioFiles(albumPath)
                .Select(f => (Pool: (MediaPoolItem)null!, Path: f))
                .ToList();
            await RunScanAsync(files, forceRescan);
            _messageBus.Publish(new AlbumReindexRequestEvent(albumId));
        });
    }

    // Entry point for scanning an explicit collection of tracks — used by per-album
    // re-scan and any future feature that wants to show fingerprint results for review.
    public void ScanTracks(IReadOnlyList<string> absolutePaths, MediaPoolItem? pool = null,
        bool forceRescan = false, AlbumId? albumId = null)
    {
        _ = Task.Run(async () =>
        {
            var files = absolutePaths
                .Select(f => (Pool: pool!, Path: f))
                .ToList();
            await RunScanAsync(files, forceRescan);
            if (albumId.HasValue)
            {
                _messageBus.Publish(new AlbumReindexRequestEvent(albumId.Value));
            }
        });
    }

    private async Task RunLibraryScanAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        var validPools = pools.Where(p => Directory.Exists(p.RootPath)).ToList();

        var files = validPools
            .SelectMany(p => CollectAudioFiles(p.RootPath).Select(f => (Pool: p, Path: f)))
            .ToList();

        await RunScanAsync(files);

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            IsSweeping = true;
            SweepStatusMessage = "Clearing albums for fresh assembly...";
        });
        await _assemblyService.ClearAlbumsAsync();

        await Dispatcher.UIThread.InvokeAsync(() => SweepStatusMessage = "Starting album assembly...");

        var progress = new Progress<string>(msg =>
            Dispatcher.UIThread.Post(() => SweepStatusMessage = msg));

        var partials = await _assemblyService.RunSweepAsync(progress, CancellationToken.None);

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            IsSweeping = false;
            SweepPendingCount = partials.Count;
            SweepStatusMessage = partials.Count == 0
                ? "Album assembly complete."
                : $"Album assembly complete — {partials.Count} group(s) need review.";
        });

        _messageBus.Publish(new MediaLibraryRequestItemsEvent(MediaLibraryIds.AlbumMediaLibraryId));
    }

    private async Task RunScanAsync(IReadOnlyList<(MediaPoolItem Pool, string Path)> files, bool forceRescan = false)
    {
        CancelScan();
        _fingerprintService.ClearSessionCache();
        _scanCts = new CancellationTokenSource();
        var ct = _scanCts.Token;

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            Results.Clear();
            Total = files.Count;
            Processed = 0;
            Matched = 0;
            LowConfidenceCount = 0;
            FailedCount = 0;
            PendingCount = 0;
            SweepPendingCount = 0;
            IsScanning = true;
        });

        try
        {
            var semaphore = new SemaphoreSlim(_settings.ScanParallelism);
            var tasks = files.Select(async entry =>
            {
                await semaphore.WaitAsync(ct);
                try
                {
                    await ProcessFileAsync(entry.Path, entry.Pool, forceRescan, ct);
                }
                finally
                {
                    semaphore.Release();
                }
            });

            await Task.WhenAll(tasks);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Media scan cancelled");
        }
        finally
        {
            await Dispatcher.UIThread.InvokeAsync(() => IsScanning = false);
        }
    }

    private async Task ProcessFileAsync(string filePath, MediaPoolItem? pool, bool forceRescan, CancellationToken ct)
    {
        var tags = ReadCurrentTags(filePath);
        var item = new MediaScanResultItemViewModel(filePath, tags.Title, tags.Artist, ApplyItemAsync, RejectItem);
        await Dispatcher.UIThread.InvokeAsync(() => Results.Add(item));

        var recording = !ForceRescan && !forceRescan ? await TryLoadFromSidecarAsync(filePath) : null;

        // Discard a stale sidecar that strongly disagrees with the file's current tags.
        if (recording is not null &&
            AdjustedConfidence(recording, tags.Title, tags.Artist) < TagFallbackThreshold)
        {
            recording = null;
        }

        if (recording is null)
        {
            recording = HasSufficientTags(tags)
                ? await TagBasedLookupAsync(filePath, tags, ct)
                : await FingerprintAndLookupAsync(filePath, tags, item, ct);
        }

        if (recording is null)
        {
            return;
        }

        if (pool is not null)
        {
            await UpsertTrackAsync(filePath, pool, recording, tags);
        }

        _messageBus.Publish(new TrackFingerprintedEvent(filePath, recording.MbRecordingId));

        var confident = recording.Confidence >= _settings.MinimumConfidence;
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            item.Match = recording;
            item.Status = confident ? MediaScanItemStatus.Applied : MediaScanItemStatus.LowConfidence;
            Processed++;
            if (confident)
            {
                Matched++;
            }
            else
            {
                LowConfidenceCount++;
                PendingCount++;
            }
        });
    }

    // Tags are sufficient when we have at least title + artist, or an existing MB recording ID
    // that lets us do a direct lookup.
    private static bool HasSufficientTags(TagData tags)
    {
        return !string.IsNullOrEmpty(tags.MbRecordingId) ||
               (!string.IsNullOrWhiteSpace(tags.Title) && !string.IsNullOrWhiteSpace(tags.Artist));
    }

    private async Task<MusicBrainzRecording?> TagBasedLookupAsync(
        string filePath, TagData tags, CancellationToken ct)
    {
        var mbResult = _settings.UseMusicBrainz
            ? await _fingerprintService.SearchByTagsAsync(tags.Title, tags.Artist, tags.Album, tags.MbRecordingId, ct)
            : null;

        MusicBrainzRecording recording;

        if (mbResult is not null && !IsFundamentalMismatch(tags, mbResult))
        {
            // MB matched — keep its release candidates for album assembly, but title and artist
            // come from the file's own tags since those are the authoritative source.
            recording = mbResult with
            {
                Title = !string.IsNullOrEmpty(tags.Title) ? tags.Title : mbResult.Title,
                Artist = !string.IsNullOrEmpty(tags.Artist) ? tags.Artist : mbResult.Artist,
                Confidence = 0.95
            };
        }
        else
        {
            // No MB match or fundamental mismatch — build entirely from tags.
            recording = new MusicBrainzRecording(
                tags.MbRecordingId, tags.Title, tags.Artist,
                tags.Album, tags.Year, (int)tags.TrackNumber, 0.9, []);
        }

        await WriteSidecarAsync(filePath, recording, tags);
        return recording;
    }

    // A fundamental mismatch means both title and artist are completely unrelated —
    // e.g. the fingerprint returned a different song entirely. Low overlap on just one
    // field (e.g. "feat." variants, classical composer vs. performer) is not a mismatch.
    private static bool IsFundamentalMismatch(TagData tags, MusicBrainzRecording mb)
    {
        return TokenOverlap(tags.Title, mb.Title) < 0.3 && TokenOverlap(tags.Artist, mb.Artist) < 0.3;
    }

    private static async Task<MusicBrainzRecording?> TryLoadFromSidecarAsync(string filePath)
    {
        var sidecar = await TrackSidecarStore.ReadAsync(filePath);
        if (sidecar is null || string.IsNullOrEmpty(sidecar.MbRecordingId))
        {
            return null;
        }

        var best = sidecar.ReleaseCandidates.Count > 0 ? sidecar.ReleaseCandidates[0] : null;
        var year = sidecar.Year > 0 ? sidecar.Year
            : best?.ReleaseDate is { Length: >= 4 } date && uint.TryParse(date[..4], out var y) ? y : 0;

        return new MusicBrainzRecording(
            sidecar.MbRecordingId, sidecar.Title, sidecar.Artist,
            sidecar.Album, year, (int)sidecar.TrackNumber,
            sidecar.Confidence, sidecar.ReleaseCandidates);
    }

    private async Task<MusicBrainzRecording?> FingerprintAndLookupAsync(
        string filePath, TagData tags, MediaScanResultItemViewModel item,
        CancellationToken ct)
    {
        MusicBrainzRecording? result = null;
        var fingerprintFailed = false;

        if (!HasApiKey || !_settings.UseMusicBrainz)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                item.Status = MediaScanItemStatus.Failed;
                Processed++;
                FailedCount++;
            });
            return null;
        }

        var fp = await _fingerprintService.GetFingerprintAsync(filePath, ct);
        if (fp is not null)
        {
            var candidates = await _fingerprintService.LookupAcoustIdAsync(fp.Value.Fingerprint, fp.Value.Duration, ct);
            var allRecordings = new List<MusicBrainzRecording>();

            foreach (var (mbId, score) in candidates)
            {
                if (score < MinCandidateScore || allRecordings.Count >= MaxCandidates)
                {
                    break;
                }

                var recording = await _fingerprintService.LookupMusicBrainzAsync(mbId, score, ct);
                if (recording is null)
                {
                    continue;
                }

                allRecordings.Add(recording);

                var best = allRecordings
                    .OrderByDescending(r => CombinedScore(r, tags.Title, tags.Artist))
                    .First();
                if (AdjustedConfidence(best, tags.Title, tags.Artist) >= _settings.MinimumConfidence)
                {
                    break;
                }
            }

            if (allRecordings.Count > 0)
            {
                var primary = allRecordings
                    .OrderByDescending(r => CombinedScore(r, tags.Title, tags.Artist))
                    .First();

                var adjustedConfidence = AdjustedConfidence(primary, tags.Title, tags.Artist);

                var sameTrackReleases = allRecordings
                    .Where(r => TokenOverlap(r.Title, primary.Title) >= 0.5)
                    .SelectMany(r => r.ReleaseCandidates)
                    .GroupBy(rc => rc.MbReleaseId)
                    .Select(g => g.First())
                    .ToList();

                result = primary with
                {
                    Confidence = adjustedConfidence,
                    ReleaseCandidates = sameTrackReleases.Count > primary.ReleaseCandidates.Count
                        ? sameTrackReleases
                        : primary.ReleaseCandidates
                };
            }
        }
        else
        {
            fingerprintFailed = true;
        }

        if (result is null || result.Confidence < TagFallbackThreshold)
        {
            var tagResult = await _fingerprintService.SearchByTagsAsync(
                tags.Title, tags.Artist, tags.Album, tags.MbRecordingId, ct);
            if (tagResult is not null && (result is null || tagResult.Confidence > result.Confidence))
            {
                result = tagResult;
            }
        }

        if (result is null)
        {
            var status = fingerprintFailed ? MediaScanItemStatus.Failed : MediaScanItemStatus.NoMatch;
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                item.Status = status;
                Processed++;
                FailedCount++;
            });
            return null;
        }

        await WriteSidecarAsync(filePath, result, tags);
        return result;
    }

    private static Task WriteSidecarAsync(string filePath, MusicBrainzRecording recording, TagData tags)
    {
        return TrackSidecarStore.WriteAsync(filePath, new TrackSidecar
        {
            MbRecordingId = recording.MbRecordingId,
            Title = recording.Title,
            Artist = recording.Artist,
            Album = !string.IsNullOrEmpty(tags.Album) ? tags.Album : recording.Album,
            Year = tags.Year > 0 ? tags.Year : recording.Year,
            TrackNumber = tags.TrackNumber > 0 ? tags.TrackNumber : (uint)recording.TrackNumber,
            DiscNumber = tags.DiscNumber > 0 ? tags.DiscNumber : 1,
            Confidence = recording.Confidence,
            FingerprintedAt = DateTimeOffset.UtcNow,
            ReleaseCandidates = [..recording.ReleaseCandidates]
        });
    }

    private Task ApplyItemAsync(MediaScanResultItemViewModel item)
    {
        if (item.Match is null)
        {
            return Task.CompletedTask;
        }

        _messageBus.Publish(new TrackFingerprintedEvent(item.FilePath, item.Match.MbRecordingId));
        item.Status = MediaScanItemStatus.Applied;
        Matched++;
        PendingCount = Math.Max(0, PendingCount - 1);
        return Task.CompletedTask;
    }

    private void RejectItem(MediaScanResultItemViewModel item)
    {
        item.Status = MediaScanItemStatus.Rejected;
        PendingCount = Math.Max(0, PendingCount - 1);
    }

    private async Task ApplyAllPendingAsync()
    {
        var pending = Results.Where(r => r.Status == MediaScanItemStatus.LowConfidence).ToList();
        foreach (var item in pending)
        {
            await ApplyItemAsync(item);
        }
    }

    private void CancelScan()
    {
        _scanCts?.Cancel();
        _scanCts = null;
    }

    private static TagData ReadCurrentTags(string filePath)
    {
        try
        {
            using var tf = File.Create(filePath);
            if (tf is null)
            {
                return new TagData(string.Empty, string.Empty, string.Empty, 0, 0, 0, string.Empty);
            }

            // Prefer album artist for consistency across a release; fall back to track artist.
            var artist = tf.Tag.FirstAlbumArtist is { Length: > 0 } aa
                ? aa
                : tf.Tag.FirstPerformer ?? string.Empty;

            return new TagData(
                tf.Tag.Title ?? string.Empty,
                artist,
                tf.Tag.Album ?? string.Empty,
                tf.Tag.Year,
                tf.Tag.Track,
                tf.Tag.Disc,
                tf.Tag.MusicBrainzTrackId ?? string.Empty);
        }
        catch
        {
            return new TagData(string.Empty, string.Empty, string.Empty, 0, 0, 0, string.Empty);
        }
    }

    private async Task UpsertTrackAsync(string absolutePath, MediaPoolItem pool, MusicBrainzRecording recording,
        TagData tags)
    {
        try
        {
            var relativePath = Path.GetRelativePath(pool.RootPath, absolutePath);

            var duration = TimeSpan.Zero;
            try
            {
                duration = File.Create(absolutePath)?.Properties.Duration ?? TimeSpan.Zero;
            }
            catch
            {
            }

            var track = new Track(relativePath)
            {
                Name = recording.Title,
                Index = tags.TrackNumber > 0 ? (int)tags.TrackNumber : recording.TrackNumber,
                DiscNumber = (int)(tags.DiscNumber > 0 ? tags.DiscNumber : 1),
                Duration = duration,
                MediaPoolId = pool.Id,
                MbRecordingId = recording.MbRecordingId
            };

            using var scope = _scopeFactory.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<AlbumRepository>();
            await repo.UpsertUnassignedTrackAsync(track);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to upsert track for '{File}'", absolutePath);
        }
    }

    private static double CombinedScore(MusicBrainzRecording recording, string existingTitle, string existingArtist)
    {
        var hasTitle = !string.IsNullOrWhiteSpace(existingTitle);
        var hasArtist = !string.IsNullOrWhiteSpace(existingArtist);
        if (!hasTitle && !hasArtist)
        {
            return recording.Confidence;
        }

        var titleSim = hasTitle ? TokenOverlap(existingTitle, recording.Title) : 0.5;
        var artistSim = hasArtist ? TokenOverlap(existingArtist, recording.Artist) : 0.5;
        return recording.Confidence * 0.6 + (titleSim + artistSim) / 2.0 * 0.4;
    }

    private static double AdjustedConfidence(MusicBrainzRecording recording, string existingTitle,
        string existingArtist)
    {
        var hasTitle = !string.IsNullOrWhiteSpace(existingTitle);
        var hasArtist = !string.IsNullOrWhiteSpace(existingArtist);
        if (!hasTitle && !hasArtist)
        {
            return recording.Confidence;
        }

        var titleSim = hasTitle ? TokenOverlap(existingTitle, recording.Title) : 1.0;
        var artistSim = hasArtist ? TokenOverlap(existingArtist, recording.Artist) : 1.0;
        return recording.Confidence * (0.5 + (titleSim + artistSim) / 2.0 * 0.5);
    }

    private static double TokenOverlap(string a, string b)
    {
        var sep = new[] { ' ', '-', '_', '.', ',', '\'', '(', ')' };
        var aWords = a.ToLowerInvariant().Split(sep, StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var bWords = b.ToLowerInvariant().Split(sep, StringSplitOptions.RemoveEmptyEntries);
        if (aWords.Count == 0)
        {
            return 0;
        }

        return (double)bWords.Count(w => aWords.Contains(w)) / Math.Max(aWords.Count, bWords.Length);
    }

    private static IEnumerable<string> CollectAudioFiles(string root)
    {
        return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(f =>
            {
                var ext = Path.GetExtension(f).ToLowerInvariant();
                return ext is ".mp3" or ".flac" or ".ogg" or ".m4a" or ".aac" or ".wav" or ".wma" or ".opus";
            });
    }

    private record TagData(
        string Title,
        string Artist,
        string Album,
        uint Year,
        uint TrackNumber,
        uint DiscNumber,
        string MbRecordingId);
}