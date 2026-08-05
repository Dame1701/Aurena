// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.TrackSplitter;
using Gst;
using Microsoft.Extensions.Logging;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.Encoding;

/// <summary>
///     Encodes one audio file into another format via GStreamer, applying an encoding profile's settings. The
///     single shared encode seam: the CD ripper, the track splitter, and the workflow <c>encode</c> node all
///     produce output the same way. The pipeline is
///     <c>
///         filesrc → decodebin → audioconvert → audioresample →
///         &lt;profile encoder&gt; → filesink
///     </c>
///     , so it accepts any decodable input (WAV from a rip, FLAC/MP3 from
///     the library) and emits the profile's format.
/// </summary>
internal interface IAudioEncoder
{
    Task EncodeAsync(
        string inputPath,
        string outputPath,
        EncodingProfileItem profile,
        IProgress<double>? progress,
        CancellationToken cancellationToken);
}

internal sealed class GStreamerAudioEncoder(
    IEnumerable<IEncodingFormatDescriptor> formatDescriptors,
    ILogger<GStreamerAudioEncoder> logger) : IAudioEncoder
{
    public async Task EncodeAsync(
        string inputPath,
        string outputPath,
        EncodingProfileItem profile,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        GStreamerInit.EnsureInitialized();

        await Task.Run(() =>
        {
            var pipeline = new Pipeline("encode");

            var src = Make("filesrc");
            src["location"] = inputPath;
            var decode = Make("decodebin");
            var convert = Make("audioconvert");
            var resample = Make("audioresample");
            var encoder = BuildEncoder(profile);
            var sink = Make("filesink");
            sink["location"] = outputPath;

            pipeline.Add(src, decode, convert, resample, encoder, sink);

            if (!src.Link(decode))
            {
                throw new InvalidOperationException("Failed to link filesrc → decodebin.");
            }

            // decodebin exposes its output pad only once it has detected the stream, so link it on pad-added
            // (the proven pattern used by the track-splitter / preview pipelines).
            decode.PadAdded += (_, args) =>
            {
                var pad = args.NewPad;
                var caps = pad.CurrentCaps ?? pad.QueryCaps(null);
                if (!caps.GetStructure(0).Name.StartsWith("audio/"))
                {
                    return;
                }

                var sinkPad = convert.GetStaticPad("sink");
                if (sinkPad is not null && !sinkPad.IsLinked)
                {
                    pad.Link(sinkPad);
                }
            };

            if (!convert.Link(resample) || !resample.Link(encoder) || !encoder.Link(sink))
            {
                throw new InvalidOperationException("Failed to link audioconvert → resample → encoder → filesink.");
            }

            var bus = pipeline.Bus;
            pipeline.SetState(State.Playing);
            long totalNs = -1;

            try
            {
                while (!cancellationToken.IsCancellationRequested)
                {
                    var msg = bus.TimedPopFiltered(Constants.SECOND / 2, MessageType.Eos | MessageType.Error);
                    if (msg is not null)
                    {
                        if (msg.Type == MessageType.Eos)
                        {
                            progress?.Report(1.0);
                            break;
                        }

                        msg.ParseError(out var err, out var debug);
                        logger.LogError("GStreamer encode error: {Error} [{Debug}]", err.Message, debug);
                        throw new InvalidOperationException($"GStreamer encode error: {err.Message}");
                    }

                    if (totalNs <= 0)
                    {
                        pipeline.QueryDuration(Format.Time, out totalNs);
                    }

                    if (totalNs > 0 && pipeline.QueryPosition(Format.Time, out var pos))
                    {
                        progress?.Report(Math.Clamp((double)pos / totalNs, 0, 0.99));
                    }
                }
            }
            finally
            {
                pipeline.SetState(State.Null);
                bus.Dispose();
                pipeline.Dispose();
            }

            cancellationToken.ThrowIfCancellationRequested();
        }, CancellationToken.None);
    }

    private static Element Make(string factory) =>
        ElementFactory.Make(factory, factory)
        ?? throw new InvalidOperationException($"GStreamer element '{factory}' not found.");

    // No wavenc fallback. It was lossless, but it silently handed someone a WAV when they asked for MP3 —
    // and since the file name comes from IEncodingProfileService.FileExtensionFor, which now refuses the same
    // case, a substitution here could only produce bytes that disagree with their own extension. Failing is
    // visible: the workflow faults and says why, which is what the engine is for.
    private Element BuildEncoder(EncodingProfileItem profile)
    {
        var descriptor = formatDescriptors.FirstOrDefault(d => d.Format == profile.Format)
                         ?? throw new InvalidOperationException(
                             $"No encoding format descriptor is registered for {profile.Format}.");

        return descriptor.BuildGStreamerEncoder(profile.Data);
    }
}