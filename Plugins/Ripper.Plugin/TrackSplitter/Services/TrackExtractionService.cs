// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI;
using Gst;
using TagLib;
using Application = Gst.Application;
using Task = System.Threading.Tasks.Task;

namespace Ripper.Plugin.TrackSplitter.Services;

/// <summary>
///     Extracts individual track segments from a source audio file using GStreamer.
///     Uses Parse.Launch so all element lifetimes are managed by the native pipeline.
///     Uses bus.TimedPopFiltered() polling — no GLib main loop required.
/// </summary>
public class TrackExtractionService
{
    public async Task<List<string>> ExtractTracksAsync(
        string sourceFile,
        List<TimeSpan> splitPoints,
        TimeSpan totalDuration,
        EncodingProfileItem profile,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var segments = BuildSegments(splitPoints, totalDuration);
        var outputDir = Path.GetDirectoryName(sourceFile) ?? Path.GetTempPath();
        var baseName = Path.GetFileNameWithoutExtension(sourceFile);
        var ext = GetExtension(profile);
        var outputPaths = new List<string>();

        for (var i = 0; i < segments.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var (start, end) = segments[i];
            var outputPath = Path.Combine(outputDir, $"{baseName}_{i + 1:D2}.{ext}");

            var segmentIndex = i;
            var segmentCount = segments.Count;
            var segmentProgress = new Progress<double>(pct =>
                progress?.Report((segmentIndex + pct) / segmentCount));

            await ExtractSegmentAsync(sourceFile, outputPath, start, end, profile, segmentProgress, cancellationToken);
            WriteTags(outputPath, i + 1, segments.Count);
            outputPaths.Add(outputPath);
        }

        return outputPaths;
    }

    // ─── Segment building ─────────────────────────────────────────────────────

    private static List<(TimeSpan Start, TimeSpan End)> BuildSegments(
        List<TimeSpan> splitPoints,
        TimeSpan totalDuration)
    {
        var boundaries = new List<TimeSpan> { TimeSpan.Zero };
        boundaries.AddRange(splitPoints.OrderBy(t => t));
        boundaries.Add(totalDuration);

        var segments = new List<(TimeSpan, TimeSpan)>();
        for (var i = 0; i < boundaries.Count - 1; i++)
        {
            segments.Add((boundaries[i], boundaries[i + 1]));
        }

        return segments;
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
        Application.Init();

        var encoderDesc = BuildEncoderDescription(profile);

        var pipeline = Parse.Launch(
                $"filesrc location={QuotePath(sourceFile)} ! decodebin ! audioconvert ! audioresample ! {encoderDesc} ! filesink location={QuotePath(outputPath)}")
            as Pipeline ?? throw new InvalidOperationException("Failed to build extraction pipeline.");

        var startNs = (long)(start.TotalSeconds * Constants.SECOND);
        var endNs = (long)(end.TotalSeconds * Constants.SECOND);
        var segmentNs = endNs - startNs;

        await Task.Run(() =>
        {
            var bus = pipeline.Bus;

            // Pause first so decodebin can pre-roll before we apply the seek.
            // Seeking on a pipeline that hasn't pre-rolled silently fails on decodebin
            // pipelines, causing the entire file to be written instead of the segment.
            pipeline.SetState(State.Paused);
            pipeline.GetState(out _, out _, Constants.SECOND * 10);

            var seekOk = pipeline.Seek(
                1.0,
                Format.Time,
                SeekFlags.Flush | SeekFlags.Accurate,
                SeekType.Set, startNs,
                SeekType.Set, endNs);

            if (!seekOk)
            {
                throw new InvalidOperationException(
                    $"Seek to [{start}–{end}] failed — pipeline did not accept the seek.");
            }

            pipeline.SetState(State.Playing);

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    var msg = bus.TimedPopFiltered(Constants.SECOND / 2, MessageType.Eos | MessageType.Error);
                    if (msg is null)
                    {
                        if (segmentNs > 0 && pipeline.QueryPosition(Format.Time, out var pos))
                        {
                            // pos is the absolute stream position (startNs … endNs)
                            progress?.Report(Math.Clamp((double)(pos - startNs) / segmentNs, 0, 1));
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
                pipeline.GetState(out _, out _, Constants.SECOND * 5); // ensure flacenc seekback completes
                bus.Dispose();
                pipeline.Dispose();
            }
        }, cancellationToken);
    }

    // ─── Tag writing ─────────────────────────────────────────────────────────

    private static void WriteTags(string filePath, int trackNumber, int trackCount)
    {
        try
        {
            using var tagFile = TagLib.File.Create(filePath);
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
    {
        return $"\"{path.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";
    }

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
}