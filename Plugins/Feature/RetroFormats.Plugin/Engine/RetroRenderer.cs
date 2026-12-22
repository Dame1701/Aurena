// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text;
using Aurena.Core;
using Microsoft.Extensions.Logging;
using RetroFormats.Plugin.Registry;
using RetroFormats.Plugin.Settings;

namespace RetroFormats.Plugin.Engine;

/// <summary>
///     Renders one retro tune (SID/MOD/AY/…) to a WAV file on disk. SID and friends are synthesised in-process
///     by the vendored NostalgicPlayer rather than decoded, so GStreamer — and therefore the shared
///     <c>IAudioEncoder</c> — cannot read them at all. This is the seam that turns a tune into something the
///     encoder <em>can</em> read, mirroring how <c>IAudioEncoder</c> was introduced ahead of the rip node.
/// </summary>
internal interface IRetroRenderer
{
    /// <summary>
    ///     Renders <paramref name="subsongIndex" /> of <paramref name="filePath" /> for <paramref name="duration" />
    ///     into a 16-bit PCM WAV at <paramref name="outputWavPath" />. A <paramref name="duration" /> of zero or less
    ///     is refused: a tune has no intrinsic length, so an unknown one means the length was never established
    ///     (unconfigured HVSC song-lengths path, or an AY header carrying none), and rendering an arbitrary length
    ///     instead would produce a silently truncated or loop-padded file the user has no way to detect.
    /// </summary>
    Task RenderAsync(
        string filePath,
        int subsongIndex,
        TimeSpan duration,
        string outputWavPath,
        IProgress<double>? progress,
        CancellationToken cancellationToken);
}

internal sealed class NostalgicPlayerRetroRenderer(
    RetroAgentRegistry registry,
    RetroFormatsSettings settings,
    ILogger<NostalgicPlayerRetroRenderer> logger) : IRetroRenderer
{
    // The provider synthesises on its own background thread into a bounded pre-buffer, so a drained buffer is
    // normal and simply means "not yet". A buffer that stays empty this long while the tune claims not to have
    // ended means the agent has wedged: fail loudly rather than spin until the workflow is cancelled.
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(10);

    public async Task RenderAsync(
        string filePath,
        int subsongIndex,
        TimeSpan duration,
        string outputWavPath,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        if (duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(duration),
                $"'{Path.GetFileName(filePath)}' (subsong {subsongIndex}) has no known length, so there is nothing " +
                "to tell the renderer when to stop. Check the HVSC song-lengths path in Retro settings.");
        }

        await Task.Run(
            () => Render(filePath, subsongIndex, duration, outputWavPath, progress, cancellationToken),
            cancellationToken);
    }

    private void Render(
        string filePath,
        int subsongIndex,
        TimeSpan duration,
        string outputWavPath,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        // SID and AY agents resolve their worker factory through the bootstrap, which until now was only ever
        // initialised by RetroMediaLibrary on load — so a render reaching this point before the library had
        // loaded (a workflow recovered after a restart) would throw for those formats while MOD/XM sailed
        // through. Initialize is idempotent and cheap, so the renderer stands on its own instead.
        NostalgicPlayerBootstrap.Initialize(settings);

        var agent = registry.CreateAgent(filePath)
                    ?? throw new InvalidOperationException($"No retro agent can play '{filePath}'.");

        using var provider = new RetroPcmProvider(agent, filePath, subsongIndex,
            stereoSeparation: settings.StereoSeparation, renderPriority: ThreadPriority.Normal, logger: logger);

        var targetBytes = PcmTiming.BytesForTime(duration, provider.Format);

        try
        {
            using var output = new FileStream(outputWavPath, FileMode.Create, FileAccess.Write, FileShare.None);
            WriteWavHeader(output, provider.Format);

            provider.StartRendering();

            long written = 0;
            var lastData = DateTime.UtcNow;

            while (written < targetBytes)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var (data, hasEnded) = provider.FillBuffer();

                if (data.Length > 0)
                {
                    // The last chunk is trimmed to the exact byte budget: the provider renders in whole ticks,
                    // so the final one all but always overshoots the requested duration.
                    var take = (int)Math.Min(data.Length, targetBytes - written);
                    output.Write(data, 0, take);
                    written += take;
                    lastData = DateTime.UtcNow;
                    progress?.Report((double)written / targetBytes);
                }
                else if (DateTime.UtcNow - lastData > StallTimeout)
                {
                    throw new InvalidOperationException(
                        $"Rendering '{filePath}' (subsong {subsongIndex}) stalled with no audio for " +
                        $"{StallTimeout.TotalSeconds:0}s.");
                }

                // A tune that genuinely ends before its stated length (a module playing through once, unlike a
                // SID that loops) is not an error — the file is simply as long as the music is.
                if (hasEnded)
                {
                    logger.LogDebug(
                        "'{Path}' subsong {Subsong} ended after {Rendered} of {Requested}",
                        filePath, subsongIndex,
                        PcmTiming.TimeForBytes(written, provider.Format), duration);
                    break;
                }

                if (data.Length == 0)
                {
                    Thread.Sleep(5);
                }
            }

            provider.StopRendering();
            PatchWavSizes(output, written);
        }
        catch
        {
            // Never leave a truncated WAV behind under the caller's chosen name: it would read as a complete
            // render, and the encode node downstream would happily encode the fragment.
            provider.StopRendering();
            TryDelete(outputWavPath);
            throw;
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to clean up partial render '{Path}'", path);
        }
    }

    // Canonical 44-byte RIFF/WAVE header for interleaved integer PCM. The two length fields are written as
    // zero and patched once the true rendered length is known (PatchWavSizes).
    //
    // The sample width is taken from the provider's own format rather than assumed: the same provider type
    // also feeds the playback bus, which runs on float, and a header that hardcoded 16 would silently
    // mislabel such a render as half its real length. Float renders are rejected outright — WAVE needs a
    // different format tag for them, and nothing asks for one.
    private static void WriteWavHeader(Stream stream, PcmFormat format)
    {
        if (format.SampleFormat != PcmSampleFormat.S16Le)
        {
            throw new NotSupportedException(
                $"The WAV renderer writes 16-bit PCM; it was handed {format.SampleFormat}");
        }

        var sampleRate = format.SampleRate;
        var bitsPerSample = (short)(format.BytesPerSample * 8);
        var blockAlign = (short)format.BytesPerFrame;

        using var writer = new BinaryWriter(stream, Encoding.ASCII, true);
        writer.Write("RIFF"u8);
        writer.Write(0);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)format.ChannelCount);
        writer.Write(sampleRate);
        writer.Write(sampleRate * blockAlign);
        writer.Write(blockAlign);
        writer.Write(bitsPerSample);
        writer.Write("data"u8);
        writer.Write(0);
    }

    private static void PatchWavSizes(Stream stream, long dataBytes)
    {
        using var writer = new BinaryWriter(stream, Encoding.ASCII, true);

        stream.Position = 4;
        writer.Write((int)(36 + dataBytes));

        stream.Position = 40;
        writer.Write((int)dataBytes);
    }
}