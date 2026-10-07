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
///     <para>
///         Every segment is cut to a temporary WAV and then handed to the shared <see cref="IAudioEncoder" />
///         to reach the profile's real format, so a split honours the profile's settings and supports every
///         format the profile editor offers. It used to name two encoder elements itself and silently write
///         FLAC for anything else, which quietly discarded an Ogg or AAC profile — and would have done the
///         same to Opus, AIFF and WavPack.
///     </para>
/// </summary>
internal class TrackExtractionService(IAudioEncoder encoder, IEncodingProfileService profiles)
{
    public async Task<List<string>> ExtractTracksAsync(
        string sourceFile,
        string outputDir,
        List<SegmentInfo> segments,
        EncodingProfileItem profile,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var ext = profiles.FileExtensionFor(profile);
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

    // Two stages, always. A segment-seek pipeline flushes and re-seeks, which conflicts with any encoder that
    // rewrites its header on EOS — flacenc deadlocked outright on exactly this, and aiffmux and wavpackenc both
    // finish by writing totals they only know at the end. wavenc is the one muxer with no seekback, so the cut
    // lands in a WAV first and the real encode is then a plain full-file pass with no segment state active.
    // That was already the FLAC workaround; making it the only path is what lets every profile format work.
    private async Task ExtractSegmentAsync(
        string sourceFile,
        string outputPath,
        TimeSpan start,
        TimeSpan end,
        EncodingProfileItem profile,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var tempWav = Path.Combine(Path.GetTempPath(), $"aurena_{Guid.NewGuid():N}.wav");
        try
        {
            await RunSegmentPipelineAsync(sourceFile, tempWav, start, end,
                new Progress<double>(p => progress?.Report(p * 0.5)), cancellationToken);

            await encoder.EncodeAsync(tempWav, outputPath, profile,
                new Progress<double>(p => progress?.Report(0.5 + p * 0.5)), cancellationToken);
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
    }

    /// <summary>
    ///     Extracts a segment [<paramref name="start" />, <paramref name="end" />] from
    ///     <paramref name="sourceFile" /> to a WAV via a flush-seek pipeline. wavenc is the encoder because it
    ///     is the one that needs no seekback on EOS, which a segment seek cannot give it.
    /// </summary>
    private static async Task RunSegmentPipelineAsync(
        string sourceFile,
        string outputPath,
        TimeSpan start,
        TimeSpan end,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var pipeline = Parse.Launch(
                $"filesrc location={QuotePath(sourceFile)} ! decodebin ! audioconvert ! audioresample ! wavenc ! filesink location={QuotePath(outputPath)}")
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

    /// <summary>A segment to extract, with its user-supplied display name.</summary>
    public record SegmentInfo(TimeSpan Start, TimeSpan End, string Name);
}