// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AudioTransformation.Plugin.Data.Models;
using AudioTransformation.Plugin.Encoding;
using Aurena.Core.Services.RateLimiting;
using Aurena.UI;
using Gst;
using Microsoft.Extensions.Logging;
using Application = Gst.Application;
using DateTime = System.DateTime;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.CdRipper;

/// <summary>
///     Linux implementation of <see cref="IDiscService" />.
///     TOC is read via ioctl (no external tools required).
///     Ripping uses the GStreamer cdparanoiasrc → audioconvert → wavenc → filesink pipeline.
///     Metadata is fetched from MusicBrainz using the computed disc ID.
/// </summary>
internal class LinuxDiscService : IDiscService
{
    // ─── Linux ioctl constants ────────────────────────────────────────────────
    private const uint CdromReadTochdr = 0x5305;
    private const uint CdromReadTocentry = 0x5306;
    private const uint CdromEject = 0x5309;
    private const byte CdromLba = 0x01;
    private const byte CdromLeadout = 0xAA;
    private const int OrdOnly = 0;
    private const int OrdOnlyNonBlock = 0x800; // O_RDONLY | O_NONBLOCK — required for eject ioctl

    private readonly IReadOnlyList<IEncodingFormatDescriptor> _formatDescriptors;

    private readonly HttpClient _httpClient;
    private readonly ILogger<LinuxDiscService> _logger;
    private readonly SemaphoreSlim _playbackLock = new(1, 1);
    private readonly IRateLimiterRegistry _rateLimiters;
    private readonly CdRipperSettings _settings;
    private CancellationTokenSource? _playbackCts;

    private Pipeline? _playbackPipeline;

    public LinuxDiscService(
        HttpClient httpClient,
        ILogger<LinuxDiscService> logger,
        CdRipperSettings settings,
        IRateLimiterRegistry rateLimiters,
        IEnumerable<IEncodingFormatDescriptor> formatDescriptors)
    {
        _httpClient = httpClient;
        _logger = logger;
        _settings = settings;
        _rateLimiters = rateLimiters;
        _formatDescriptors = formatDescriptors.ToList();
        Application.Init(); // idempotent — safe if GStreamer already initialised
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  IDiscService
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<Disc?> LoadDiscAsync(string device, CancellationToken cancellationToken = default)
    {
        // ioctl calls are synchronous — run on a thread pool thread so the UI stays responsive
        _logger.LogDebug("Reading disc TOC from device '{Device}'", device);
        var toc = await Task.Run(async () => await ReadToc(device, cancellationToken), cancellationToken);
        if (toc is null)
        {
            _logger.LogWarning("No disc found or TOC unreadable on device '{Device}'", device);
            return null;
        }

        var tracks = new List<DiscTrack>();
        for (var i = 0; i < toc.Offsets.Length; i++)
        {
            var nextLba = i + 1 < toc.Offsets.Length ? toc.Offsets[i + 1] : toc.LeadOut;
            var sectors = nextLba - toc.Offsets[i];
            var duration = TimeSpan.FromSeconds(sectors / 75.0); // 75 sectors per second on CD

            tracks.Add(new DiscTrack
            {
                Number = toc.FirstTrack + i,
                Title = $"Track {toc.FirstTrack + i:D2}",
                Duration = duration,
                LbaOffset = toc.Offsets[i]
            });
        }

        var disc = new Disc
        {
            Tracks = tracks
        };
        _logger.LogInformation("Disc loaded: {TrackCount} track(s) from device '{Device}'", tracks.Count, device);

        var discId = ComputeDiscId(toc);

        if (!string.IsNullOrEmpty(discId))
        {
            // 8-second timeout so a slow/unreachable MusicBrainz never hangs the UI
            using var mbCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            mbCts.CancelAfter(TimeSpan.FromSeconds(8));
            try
            {
                await EnrichFromMusicBrainzAsync(disc, discId, mbCts.Token);
            }
            catch (Exception ex)
            {
                // MusicBrainz lookup is best-effort — disc will still load with default metadata
                disc.MetadataError = ex is HttpRequestException httpEx
                    ? $"MusicBrainz lookup failed (HTTP {(int?)httpEx.StatusCode}): {httpEx.Message}"
                    : $"MusicBrainz lookup failed: {ex.Message}";
                _logger.LogWarning(ex, "MusicBrainz metadata lookup failed for disc ID '{DiscId}'", discId);
            }
        }

        foreach (var t in tracks)
        {
            t.DiscNumber = disc.DiscNumber;
        }

        return disc;
    }

    public async Task RipTrackAsync(
        DiscTrack track,
        string device,
        string outputPath,
        EncodingProfileItem encodingProfile,
        IProgress<double> progress,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Ripping track {Number} to '{Output}'", track.Number, outputPath);

        var tempWav = Path.Combine(
            Path.GetTempPath(),
            $"aurena-rip-track{track.Number}-{Guid.NewGuid():N}.wav");

        try
        {
            await RipToWavAsync(track, device, tempWav, progress, cancellationToken);
            progress.Report(0.5);
            await EncodeWavAsync(tempWav, outputPath, encodingProfile, progress, cancellationToken);
        }
        finally
        {
            try
            {
                if (File.Exists(tempWav))
                {
                    File.Delete(tempWav);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete temp WAV '{Path}'", tempWav);
            }
        }

        if (File.Exists(outputPath))
        {
            WriteTags(outputPath, track);
        }
    }

    public async Task<IReadOnlyList<CdDriveInfo>> GetAvailableDrivesAsync()
    {
        return await Task.Run(() =>
        {
            var drives = new List<CdDriveInfo>();

            try
            {
                var lines = File.ReadAllLines("/proc/sys/dev/cdrom/info");

                string[]? names = null;
                int[]? speeds = null;

                foreach (var line in lines)
                {
                    if (line.StartsWith("drive name:"))
                    {
                        names = line["drive name:".Length..].Trim()
                            .Split(['\t', ' '], StringSplitOptions.RemoveEmptyEntries);
                    }
                    else if (line.StartsWith("drive speed:"))
                    {
                        speeds = line["drive speed:".Length..].Trim()
                            .Split(['\t', ' '], StringSplitOptions.RemoveEmptyEntries)
                            .Select(s => int.TryParse(s, out var n) ? n : 0)
                            .ToArray();
                    }
                }

                if (names is null)
                {
                    return drives;
                }

                for (var i = 0; i < names.Length; i++)
                {
                    var device = $"/dev/{names[i]}";
                    var speed = speeds is not null && i < speeds.Length ? speeds[i] : 0;
                    var displayName = speed > 0 ? $"{device} ({speed}×)" : device;
                    drives.Add(new CdDriveInfo(device, displayName));
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to enumerate CD drives from /proc/sys/dev/cdrom/info");
            }

            return drives;
        });
    }

    public async Task StopPlaybackAsync()
    {
        await _playbackLock.WaitAsync();
        try
        {
            _playbackCts?.Cancel();
            if (_playbackPipeline is { } pipeline)
            {
                await Task.Run(() => pipeline.SetState(State.Null));
            }
        }
        finally
        {
            _playbackLock.Release();
        }
    }

    public async Task EjectAsync(string device)
    {
        await StopPlaybackAsync();
        await Task.Run(() =>
        {
            // Try the requested device then common alternatives, same as TOC reading.
            // O_RDONLY | O_NONBLOCK is required — a plain O_RDONLY open can stall or
            // cause the eject ioctl to be refused while the drive is settling.
            var candidates = new[]
                {
                    device,
                    "/dev/sr0",
                    "/dev/sr1",
                    "/dev/cdrom"
                }
                .Distinct();

            foreach (var dev in candidates)
            {
                var fd = open(dev, OrdOnlyNonBlock);
                if (fd < 0)
                {
                    continue;
                }

                try
                {
                    if (ioctl(fd, CdromEject, 0) == 0)
                    {
                        return; // success
                    }
                }
                finally
                {
                    close(fd);
                }
            }
        });
    }

    public async Task PlayTrackAsync(DiscTrack track, string device, CancellationToken cancellationToken = default)
    {
        await StopPlaybackAsync();

        var cts = new CancellationTokenSource();
        _playbackCts = cts;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, cts.Token);

        _logger.LogInformation("Previewing track {Number} from device '{Device}'", track.Number, device);

        await Task.Run(async () =>
        {
            var pipeline = new Pipeline($"preview-{track.Number}");

            var source = ElementFactory.Make("cdparanoiasrc", "src")
                         ?? throw new InvalidOperationException(
                             "GStreamer element 'cdparanoiasrc' not found. " +
                             "Install gstreamer1.0-plugins-base.");

            source["device"] = device;
            source["track"] = track.Number;

            var convert = ElementFactory.Make("audioconvert", "convert");
            var resample = ElementFactory.Make("audioresample", "resample");
            var sink = ElementFactory.Make("autoaudiosink", "sink")
                       ?? ElementFactory.Make("alsasink", "sink")
                       ?? throw new InvalidOperationException(
                           "No audio sink found. Install gstreamer1.0-plugins-good.");

            pipeline.Add(source, convert, resample, sink);
            source.Link(convert);
            convert.Link(resample);
            resample.Link(sink);

            await _playbackLock.WaitAsync(CancellationToken.None);
            _playbackPipeline = pipeline;
            _playbackLock.Release();

            var bus = pipeline.Bus;
            pipeline.SetState(State.Playing);

            try
            {
                while (!linked.Token.IsCancellationRequested)
                {
                    var msg = bus.TimedPopFiltered(Constants.SECOND / 2, MessageType.Eos | MessageType.Error);

                    if (msg is not null)
                    {
                        if (msg.Type == MessageType.Eos)
                        {
                            _logger.LogInformation("Preview of track {Number} completed", track.Number);
                            break;
                        }

                        if (msg.Type == MessageType.Error)
                        {
                            msg.ParseError(out var err, out var debug);
                            _logger.LogError("GStreamer preview error on track {Number}: {Error} [{Debug}]",
                                track.Number, err.Message, debug);
                            throw new InvalidOperationException($"Playback error: {err.Message}");
                        }
                    }
                }
            }
            finally
            {
                pipeline.SetState(State.Null);
                bus.Dispose();
                pipeline.Dispose();

                await _playbackLock.WaitAsync(CancellationToken.None);
                if (_playbackPipeline == pipeline)
                {
                    _playbackPipeline = null;
                }

                _playbackLock.Release();
            }
        }, CancellationToken.None); // CancellationToken.None so finally always runs
    }

    private async Task RipToWavAsync(
        DiscTrack track,
        string device,
        string outputPath,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        var args = BuildParanoiaArgs(device, track.Number, outputPath);
        _logger.LogDebug("Launching cdparanoia {Args}", args);

        var psi = new ProcessStartInfo
        {
            FileName = "cdparanoia",
            Arguments = args,
            UseShellExecute = false,
            RedirectStandardError = true
        };

        using var process = new Process();
        process.StartInfo = psi;

        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "Failed to start cdparanoia. Ensure it is installed (apt install cdparanoia).", ex);
        }

        // Read stderr in background — prevents the pipe buffer from filling and blocking cdparanoia
        var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        var startTime = DateTime.UtcNow;
        var totalSeconds = track.Duration.TotalSeconds;
        using var progressCts = new CancellationTokenSource();
        var progressTask = ReportRipProgressAsync(progress, startTime, totalSeconds, progressCts.Token);

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(true);

                await process
                    .WaitForExitAsync(CancellationToken.None)
                    .WaitAsync(TimeSpan.FromSeconds(5));
            }

            throw;
        }
        finally
        {
            await progressCts.CancelAsync();
            await progressTask;
        }

        if (process.ExitCode != 0)
        {
            var stderr = await stderrTask;
            _logger.LogError("cdparanoia failed (exit {Code}) for track {Number}: {Stderr}",
                process.ExitCode, track.Number, stderr);
            throw new InvalidOperationException(
                $"cdparanoia failed with exit code {process.ExitCode}.");
        }
    }

    private string BuildParanoiaArgs(string device, int trackNumber, string outputPath)
    {
        var sb = new StringBuilder();
        sb.Append($"-d \"{device}\"");

        switch (_settings.ParanoiaMode)
        {
            case ParanoiaMode.Overlap:
                sb.Append(" -Y");
                break;
            case ParanoiaMode.None:
                sb.Append(" -Z");
                break;
        }

        sb.Append($" -- {trackNumber} \"{outputPath}\"");
        return sb.ToString();
    }

    private static async Task ReportRipProgressAsync(
        IProgress<double> progress,
        DateTime startTime,
        double totalSeconds,
        CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var elapsed = (DateTime.UtcNow - startTime).TotalSeconds;
            progress.Report(Math.Clamp(elapsed / totalSeconds * 0.5, 0.0, 0.49));

            try
            {
                await Task.Delay(500, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task EncodeWavAsync(
        string inputWav,
        string outputPath,
        EncodingProfileItem encodingProfile,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        await Task.Run(() =>
        {
            var pipeline = new Pipeline("encode");

            var src = ElementFactory.Make("filesrc", "src")
                      ?? throw new InvalidOperationException("GStreamer element 'filesrc' not found.");
            src["location"] = inputWav;

            var parse = ElementFactory.Make("wavparse", "parse")
                        ?? throw new InvalidOperationException("GStreamer element 'wavparse' not found. " +
                                                               "Install gstreamer1.0-plugins-good.");

            var convert = ElementFactory.Make("audioconvert", "convert")
                          ?? throw new InvalidOperationException("GStreamer element 'audioconvert' not found.");

            var encoder = BuildEncoder(encodingProfile);

            var sink = ElementFactory.Make("filesink", "sink")
                       ?? throw new InvalidOperationException("GStreamer element 'filesink' not found.");

            sink["location"] = outputPath;

            pipeline.Add(src, parse, convert, encoder, sink);

            if (!src.Link(parse))
            {
                throw new InvalidOperationException("Failed to link filesrc → wavparse.");
            }

            if (!parse.Link(convert))
            {
                throw new InvalidOperationException("Failed to link wavparse → audioconvert.");
            }

            if (!convert.Link(encoder))
            {
                throw new InvalidOperationException("Failed to link audioconvert → encoder.");
            }

            if (!encoder.Link(sink))
            {
                throw new InvalidOperationException("Failed to link encoder → filesink.");
            }

            var bus = pipeline.Bus;
            pipeline.SetState(State.Playing);
            pipeline.QueryDuration(Format.Time, out var totalNs);

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    var msg = bus.TimedPopFiltered(Constants.SECOND / 2, MessageType.Eos | MessageType.Error);

                    if (msg is not null)
                    {
                        if (msg.Type == MessageType.Eos)
                        {
                            progress.Report(1.0);
                            _logger.LogInformation("Track encoded successfully to '{Output}'", outputPath);
                            break;
                        }

                        if (msg.Type == MessageType.Error)
                        {
                            msg.ParseError(out var err, out var debug);
                            _logger.LogError("GStreamer encode error: {Error} [{Debug}]", err.Message, debug);
                            throw new InvalidOperationException($"GStreamer encode error: {err.Message}");
                        }
                    }

                    if (totalNs <= 0)
                    {
                        pipeline.QueryDuration(Format.Time, out totalNs);
                    }

                    if (totalNs > 0 && pipeline.QueryPosition(Format.Time, out var pos))
                    {
                        progress.Report(Math.Clamp(0.5 + 0.5 * pos / totalNs, 0.5, 0.99));
                    }
                }
            }
            finally
            {
                // Reading from a local file — SetState(Null) completes immediately
                pipeline.SetState(State.Null);
                bus.Dispose();
                pipeline.Dispose();
            }

            cancellationToken.ThrowIfCancellationRequested();
        }, CancellationToken.None);
    }

    private Element BuildEncoder(EncodingProfileItem profile)
    {
        var descriptor = _formatDescriptors.FirstOrDefault(d => d.Format == profile.Format);
        if (descriptor is not null)
        {
            return descriptor.BuildGStreamerEncoder(profile.Data);
        }

        // Fallback for unrecognised formats — encode as lossless WAV.
        return ElementFactory.Make("wavenc", "encoder")
               ?? throw new InvalidOperationException("GStreamer element 'wavenc' not found.");
    }

    // ─── P/Invoke ─────────────────────────────────────────────────────────────
    [DllImport("libc", SetLastError = true)]
    private static extern int open([MarshalAs(UnmanagedType.LPStr)] string path, int flags);

    [DllImport("libc", SetLastError = true)]
    private static extern int close(int fd);

    [DllImport("libc", SetLastError = true)]
    private static extern int ioctl(int fd, uint request, ref CdromTochdr arg);

    [DllImport("libc", SetLastError = true)]
    private static extern int ioctl(int fd, uint request, ref CdromTocentry arg);

    [DllImport("libc", SetLastError = true)]
    private static extern int ioctl(int fd, uint request, int arg);

    // ─── TOC reading (ioctl) ──────────────────────────────────────────────────

    private async Task<TocData?> ReadToc(string device, CancellationToken cancellationToken)
    {
        // Build candidate list: requested device first, then common alternatives.
        // /dev/sr0 is the raw SCSI optical device; /dev/cdrom is usually a symlink to it.
        var candidates = new[]
            {
                device,
                "/dev/sr0",
                "/dev/sr1",
                "/dev/cdrom"
            }
            .Distinct()
            .ToArray();

        foreach (var dev in candidates)
        {
            var toc = await TryReadToc(dev, cancellationToken);
            if (toc is not null)
            {
                return toc;
            }
        }

        return null;
    }

    private async Task<TocData?> TryReadToc(string device, CancellationToken cancellationToken)
    {
        // Open without O_NONBLOCK — we're already on a background thread so blocking is fine,
        // and O_NONBLOCK can cause the first ioctl to fail if the drive hasn't finished
        // responding after open() returns.
        var fd = open(device, OrdOnly);
        if (fd < 0)
        {
            return null;
        }

        try
        {
            // The drive may need a moment after open() before it will respond to ioctl.
            // Retry a few times with a short delay to handle spin-up.
            var header = new CdromTochdr();
            var headerResult = -1;
            for (var attempt = 0; attempt < 5 && headerResult < 0; attempt++)
            {
                if (attempt > 0)
                {
                    await Task.Delay(300, cancellationToken);
                }

                headerResult = ioctl(fd, CdromReadTochdr, ref header);
            }

            if (headerResult < 0)
            {
                return null;
            }

            var count = header.TrackLast - header.TrackFirst + 1;
            var offsets = new int[count];

            for (var i = 0; i < count; i++)
            {
                var entry = new CdromTocentry
                {
                    Track = (byte)(header.TrackFirst + i),
                    Format = CdromLba
                };
                if (ioctl(fd, CdromReadTocentry, ref entry) < 0)
                {
                    return null;
                }

                offsets[i] = entry.Lba;
            }

            var leadout = new CdromTocentry
            {
                Track = CdromLeadout,
                Format = CdromLba
            };
            if (ioctl(fd, CdromReadTocentry, ref leadout) < 0)
            {
                return null;
            }

            return new TocData
            {
                FirstTrack = header.TrackFirst,
                LastTrack = header.TrackLast,
                LeadOut = leadout.Lba,
                Offsets = offsets
            };
        }
        finally
        {
            close(fd);
        }
    }

    // ─── MusicBrainz disc ID (SHA1 of TOC string) ────────────────────────────
    //
    //  Format: FirstTrackHex(2) + LastTrackHex(2) + LeadOutSector(8) +
    //          Track01Sector(8) + ... + Track99Sector(8)  [unused slots = 0]
    //
    //  Sector address = LBA + 150  (2-second pregap offset)
    //  Result = URL-safe base64 of SHA1: '+' → '.', '/' → '_', '=' → '-'

    private static string ComputeDiscId(TocData toc)
    {
        var sb = new StringBuilder(2 + 2 + 8 + 99 * 8);
        sb.AppendFormat("{0:X2}", toc.FirstTrack);
        sb.AppendFormat("{0:X2}", toc.LastTrack);
        sb.AppendFormat("{0:X8}", toc.LeadOut + 150);

        for (var slot = 1; slot <= 99; slot++)
        {
            var idx = slot - toc.FirstTrack;
            var sector = idx >= 0 && idx < toc.Offsets.Length ? toc.Offsets[idx] + 150 : 0;
            sb.AppendFormat("{0:X8}", sector);
        }

        var hash = SHA1.HashData(System.Text.Encoding.ASCII.GetBytes(sb.ToString()));
        return Convert.ToBase64String(hash)
            .Replace('+', '.')
            .Replace('/', '_')
            .Replace('=', '-');
    }

    // ─── MusicBrainz API ─────────────────────────────────────────────────────

    private async Task EnrichFromMusicBrainzAsync(Disc disc, string discId, CancellationToken ct)
    {
        var url = $"https://musicbrainz.org/ws/2/discid/{discId}?fmt=json&inc=recordings+artist-credits";
        var json = await _rateLimiters.Get(WellKnownRateLimits.MusicBrainz.Key)
            .ExecuteAsync(token => _httpClient.GetStringAsync(url, token), ct);

        using var doc = JsonDocument.Parse(json);
        var releases = doc.RootElement.GetProperty("releases");
        if (releases.GetArrayLength() == 0)
        {
            throw new InvalidOperationException("Disc not found in MusicBrainz database.");
        }

        var release = releases[0];

        if (release.TryGetProperty("title", out var titleEl))
        {
            disc.Title = titleEl.GetString() ?? disc.Title;
        }

        disc.Artist = ExtractArtistName(release) ?? disc.Artist;

        if (release.TryGetProperty("id", out var idEl))
        {
            disc.MusicBrainzReleaseId = idEl.GetString() ?? string.Empty;
        }

        if (release.TryGetProperty("date", out var dateEl))
        {
            var dateStr = dateEl.GetString() ?? string.Empty;
            if (dateStr.Length >= 4 && int.TryParse(dateStr[..4], out var year))
            {
                disc.Year = year;
            }
        }

        if (!release.TryGetProperty("media", out var mediaEl) || mediaEl.GetArrayLength() == 0)
        {
            return;
        }

        // For multi-disc releases mediaEl contains every disc. Find the one whose
        // embedded disc ID matches the ID we queried so disc 2 doesn't get disc 1 tracks.
        var medium = mediaEl.EnumerateArray()
            .FirstOrDefault(m =>
                m.TryGetProperty("discs", out var discs) &&
                discs.EnumerateArray().Any(d =>
                    d.TryGetProperty("id", out var dId) && dId.GetString() == discId));

        // Fall back to the first medium if the disc ID isn't present in the response
        // (older MusicBrainz responses or single-disc releases).
        if (medium.ValueKind == JsonValueKind.Undefined)
        {
            medium = mediaEl[0];
        }

        if (medium.TryGetProperty("position", out var posEl))
        {
            disc.DiscNumber = posEl.GetInt32();
        }

        if (!medium.TryGetProperty("tracks", out var tracksEl))
        {
            return;
        }

        foreach (var mbTrack in tracksEl.EnumerateArray())
        {
            if (!mbTrack.TryGetProperty("position", out var trackPosEl))
            {
                continue;
            }

            var position = trackPosEl.GetInt32();
            var discTrack = disc.Tracks.FirstOrDefault(t => t.Number == position);
            if (discTrack is null)
            {
                continue;
            }

            if (mbTrack.TryGetProperty("title", out var trackTitle))
            {
                discTrack.Title = trackTitle.GetString() ?? discTrack.Title;
            }

            discTrack.Artist = ExtractArtistName(mbTrack) ?? disc.Artist;
        }
    }

    private static string? ExtractArtistName(JsonElement element)
    {
        if (!element.TryGetProperty("artist-credit", out var credits))
        {
            return null;
        }

        if (credits.GetArrayLength() == 0)
        {
            return null;
        }

        var first = credits[0];
        if (!first.TryGetProperty("artist", out var artist))
        {
            return null;
        }

        if (!artist.TryGetProperty("name", out var name))
        {
            return null;
        }

        return name.GetString();
    }

    // ─── Tag writing (TagLibSharp) ────────────────────────────────────────────

    private static void WriteTags(string path, DiscTrack track)
    {
        try
        {
            using var file = TagLib.File.Create(path);
            file.Tag.Title = track.Title;
            file.Tag.Performers = string.IsNullOrEmpty(track.Artist) ? [] : [track.Artist];
            if (!string.IsNullOrEmpty(track.AlbumArtist))
            {
                file.Tag.AlbumArtists = [track.AlbumArtist];
            }

            file.Tag.Track = (uint)track.Number;
            file.Tag.Disc = (uint)track.DiscNumber;
            file.Save();
        }
        catch
        {
            // Tags are optional — never propagate
        }
    }

    /// <summary>Mirrors the kernel <c>cdrom_tochdr</c> struct (2 bytes).</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct CdromTochdr
    {
        public byte TrackFirst;
        public byte TrackLast;
    }

    /// <summary>
    ///     Mirrors the kernel <c>cdrom_tocentry</c> struct with natural alignment (12 bytes).
    ///     The C layout is:
    ///     offset 0 : cdte_track    (1 byte)
    ///     offset 1 : adr:4+ctrl:4  (1 byte)
    ///     offset 2 : cdte_format   (1 byte)
    ///     offset 3 : padding       (1 byte — the int union member forces 4-byte alignment)
    ///     offset 4 : cdte_addr union — int lba (4 bytes)
    ///     offset 8 : cdte_datamode (1 byte)
    ///     offset 9–11 : tail padding (struct rounds up to 4-byte boundary)
    ///     total: 12 bytes
    ///     Using Pack=1 would give 8 bytes and misread the LBA field entirely.
    /// </summary>
    [StructLayout(LayoutKind.Explicit, Size = 12)]
    private struct CdromTocentry
    {
        [FieldOffset(0)] public byte Track;
        [FieldOffset(1)] public byte AdrCtrl; // adr (high nibble) | ctrl (low nibble)
        [FieldOffset(2)] public byte Format; // 0x01 = CDROM_LBA
        [FieldOffset(4)] public int Lba; // union — valid when Format = CDROM_LBA
        [FieldOffset(8)] public byte DataMode;
    }

    private sealed class TocData
    {
        public byte FirstTrack { get; init; }
        public byte LastTrack { get; init; }
        public int LeadOut { get; init; } // LBA of lead-out
        public int[] Offsets { get; init; } = []; // LBA per track, indexed from 0
    }
}