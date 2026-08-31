// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Diagnostics;
using AudioTransformation.Plugin.Encoding;
using Aurena.Audio.GStreamer;
using Aurena.Core;
using Gst;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.TrackSplitter;

/// <summary>
///     Extracts individual track segments from a source audio file using GStreamer.
///     Uses Parse.Launch so all element lifetimes are managed by the native pipeline.
///     Uses bus.TimedPopFiltered() polling — no GLib main loop required.
/// </summary>
internal class TrackExtractionService
{
    public async Task<List<string>> ExtractTracksAsync(
        string sourceFile,
        string outputDir,
        List<SegmentInfo> segments,
        EncodingProfileItem profile,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var ext = GetExtension(profile);
        var outputPaths = new List<string>();

        for (var i = 0; i < segments.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var segment = segments[i];
            var safeName = FileUtilities.SanitizeFileName(segment.Name);
            var outputPath = UniqueOutputPath(outputDir, safeName, ext);

            var idx = i;
            var total = segments.Count;
            var segmentProgress = new Progress<double>(pct =>
                progress?.Report((idx + pct) / total));

            await ExtractSegmentAsync(sourceFile, outputPath, segment.Start, segment.End,
                profile, segmentProgress, cancellationToken);
            WriteTags(outputPath, segment.Name, i + 1, segments.Count);
            outputPaths.Add(outputPath);
        }

        return outputPaths;
    }

    private static string UniqueOutputPath(string dir, string baseName, string ext)
    {
        var path = Path.Combine(dir, $"{baseName}.{ext}");
        if (!File.Exists(path))
        {
            return path;
        }

        for (var n = 2; n < 100; n++)
        {
            path = Path.Combine(dir, $"{baseName} ({n}).{ext}");
            if (!File.Exists(path))
            {
                return path;
            }
        }

        return Path.Combine(dir, $"{baseName}_{Guid.NewGuid():N}.{ext}");
    }

    // ─── Single segment extraction ────────────────────────────────────────────

    private static async Task ExtractSegmentAsync(
        string sourceFile,
        string outputPath,
        TimeSpan start,
        TimeSpan end,
        EncodingProfileItem profile,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        GStreamerInit.EnsureInitialized();

        if (profile.Format == EncodingFormat.Flac)
        {
            // flacenc does a seekback on EOS to rewrite the STREAMINFO header.  In a
            // segment-seek pipeline the pipeline's flush/async state conflicts with that
            // seekback, causing a deadlock.  Fix: extract the segment to a temporary WAV
            // first (wavenc has no seekback), then encode WAV→FLAC in a plain full-file
            // pipeline where flacenc gets a clean EOS with no segment-seek state active.
            var tempWav = Path.Combine(Path.GetTempPath(), $"aurena_{Guid.NewGuid():N}.wav");
            try
            {
                await RunSegmentPipelineAsync(sourceFile, tempWav, start, end, "wavenc",
                    new Progress<double>(p => progress?.Report(p * 0.9)), cancellationToken);

                await RunFullFilePipelineAsync(tempWav, outputPath, "flacenc",
                    new Progress<double>(p => progress?.Report(0.9 + p * 0.1)), cancellationToken);
            }
            finally
            {
                if (File.Exists(tempWav))
                {
                    try
                    {
                        File.Delete(tempWav);
                    }
                    catch
                    {
                        /* best effort */
                    }
                }
            }

            return;
        }

        await RunSegmentPipelineAsync(sourceFile, outputPath, start, end,
            BuildEncoderDescription(profile), progress, cancellationToken);
    }

    /// <summary>
    ///     Extracts a segment [<paramref name="start" />, <paramref name="end" />] from
    ///     <paramref name="sourceFile" /> via a flush-seek pipeline.  Works for any encoder
    ///     that does NOT require a seekback on EOS (e.g. wavenc, lamemp3enc+xingmux).
    /// </summary>
    private static async Task RunSegmentPipelineAsync(
        string sourceFile,
        string outputPath,
        TimeSpan start,
        TimeSpan end,
        string encoderDesc,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var pipeline = Parse.Launch(
                $"filesrc location={QuotePath(sourceFile)} ! decodebin ! audioconvert ! audioresample ! {encoderDesc} ! filesink location={QuotePath(outputPath)}")
            as Pipeline ?? throw new InvalidOperationException("Failed to build extraction pipeline.");

        var startNs = (long)(start.TotalSeconds * Constants.SECOND);
        var endNs = (long)(end.TotalSeconds * Constants.SECOND);
        var segmentNs = endNs - startNs;

        await Task.Run(() =>
        {
            var bus = pipeline.Bus;

            pipeline.SetState(State.Paused);
            pipeline.GetState(out _, out _, Constants.SECOND * 10);

            var seekOk = pipeline.Seek(
                1.0, Format.Time,
                SeekFlags.Flush | SeekFlags.Accurate,
                SeekType.Set, startNs,
                SeekType.Set, endNs);

            if (!seekOk)
            {
                throw new InvalidOperationException(
                    $"Seek to [{start}–{end}] failed — pipeline did not accept the seek.");
            }

            pipeline.SetState(State.Playing);

            // Drain AsyncDone from the flush-seek before entering the EOS loop
            var sw = Stopwatch.StartNew();
            while (!cancellationToken.IsCancellationRequested && sw.Elapsed.TotalSeconds < 10)
            {
                using var m = bus.TimedPop(Constants.SECOND / 2);
                if (m is null)
                {
                    break;
                }

                if (m.Type == MessageType.Error)
                {
                    m.ParseError(out var e2, out var d2);
                    throw new InvalidOperationException($"GStreamer pre-roll error: {e2.Message} [{d2}]");
                }

                if (m.Type == MessageType.AsyncDone)
                {
                    break;
                }
            }

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    using var msg = bus.TimedPop(Constants.SECOND / 2);
                    if (msg is null)
                    {
                        if (segmentNs > 0 && pipeline.QueryPosition(Format.Time, out var pos) && pos >= 0)
                        {
                            var relPos = pos >= startNs ? pos - startNs : pos;
                            progress?.Report(Math.Clamp((double)relPos / segmentNs, 0, 1));
                        }

                        continue;
                    }

                    if (msg.Type == MessageType.Eos)
                    {
                        break;
                    }

                    if (msg.Type == MessageType.Error)
                    {
                        msg.ParseError(out var err, out var debug);
                        throw new InvalidOperationException(
                            $"GStreamer extraction error: {err.Message} [{debug}]");
                    }
                }
            }
            finally
            {
                pipeline.SetState(State.Null);
                pipeline.GetState(out _, out _, Constants.SECOND * 5);
                bus.Release();
                pipeline.Destroy();
            }
        }, cancellationToken);
    }

    /// <summary>
    ///     Encodes <paramref name="sourceFile" /> in its entirety using
    ///     <paramref name="encoderDesc" />.  No seeking — suited for flacenc which
    ///     does a seekback on EOS that is safe only outside a segment-seek context.
    /// </summary>
    private static async Task RunFullFilePipelineAsync(
        string sourceFile,
        string outputPath,
        string encoderDesc,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var pipeline = Parse.Launch(
                $"filesrc location={QuotePath(sourceFile)} ! decodebin ! audioconvert ! audioresample ! {encoderDesc} ! filesink location={QuotePath(outputPath)}")
            as Pipeline ?? throw new InvalidOperationException("Failed to build encode pipeline.");

        await Task.Run(() =>
        {
            var bus = pipeline.Bus;
            pipeline.SetState(State.Playing);

            long durationNs = -1;

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    using var msg = bus.TimedPop(Constants.SECOND / 2);
                    if (msg is null)
                    {
                        if (progress is not null)
                        {
                            if (durationNs <= 0)
                            {
                                pipeline.QueryDuration(Format.Time, out durationNs);
                            }

                            if (durationNs > 0 && pipeline.QueryPosition(Format.Time, out var pos) && pos >= 0)
                            {
                                progress.Report(Math.Clamp((double)pos / durationNs, 0, 1));
                            }
                        }

                        continue;
                    }

                    if (msg.Type == MessageType.Eos)
                    {
                        break;
                    }

                    if (msg.Type == MessageType.Error)
                    {
                        msg.ParseError(out var err, out var debug);
                        throw new InvalidOperationException(
                            $"GStreamer encode error: {err.Message} [{debug}]");
                    }
                }
            }
            finally
            {
                pipeline.SetState(State.Null);
                pipeline.GetState(out _, out _, Constants.SECOND * 10); // flacenc seekback happens here
                bus.Release();
                pipeline.Destroy();
            }
        }, cancellationToken);
    }

    // ─── Tag writing ─────────────────────────────────────────────────────────

    private static void WriteTags(string filePath, string trackName, int trackNumber, int trackCount)
    {
        try
        {
            using var tagFile = TagLib.File.Create(filePath);
            tagFile.Tag.Title = trackName;
            tagFile.Tag.Track = (uint)trackNumber;
            tagFile.Tag.TrackCount = (uint)trackCount;
            tagFile.Save();
        }
        catch
        {
            // Tag writing is best-effort — don't fail the extraction
        }
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    private static string QuotePath(string path)
        => $"\"{path.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";

    private static string BuildEncoderDescription(EncodingProfileItem profile)
    {
        return profile.Format switch
        {
            EncodingFormat.Flac => "flacenc",
            EncodingFormat.Mp3 => "lamemp3enc ! xingmux",
            _ => "flacenc"
        };
    }

    private static string GetExtension(EncodingProfileItem profile)
    {
        return profile.Format switch
        {
            EncodingFormat.Flac => "flac",
            EncodingFormat.Mp3 => "mp3",
            _ => "flac"
        };
    }

    /// <summary>A segment to extract, with its user-supplied display name.</summary>
    public record SegmentInfo(TimeSpan Start, TimeSpan End, string Name);
}