// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Interfaces;
using Polycode.NostalgicPlayer.Kit.Streams;
using RetroFormats.Plugin.Engine;
using Xunit;
using Xunit.Abstractions;

namespace Ay.Tests;

// The .psg worker and driver: duration, playback, seeking, and that neither AY agent claims the other's
// format (both live in one assembly, and the registry picks between them by content).
//   dotnet test --filter PsgWorkerTests -l "console;verbosity=detailed"
public sealed class PsgWorkerTests(ITestOutputHelper output)
{
    private const string Fixture = "Spectrum/Games/ShortCircuit.psg";
    private const int SampleRate = 44100;

    private static PlayerFileInfo OpenFileInfo(string file, out SimpleLoader loader, out Stream stream)
    {
        loader = new SimpleLoader(file);
        stream = loader.OpenFile();
        return new PlayerFileInfo(file, new ModuleStream(stream, false), loader);
    }

    private static AgentResult Load(PsgWorker worker, string file)
    {
        var fileInfo = OpenFileInfo(file, out var loader, out var stream);
        using (loader)
        using (stream)
        {
            return worker.Load(fileInfo, out _);
        }
    }

    [Fact]
    public void Duration_is_the_recorded_frame_count_not_a_fallback_length()
    {
        var worker = new PsgWorker(new TestSettingsFactory());
        Assert.Equal(AgentResult.Ok, Load(worker, Fixtures.Get(Fixture)));

        var durations = worker.CalculateDuration();
        output.WriteLine($"{Fixture}: {durations[0].TotalTime}");

        // 9207 frames at 50 Hz = 184.14 s, which DurationInfo rounds to the second as it does for every
        // agent. A dump always knows its own length, so the unknown-length default that .ay tunes fall back
        // to must never come into it.
        Assert.Single(durations);
        Assert.Equal(TimeSpan.FromSeconds(184), durations[0].TotalTime);
    }

    [Fact]
    public void A_dump_has_one_subsong()
    {
        var worker = new PsgWorker(new TestSettingsFactory());
        Assert.Equal(AgentResult.Ok, Load(worker, Fixtures.Get(Fixture)));

        Assert.Equal(1, worker.SubSongs.Number);
    }

    [Fact]
    public void The_two_ay_agents_do_not_claim_each_others_format()
    {
        var psgPath = Fixtures.Get(Fixture);
        var ayPath = Fixtures.All().First();

        var psgInfo = OpenFileInfo(psgPath, out var psgLoader, out var psgStream);
        var ayInfo = OpenFileInfo(ayPath, out var ayLoader, out var ayStream);

        using (psgLoader)
        using (psgStream)
        using (ayLoader)
        using (ayStream)
        {
            var psgWorker = new PsgWorker(new TestSettingsFactory());
            var ayWorker = new AyWorker(new TestSettingsFactory());

            Assert.Equal(AgentResult.Ok, psgWorker.Identify(psgInfo));
            Assert.Equal(AgentResult.Unknown, psgWorker.Identify(ayInfo));
            Assert.Equal(AgentResult.Ok, ayWorker.Identify(ayInfo));
            Assert.Equal(AgentResult.Unknown, ayWorker.Identify(psgInfo));
        }
    }

    [Fact]
    public void The_driver_renders_audible_frames()
    {
        var module = PsgModuleLoader.Load(File.ReadAllBytes(Fixtures.Get(Fixture)));
        using var driver = new PsgReplayDriver(module, SampleRate);

        var left = new short[SampleRate];
        var right = new short[SampleRate];
        long nonZero = 0;

        for (var frame = 0; frame < 250; frame++) // 5 s
        {
            var count = driver.RenderFrame(left, right);
            Assert.Equal(SampleRate / 50, count);
            for (var i = 0; i < count; i++)
            {
                if (left[i] != 0 || right[i] != 0)
                {
                    nonZero++;
                }
            }
        }

        output.WriteLine($"{Fixture}: nonZero={nonZero} after 250 frames, frameIndex={driver.FrameIndex}");
        Assert.Equal(250, driver.FrameIndex);
        Assert.True(nonZero > 0, "the driver rendered silence");
    }

    // A steady tone at a known period: the AY divides its input clock by 16 and by the period, so the pitch
    // that comes out is the proof of which clock the chip was given. The same dump marked Amstrad must sound
    // 9.9 semitones below the unmarked reading of it -- 1.0 MHz against 1.7734 MHz.
    [Theory]
    [InlineData(null, 554.2)] //        unmarked: the Spectrum clock, 1773400 / (16 * 200)
    [InlineData("CPC", 312.5)] //       marked Amstrad CPC: 1000000 / (16 * 200)
    [InlineData("CPC", 554.2, 1_773_400u)] // marked Amstrad, but declaring the clock it was written for
    public void The_declared_clock_sets_the_pitch(string? tag, double expectedHz, uint declaredClock = 0)
    {
        const int period = 200;
        var reserved = tag == null
            ? new byte[10]
            : PsgModuleLoaderTests.MachineMarker(tag, chipClockHz: declaredClock);

        // One frame of setup -- tone A only, full volume -- then 150 frames (3 s) of holding that note.
        var body = new List<byte>
        {
            0xFF,
            0x00, period & 0xFF, // R0: tone A period, low
            0x01, period >> 8, //   R1: tone A period, high
            0x07, 0x3E, //          R7: mixer, tone A enabled and nothing else
            0x08, 0x0F, //          R8: channel A at full volume
            0xFE, 150 / 4 //        hold it
        };

        var header = new List<byte> { 0x50, 0x53, 0x47, 0x1A, 0x00, 0x00 };
        header.AddRange(reserved);
        header.AddRange(body);
        header.Add(0xFD);

        var module = PsgModuleLoader.Load(header.ToArray());
        using var driver = new PsgReplayDriver(module, SampleRate);

        var left = new short[SampleRate];
        var right = new short[SampleRate];
        var samples = new List<short>();
        for (var frame = 0; frame < module.FrameCount; frame++)
        {
            var count = driver.RenderFrame(left, right);
            samples.AddRange(left.Take(count));
        }

        var measured = FundamentalHz(samples, SampleRate);
        output.WriteLine($"tag={tag ?? "(none)"} clock={module.ChipClockHz} measured={measured:F1} Hz " +
                         $"(expected {expectedHz:F1})");

        Assert.InRange(measured, expectedHz * 0.98, expectedHz * 1.02);
    }

    // The frequency of a square wave, by counting how often it crosses its own mean. The AY's output is not
    // centred on zero (one channel swings between silence and full), so counting zero crossings would not do.
    private static double FundamentalHz(List<short> samples, int sampleRate)
    {
        // Skip the first frame: the chip starts from silence, and that edge is not part of the tone.
        var tone = samples.Skip(sampleRate / 50).ToList();
        var mean = tone.Average(s => (double)s);

        var crossings = 0;
        for (var i = 1; i < tone.Count; i++)
        {
            if (tone[i - 1] < mean != tone[i] < mean)
            {
                crossings++;
            }
        }

        return crossings / 2.0 / (tone.Count / (double)sampleRate);
    }

    [Fact]
    public void Seeking_jumps_straight_to_a_frame_and_stops_at_the_end()
    {
        var module = PsgModuleLoader.Load(File.ReadAllBytes(Fixtures.Get(Fixture)));
        using var driver = new PsgReplayDriver(module, SampleRate);

        var left = new short[SampleRate];
        var right = new short[SampleRate];

        driver.SeekToFrame(5000);
        Assert.Equal(5000, driver.FrameIndex);
        Assert.True(driver.RenderFrame(left, right) > 0);

        // Backwards too: every frame carries its whole register state, so neither direction replays anything.
        driver.SeekToFrame(100);
        Assert.Equal(100, driver.FrameIndex);
        Assert.True(driver.RenderFrame(left, right) > 0);

        // The last frame renders; past it there is nothing — a dump has no loop point.
        driver.SeekToFrame(module.FrameCount - 1);
        Assert.True(driver.RenderFrame(left, right) > 0);
        Assert.Equal(0, driver.RenderFrame(left, right));
    }

    [Fact]
    public void Silent_seek_positions_playback_by_time()
    {
        var worker = new PsgWorker(new TestSettingsFactory());
        Assert.Equal(AgentResult.Ok, Load(worker, Fixtures.Get(Fixture)));

        var channels = new DirectPcmChannel[IChannel.MaxNumberOfChannels];
        for (var i = 0; i < channels.Length; i++)
        {
            channels[i] = new DirectPcmChannel();
        }

        worker.VirtualChannels = channels;
        Assert.True(worker.InitSound(0, out _));
        worker.SetOutputFormat(SampleRate, 2);

        worker.SeekSilent(TimeSpan.FromSeconds(100));
        worker.Play();

        Assert.False(worker.HasEndReached);
        Assert.True(channels[0].GetSampleLength() > 0, "no audio reached the channels after a silent seek");

        // Seeking past the end leaves nothing to play, which is what ends the track rather than looping it.
        worker.SeekSilent(TimeSpan.FromSeconds(9207 / 50.0));
        worker.Play();
        Assert.True(worker.HasEndReached);
    }
}
