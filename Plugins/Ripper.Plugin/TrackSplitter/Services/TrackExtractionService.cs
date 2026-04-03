// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI;
using Gst;
using Application = Gst.Application;
using Task = System.Threading.Tasks.Task;

namespace Ripper.Plugin.TrackSplitter.Services;

/// <summary>
/// Extracts individual track segments from a source audio file using GStreamer.
/// Each segment is written to its own file using the selected encoding profile.
/// </summary>
public class TrackExtractionService
{
    /// <summary>
    /// Extracts all segments defined by <paramref name="splitPoints"/> from <paramref name="sourceFile"/>.
    /// Writes output files to the same directory as the source.
    /// Returns the list of output file paths.
    /// </summary>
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
            var segmentProgress = new Progress<double>(pct =>
                progress?.Report((segmentIndex + pct) / segments.Count));

            await ExtractSegmentAsync(sourceFile, outputPath, start, end, profile, segmentProgress, cancellationToken);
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
        var escapedIn = sourceFile.Replace("\"", "\\\"");
        var escapedOut = outputPath.Replace("\"", "\\\"");

        // Build pipeline: filesrc → decodebin → audioconvert → audioresample → encoder → filesink
        var pipeline = Parse.Launch(
            $"filesrc location=\"{escapedIn}\" ! decodebin ! audioconvert ! audioresample ! {encoderDesc} ! filesink location=\"{escapedOut}\"")
            as Pipeline ?? throw new InvalidOperationException("Failed to build extraction pipeline.");

        var startNs = (long)(start.TotalSeconds * Constants.SECOND);
        var endNs = (long)(end.TotalSeconds * Constants.SECOND);
        var segmentNs = endNs - startNs;

        var tcs = new TaskCompletionSource<bool>();
        var bus = pipeline.Bus;
        bus.AddSignalWatch();
        var seekDone = false;

        bus.Message += (_, args) =>
        {
            var msg = args.Message;

            if (msg.Type == MessageType.StateChanged && !seekDone)
            {
                msg.ParseStateChanged(out Gst.State oldState, out Gst.State newState, out Gst.State pendingState);
                if (newState == State.Paused)
                {
                    pipeline.Seek(
                        1.0,
                        Format.Time,
                        SeekFlags.Flush | SeekFlags.Accurate,
                        SeekType.Set, startNs,
                        SeekType.Set, endNs);
                    seekDone = true;
                    pipeline.SetState(State.Playing);
                }
            }
            else if (msg.Type == MessageType.Eos)
            {
                tcs.TrySetResult(true);
            }
            else if (msg.Type == MessageType.Error)
            {
                msg.ParseError(out var err, out var debug);
                tcs.TrySetException(
                    new InvalidOperationException($"GStreamer extraction error: {err.Message} ({debug})"));
            }

            if (seekDone && segmentNs > 0 && pipeline.QueryPosition(Format.Time, out var pos))
            {
                var relativePos = Math.Max(0, pos - startNs);
                progress?.Report(Math.Clamp((double)relativePos / segmentNs, 0, 1));
            }
        };

        pipeline.SetState(State.Paused);

        using var reg = cancellationToken.Register(() =>
        {
            pipeline.SetState(State.Null);
            tcs.TrySetCanceled();
        });

        await tcs.Task;
        pipeline.SetState(State.Null);
        pipeline.Dispose();
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    private static string BuildEncoderDescription(EncodingProfileItem profile) =>
        profile.Format switch
        {
            EncodingFormat.Flac => "flacenc",
            EncodingFormat.Mp3 => "lamemp3enc",
            _ => "flacenc"
        };

    private static string GetExtension(EncodingProfileItem profile) =>
        profile.Format switch
        {
            EncodingFormat.Flac => "flac",
            EncodingFormat.Mp3 => "mp3",
            _ => "flac"
        };
}
