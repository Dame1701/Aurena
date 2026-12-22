// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.CdRipper;
using AudioTransformation.Plugin.Data.Models;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Task = System.Threading.Tasks.Task;

namespace AudioTransformation.Plugin.Tests;

/// <summary>
///     Opt-in: only runs with <c>AURENA_DISC_TESTS=1</c> set AND an audio CD in the drive. Gated on an explicit
///     env var rather than on the device node existing, because a drive with no disc in it is indistinguishable
///     from a drive with one until the rip fails — an opt-in says "I have loaded a disc" unambiguously.
///     Drives the whole live path: cdparanoia rip → shared IAudioEncoder → tag stamp.
/// </summary>
public sealed class RealDiscRipTests : IDisposable
{
    private const string Device = "/dev/cdrom";
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"aurena-realrip-{Guid.NewGuid():N}");

    public RealDiscRipTests()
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

    [DiscRequiredFact]
    public async Task RipThenEncode_ProducesAPlayableFlac()
    {
        Assert.True(File.Exists(Device), $"no optical device at {Device}");

        var descriptor = new FlacFormatDescriptor();
        var settings = new CdRipperSettings
        {
            Device = Device,
            ParanoiaMode = ParanoiaMode.None
        };
        var service = new LinuxDiscService(
            new HttpClient(),
            NullLogger<LinuxDiscService>.Instance,
            settings,
            Substitute.For<IRateLimiterRegistry>(),
            TestGStreamer.Runtime);

        var track = new DiscTrack
        {
            Number = 3, // the shortest track on the test disc
            Title = "Smoke Test Title",
            Artist = "Smoke Test Artist",
            AlbumArtist = "Smoke Test Album Artist",
            DiscNumber = 1,
            Duration = TimeSpan.FromSeconds(137)
        };

        var wav = Path.Combine(_root, "track03.wav");
        var output = Path.Combine(_root, "track03.flac");
        var ripProgress = new List<double>();
        var encodeProgress = new List<double>();

        // The two real workflow steps, run back to back exactly as cd-rip → encode does.
        await service.RipTrackToWavAsync(
            track, Device, wav, new Progress<double>(p => ripProgress.Add(p)), CancellationToken.None);

        Assert.True(File.Exists(wav), "the raw rip produced no WAV");
        Assert.Equal("RIFF"u8.ToArray(), (await File.ReadAllBytesAsync(wav))[..4]);

        await new GStreamerAudioEncoder(TestGStreamer.Runtime, [descriptor], NullLogger<GStreamerAudioEncoder>.Instance).EncodeAsync(
            wav, output,
            new EncodingProfileItem
            {
                Id = Guid.NewGuid(),
                Name = "FLAC",
                Format = EncodingFormat.Flac,
                Data = descriptor.CreateDefaultData()
            },
            new Progress<double>(p => encodeProgress.Add(p)), CancellationToken.None);

        Assert.True(File.Exists(output), "no output file was produced");
        var bytes = await File.ReadAllBytesAsync(output);
        Assert.Equal("fLaC"u8.ToArray(), bytes[..4]);
        Assert.True(bytes.Length > 1_000_000, $"output was only {bytes.Length} bytes for ~2 minutes of audio");

        // Each step now reports its own unscaled 0..1 — the old composite's half-and-half split is gone.
        Assert.Contains(ripProgress, p => p is > 0 and < 1);
        Assert.Contains(encodeProgress, p => p is > 0 and <= 1);
    }
}