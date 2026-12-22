// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using Aurena.Audio.GStreamer.Native;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.Tests;

// EncodeNodeTests substitutes IAudioEncoder, so nothing exercised the real GStreamer pipeline
// (filesrc → decodebin → audioconvert → audioresample → <profile encoder> → filesink).
// This drives it end to end on a generated WAV: the CD-rip workflow encodes rip output through
// this seam, so a silent pipeline failure here would only surface with a disc in the drive.
// Requires GStreamer + gstreamer1.0-plugins-good (flacenc) on the machine.
public sealed class GStreamerAudioEncoderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-encoder-{Guid.NewGuid():N}");

    public GStreamerAudioEncoderTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [GStreamerFact]
    public async Task EncodeAsync_TranscodesWavToFlac_AndReportsProgress()
    {

        var source = Path.Combine(_root, "tone.wav");
        WriteSineWav(source, 2);
        var destination = Path.Combine(_root, "tone.flac");

        var descriptor = new FlacFormatDescriptor();
        var encoder = new GStreamerAudioEncoder(TestGStreamer.Runtime, [descriptor], NullLogger<GStreamerAudioEncoder>.Instance);
        var profile = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "FLAC",
            Format = EncodingFormat.Flac,
            Data = descriptor.CreateDefaultData()
        };

        var reported = new List<double>();
        await encoder.EncodeAsync(source, destination, profile,
            new Progress<double>(p => reported.Add(p)), CancellationToken.None);

        Assert.True(File.Exists(destination), "the encoder produced no output file");

        // A real FLAC stream, not an empty or truncated file: the magic marker plus meaningful size.
        var written = await File.ReadAllBytesAsync(destination);
        Assert.True(written.Length > 1024, $"output was only {written.Length} bytes — pipeline likely stalled");
        Assert.Equal("fLaC"u8.ToArray(), written[..4]);

        // The workflow tab's per-node bar is driven by this; a pipeline that never reports leaves it dead.
        Assert.NotEmpty(reported);
        Assert.All(reported, p => Assert.InRange(p, 0d, 1d));
    }

    [GStreamerFact]
    public async Task EncodeAsync_CancelledToken_Throws()
    {

        var source = Path.Combine(_root, "long.wav");
        WriteSineWav(source, 60);
        var destination = Path.Combine(_root, "long.flac");

        var descriptor = new FlacFormatDescriptor();
        var encoder = new GStreamerAudioEncoder(TestGStreamer.Runtime, [descriptor], NullLogger<GStreamerAudioEncoder>.Instance);
        var profile = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "FLAC",
            Format = EncodingFormat.Flac,
            Data = descriptor.CreateDefaultData()
        };

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            encoder.EncodeAsync(source, destination, profile, null, cts.Token));
    }

    [GStreamerFact]
    public async Task EncodePcmToStreamAsync_EncodesRawPcmProgressively()
    {

        // Raw interleaved S16LE PCM (no WAV header) fed straight into the appsrc pipeline — the retro path,
        // where a tune is synthesised to PCM rather than read from a decodable file.
        var pcm = new MemoryStream(GenerateSinePcm(2));
        var output = new MemoryStream();

        var descriptor = new FlacFormatDescriptor();
        var encoder = new GStreamerAudioEncoder(TestGStreamer.Runtime, [descriptor], NullLogger<GStreamerAudioEncoder>.Instance);
        var profile = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "FLAC",
            Format = EncodingFormat.Flac,
            Data = descriptor.CreateDefaultData()
        };

        await encoder.EncodePcmToStreamAsync(pcm, 44100, 2, output, profile, 0, CancellationToken.None);

        var written = output.ToArray();
        Assert.True(written.Length > 1024, $"output was only {written.Length} bytes — pipeline likely stalled");
        Assert.Equal("fLaC"u8.ToArray(), written[..4]);
    }

    // Zero channels cannot be negotiated, so the pipeline errors while the pump is still pushing an endless
    // stream. The pump then blocks on the full appsrc queue, and the encode must still finish.
    [GStreamerFact]
    public async Task EncodePcmToStreamAsync_FinishesWhenThePipelineFailsWhileThePumpIsBlocked()
    {
        // Arrange
        var descriptor = new FlacFormatDescriptor();
        var encoder = new GStreamerAudioEncoder(TestGStreamer.Runtime, [descriptor], NullLogger<GStreamerAudioEncoder>.Instance);
        var profile = new EncodingProfileItem
        {
            Id = Guid.NewGuid(),
            Name = "FLAC",
            Format = EncodingFormat.Flac,
            Data = descriptor.CreateDefaultData()
        };

        // Act
        var encode = encoder.EncodePcmToStreamAsync(
            new EndlessSilenceStream(), 44100, 0, new MemoryStream(), profile, 0, CancellationToken.None);
        var finished = await Task.WhenAny(encode, Task.Delay(TimeSpan.FromSeconds(15))) == encode;

        // Assert
        Assert.True(finished, "the encode hung waiting for a pump blocked on a full appsrc queue");
        await Assert.ThrowsAnyAsync<Exception>(() => encode);
    }

    /// <summary>44.1 kHz 16-bit stereo sine tone as raw interleaved S16LE PCM (no container).</summary>
    private static byte[] GenerateSinePcm(int seconds)
    {
        const int sampleRate = 44100;
        const int channels = 2;
        var frames = sampleRate * seconds;

        var buffer = new byte[frames * channels * sizeof(short)];
        var offset = 0;
        for (var frame = 0; frame < frames; frame++)
        {
            var sample = (short)(Math.Sin(2 * Math.PI * 440 * frame / sampleRate) * short.MaxValue * 0.5);
            for (var channel = 0; channel < channels; channel++)
            {
                BitConverter.TryWriteBytes(buffer.AsSpan(offset), sample);
                offset += sizeof(short);
            }
        }

        return buffer;
    }

    /// <summary>Writes a 44.1 kHz 16-bit stereo sine-tone WAV — real decodable audio, no test asset needed.</summary>
    private static void WriteSineWav(string path, int seconds)
    {
        const int sampleRate = 44100;
        const short channels = 2;
        const short bitsPerSample = 16;
        var frames = sampleRate * seconds;
        var dataBytes = frames * channels * (bitsPerSample / 8);

        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var writer = new BinaryWriter(stream);

        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16); // PCM chunk size
        writer.Write((short)1); // PCM
        writer.Write(channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * (bitsPerSample / 8)); // byte rate
        writer.Write((short)(channels * (bitsPerSample / 8))); // block align
        writer.Write(bitsPerSample);
        writer.Write("data"u8);
        writer.Write(dataBytes);

        for (var frame = 0; frame < frames; frame++)
        {
            var sample = (short)(Math.Sin(2 * Math.PI * 440 * frame / sampleRate) * short.MaxValue * 0.5);
            writer.Write(sample); // left
            writer.Write(sample); // right
        }
    }
}