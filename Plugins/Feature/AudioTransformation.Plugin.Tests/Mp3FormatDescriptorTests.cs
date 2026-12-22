// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Encoding.Formats;
using AudioTransformation.Plugin.Encoding.Formats.Mp3;
using Gst;
using Microsoft.Extensions.Logging.Abstractions;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.Tests;

// Building the encoder was the one step in the MP3 path nothing exercised: the profile editor only ever
// serialises settings, and every encode test substitutes IAudioEncoder or uses FLAC. So a descriptor naming
// properties lamemp3enc does not have threw on the first real MP3 encode and nowhere else — it set "vbr",
// "vbr-quality" and the vbr-*-bitrate clamps, which belong to the long-deprecated "lame" element, not to
// lamemp3enc. That element expresses the same thing as target/cbr/quality/bitrate.
//
// Requires GStreamer + gstreamer1.0-plugins-ugly (lamemp3enc) on the machine.
public sealed class Mp3FormatDescriptorTests
{
    private static string DataFor(Mp3ProfileSettings settings) =>
        JsonSerializer.Serialize(settings, EncodingJsonContext.Default.Mp3ProfileSettings);

    // One per mode rather than a Theory: Mp3Mode is internal, and a mode is not worth making public over.
    [GStreamerFact]
    public void ConstantBitrate_BuildsAnEncoder() => AssertBuilds(Mp3Mode.CBR);

    [GStreamerFact]
    public void VariableBitrate_BuildsAnEncoder() => AssertBuilds(Mp3Mode.VBR);

    [GStreamerFact]
    public void AverageBitrate_BuildsAnEncoder() => AssertBuilds(Mp3Mode.ABR);

    private static void AssertBuilds(Mp3Mode mode)
    {
        Application.Init(); // idempotent

        var encoder = new Mp3FormatDescriptor()
            .BuildGStreamerEncoder(DataFor(new Mp3ProfileSettings
            {
                Mode = mode
            }));

        Assert.NotNull(encoder);
    }

    [GStreamerFact]
    public void TheDefaultProfile_BuildsAnEncoder()
    {
        Application.Init();

        var descriptor = new Mp3FormatDescriptor();

        Assert.NotNull(descriptor.BuildGStreamerEncoder(descriptor.CreateDefaultData()));
    }

    [GStreamerFact]
    public async Task EncodingToMp3_ProducesAPlayableFile()
    {
        // The build-only tests above would still pass if the properties were set to nonsense, so this drives
        // the whole pipeline and checks real audio came out the other end.
        Application.Init();

        var root = Path.Combine(Path.GetTempPath(), $"aurena-mp3-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);

        try
        {
            var source = Path.Combine(root, "tone.wav");
            WriteSineWav(source, 2);
            var destination = Path.Combine(root, "tone.mp3");

            var descriptor = new Mp3FormatDescriptor();
            var encoder = new GStreamerAudioEncoder(
                TestGStreamer.Runtime,
                [descriptor], NullLogger<GStreamerAudioEncoder>.Instance);

            await encoder.EncodeAsync(
                source, destination,
                new EncodingProfileItem
                {
                    Id = Guid.NewGuid(),
                    Name = "MP3",
                    Format = EncodingFormat.Mp3,
                    Data = descriptor.CreateDefaultData()
                },
                null, CancellationToken.None);

            Assert.True(File.Exists(destination));
            Assert.True(new FileInfo(destination).Length > 1024, "the MP3 holds no meaningful audio");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [GStreamerFact]
    public async Task TheChosenBitrate_ActuallyReachesTheEncoder()
    {
        // Building an encoder proves only that the properties exist. If "target" were left on its default
        // (quality), lamemp3enc would ignore "bitrate" entirely and 320 and 96 would come out the same size
        // — so the settings would look honoured while doing nothing, which is how the original bug hid.
        Application.Init();

        var root = Path.Combine(Path.GetTempPath(), $"aurena-mp3-rate-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);

        try
        {
            var source = Path.Combine(root, "tone.wav");
            WriteSineWav(source, 3);

            var high = await EncodedSize(source, Path.Combine(root, "high.mp3"), 320);
            var low = await EncodedSize(source, Path.Combine(root, "low.mp3"), 96);

            Assert.True(high > low * 2, $"320kbps ({high} bytes) should dwarf 96kbps ({low} bytes)");
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static async Task<long> EncodedSize(string source, string destination, int bitrate)
    {
        var descriptor = new Mp3FormatDescriptor();
        var encoder = new GStreamerAudioEncoder(TestGStreamer.Runtime, [descriptor], NullLogger<GStreamerAudioEncoder>.Instance);

        await encoder.EncodeAsync(
            source, destination,
            new EncodingProfileItem
            {
                Id = Guid.NewGuid(),
                Name = $"MP3 {bitrate}",
                Format = EncodingFormat.Mp3,
                Data = DataFor(new Mp3ProfileSettings
                {
                    Mode = Mp3Mode.CBR,
                    CbrBitrate = bitrate
                })
            },
            null, CancellationToken.None);

        return new FileInfo(destination).Length;
    }

    private static void WriteSineWav(string path, int seconds)
    {
        const int sampleRate = 44100;
        const int channels = 2;
        var frames = sampleRate * seconds;
        var dataBytes = frames * channels * sizeof(short);

        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var writer = new BinaryWriter(stream);

        writer.Write("RIFF"u8);
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * sizeof(short));
        writer.Write((short)(channels * sizeof(short)));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(dataBytes);

        for (var i = 0; i < frames; i++)
        {
            var sample = (short)(Math.Sin(2 * Math.PI * 440 * i / sampleRate) * 8000);
            writer.Write(sample);
            writer.Write(sample);
        }
    }
}