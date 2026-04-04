// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI;
using Audora.UI.Utilities;
using Gst;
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
        List<SegmentInfo> segments,
        EncodingProfileItem profile,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var outputDir = Path.GetDirectoryName(sourceFile) ?? Path.GetTempPath();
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

    /// <summary>A segment to extract, with its user-supplied display name.</summary>
    public record SegmentInfo(TimeSpan Start, TimeSpan End, string Name);
}