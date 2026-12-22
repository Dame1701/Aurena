// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Xunit;
using Xunit.Abstractions;

namespace Ay.Tests;

// Loader coverage for the .psg register-dump format. Most of it runs against hand-built streams, because the
// behaviour that matters — which frame a write lands in, what 0xFE repeats, what the envelope flag means — is
// invisible in a real file; the committed fixture then proves the same rules against a real dump.
//   dotnet test --filter PsgModuleLoaderTests -l "console;verbosity=detailed"
public sealed class PsgModuleLoaderTests(ITestOutputHelper output)
{
    private const string Fixture = "Spectrum/Games/ShortCircuit.psg";

    // Header: "PSG" 0x1A, version, player frequency (0 = the 50 Hz default), then 10 reserved bytes.
    private static byte[] Psg(byte frameRate, params byte[] body) => Psg(frameRate, new byte[10], body);

    // The same, with the reserved block supplied — where a machine marker lives.
    private static byte[] Psg(byte frameRate, byte[] reserved, params byte[] body)
    {
        var data = new List<byte> { 0x50, 0x53, 0x47, 0x1A, 0x00, frameRate };
        data.AddRange(reserved);
        data.AddRange(body);
        return data.ToArray();
    }

    // The machine marker a dumper writes into the reserved bytes: a 3-char machine tag, a tag version, then
    // the AY clock in Hz as a little-endian uint32.
    internal static byte[] MachineMarker(string tag, byte version = 1, uint chipClockHz = 0)
    {
        var reserved = new byte[10];
        System.Text.Encoding.ASCII.GetBytes(tag).CopyTo(reserved, 0);
        reserved[3] = version;
        BitConverter.GetBytes(chipClockHz).CopyTo(reserved, 4);
        return reserved;
    }

    [Fact]
    public void Writes_land_in_the_frame_they_were_recorded_in()
    {
        var module = PsgModuleLoader.Load(Psg(0,
            0xFF, 0x00, 0x10, 0x08, 0x0F, // frame 0: tone A low = 0x10, channel A volume = 15
            0xFF, 0x00, 0x20, //             frame 1: tone A low = 0x20, volume carried over
            0xFD));

        Assert.Equal(2, module.FrameCount);
        Assert.Equal(0x10, module.FrameAt(0)[0]);
        Assert.Equal(0x0F, module.FrameAt(0)[8]);

        // The dump records writes, not state: a register left alone keeps the value it had.
        Assert.Equal(0x20, module.FrameAt(1)[0]);
        Assert.Equal(0x0F, module.FrameAt(1)[8]);
    }

    [Fact]
    public void A_multiple_frame_token_repeats_the_register_state_four_frames_at_a_time()
    {
        var module = PsgModuleLoader.Load(Psg(0,
            0xFF, 0x00, 0x20, // frame 0
            0xFE, 0x02, //       8 more frames of the same state
            0xFD));

        Assert.Equal(9, module.FrameCount);
        for (var frame = 0; frame < module.FrameCount; frame++)
        {
            Assert.Equal(0x20, module.FrameAt(frame)[0]);
        }
    }

    [Fact]
    public void The_envelope_flag_marks_only_the_frames_that_rewrote_r13()
    {
        var module = PsgModuleLoader.Load(Psg(0,
            0xFF, 0x0D, 0x0A, // frame 0 sets the envelope shape
            0xFF, 0x00, 0x20, // frame 1 leaves it alone — the shape value is still 0x0A
            0xFD));

        Assert.Equal(0x0A, module.FrameAt(0)[13]);
        Assert.Equal(0x0A, module.FrameAt(1)[13]);

        // Rewriting R13 restarts the envelope even with an unchanged value, so the flag has to be per frame:
        // if it leaked into frame 1 the envelope would restart every frame and the tune would buzz.
        Assert.True(module.EnvelopeShapeWritten[0]);
        Assert.False(module.EnvelopeShapeWritten[1]);
    }

    [Fact]
    public void Io_port_and_undefined_selectors_are_skipped_with_their_value_byte()
    {
        // Registers 14/15 are the chip's I/O ports, not sound; 0x10 and up are undefined. All three must be
        // consumed whole — swallowing the selector but leaving the value behind would desync the whole stream.
        var module = PsgModuleLoader.Load(Psg(0,
            0xFF, 0x0E, 0x55, 0x0F, 0x66, 0x10, 0x77, 0x00, 0x20,
            0xFD));

        Assert.Equal(1, module.FrameCount);
        Assert.Equal(0x20, module.FrameAt(0)[0]);
    }

    [Fact]
    public void A_non_zero_header_frequency_sets_the_frame_rate()
    {
        var module = PsgModuleLoader.Load(Psg(100, 0xFF, 0x00, 0x20, 0xFD));

        Assert.Equal(100.0, module.FrameRateHz);
    }

    [Fact]
    public void A_stream_that_ends_mid_write_keeps_the_frames_it_did_record()
    {
        var module = PsgModuleLoader.Load(Psg(0, 0xFF, 0x00, 0x20, 0xFF, 0x00)); // truncated: no value byte

        Assert.Equal(2, module.FrameCount);
        Assert.Equal(0x20, module.FrameAt(1)[0]);
    }

    [Fact]
    public void A_dump_with_no_frames_is_rejected()
    {
        var ex = Assert.Throws<AyFormatException>(() => PsgModuleLoader.Load(Psg(0, 0xFD)));
        output.WriteLine(ex.Message);
    }

    [Fact]
    public void A_file_without_the_psg_signature_is_rejected()
    {
        var ayFixture = File.ReadAllBytes(Fixtures.All().First());

        Assert.False(PsgModuleLoader.IsPsgFile(ayFixture));
        Assert.Throws<AyFormatException>(() => PsgModuleLoader.Load(ayFixture));
    }

    [Fact]
    public void The_fixture_parses_to_its_recorded_frames()
    {
        var path = Fixtures.Get(Fixture);
        var module = PsgModuleLoader.Load(File.ReadAllBytes(path));

        output.WriteLine($"{Fixture}: {module.FrameCount} frames @ {module.FrameRateHz} Hz " +
                         $"= {module.FrameCount / module.FrameRateHz:F2} s");

        Assert.Equal(50.0, module.FrameRateHz);
        Assert.Equal(9207, module.FrameCount);
        Assert.Equal(module.FrameCount * 14, module.Registers.Length);

        // The dump's opening frame: tone A = 0x00C8, mixer = 0x38 (tones only), and an envelope-shape write.
        Assert.Equal(0xC8, module.FrameAt(0)[0]);
        Assert.Equal(0x00, module.FrameAt(0)[1]);
        Assert.Equal(0x38, module.FrameAt(0)[7]);
        Assert.True(module.EnvelopeShapeWritten[0]);
    }

    [Fact]
    public void An_unmarked_dump_declares_no_machine_and_plays_at_the_spectrum_clock()
    {
        var module = PsgModuleLoader.Load(Psg(0, 0xFF, 0x00, 0x20, 0xFD));

        // Nothing in a bare PSG says which machine it came off, and the clock PSG tooling has always assumed
        // is the Spectrum's — so that is what an unmarked dump's periods are read against.
        Assert.Equal(AyTargetMachine.Unknown, module.Machine);
        Assert.Equal(1_773_400, module.ChipClockHz);
    }

    [Fact]
    public void A_dump_marked_cpc_declares_the_amstrad_and_its_clock()
    {
        var module = PsgModuleLoader.Load(
            Psg(0, MachineMarker("CPC", chipClockHz: 1_000_000), 0xFF, 0x00, 0x20, 0xFD));

        Assert.Equal(AyTargetMachine.Cpc, module.Machine);
        Assert.Equal(1_000_000, module.ChipClockHz);
    }

    [Fact]
    public void A_marker_that_leaves_the_clock_zero_takes_the_machines_own_clock()
    {
        var module = PsgModuleLoader.Load(Psg(0, MachineMarker("CPC"), 0xFF, 0x00, 0x20, 0xFD));

        Assert.Equal(AyTargetMachine.Cpc, module.Machine);
        Assert.Equal(1_000_000, module.ChipClockHz);
    }

    [Fact]
    public void A_marker_may_name_a_clock_the_machine_does_not_have()
    {
        // What a dumper that rescales periods to the PSG convention as it writes must say: the machine is
        // still the Amstrad, but the pitch the file was written for is the Spectrum's clock.
        var module = PsgModuleLoader.Load(
            Psg(0, MachineMarker("CPC", chipClockHz: 1_773_400), 0xFF, 0x00, 0x20, 0xFD));

        Assert.Equal(AyTargetMachine.Cpc, module.Machine);
        Assert.Equal(1_773_400, module.ChipClockHz);
    }

    [Fact]
    public void A_later_tag_version_is_still_read_for_the_fields_it_shares()
    {
        var module = PsgModuleLoader.Load(
            Psg(0, MachineMarker("CPC", 2, 1_000_000), 0xFF, 0x00, 0x20, 0xFD));

        Assert.Equal(AyTargetMachine.Cpc, module.Machine);
        Assert.Equal(1_000_000, module.ChipClockHz);
    }

    [Theory]
    [InlineData("CPC", (byte)0)] //  version 0: an unmarked file's reserved block, or a writer that forgot
    [InlineData("ZXS", (byte)1)] //  a machine tag this reader doesn't know
    [InlineData("\0\0\0", (byte)1)] // a version byte alone is not a marker
    public void A_marker_that_does_not_check_out_is_treated_as_absent(string tag, byte version)
    {
        var module = PsgModuleLoader.Load(
            Psg(0, MachineMarker(tag, version, 1_000_000), 0xFF, 0x00, 0x20, 0xFD));

        Assert.Equal(AyTargetMachine.Unknown, module.Machine);
        Assert.Equal(1_773_400, module.ChipClockHz);
    }

    [Fact]
    public void The_fixture_carries_no_marker()
    {
        // It predates the marker, so it stands in for every dump already in a library: badged from the
        // extension's fallback, and still playing at the clock PSG tooling assumes.
        var module = PsgModuleLoader.Load(File.ReadAllBytes(Fixtures.Get(Fixture)));

        Assert.Equal(AyTargetMachine.Unknown, module.Machine);
        Assert.Equal(1_773_400, module.ChipClockHz);
    }

    [Fact]
    public void The_marker_is_read_from_the_bytes_the_dumper_writes()
    {
        // The wire format, spelled out: the bytes an Amstrad dumper stamps into a real file's reserved
        // block. Pinned literally, so a mistake in this test's own marker builder can't hide an offset
        // being read wrong. 40 42 0F 00 is 1000000 little-endian.
        var file = File.ReadAllBytes(Fixtures.Get(Fixture));
        byte[] marker = [0x43, 0x50, 0x43, 0x01, 0x40, 0x42, 0x0F, 0x00, 0x00, 0x00];
        marker.CopyTo(file, 0x06);

        Assert.Equal(AyTargetMachine.Cpc, PsgMachineDetector.Detect(file));

        var module = PsgModuleLoader.Load(file);
        Assert.Equal(AyTargetMachine.Cpc, module.Machine);
        Assert.Equal(1_000_000, module.ChipClockHz);

        // Still the same recording — a marker changes how it is played and badged, not what it holds.
        Assert.Equal(9207, module.FrameCount);
    }

    [Fact]
    public void The_host_reads_the_machine_from_the_header_alone()
    {
        // What the library scan calls: a dump can be hundreds of KB, and the marker is in the first 16 bytes,
        // so the scanner hands over a header rather than a file.
        var marked = Psg(0, MachineMarker("CPC", chipClockHz: 1_000_000), 0xFF, 0x00, 0x20, 0xFD);

        Assert.Equal(AyTargetMachine.Cpc, PsgMachineDetector.Detect(marked.AsSpan(0, 16)));
        Assert.Equal(AyTargetMachine.Unknown, PsgMachineDetector.Detect(Psg(0, 0xFF, 0x00, 0x20, 0xFD)));

        // A file too short to hold a header must answer Unknown, not throw — the scanner meets truncated
        // files, and a scan must not fall over on one.
        Assert.Equal(AyTargetMachine.Unknown, PsgMachineDetector.Detect(marked.AsSpan(0, 8)));
        Assert.Equal(AyTargetMachine.Unknown, PsgMachineDetector.Detect([]));
    }

    [Fact]
    public void Every_psg_fixture_parses_to_a_playable_dump()
    {
        var fixtures = Fixtures.AllPsg().ToList();
        Assert.NotEmpty(fixtures);

        foreach (var file in fixtures)
        {
            var module = PsgModuleLoader.Load(File.ReadAllBytes(file));
            Assert.True(module.FrameCount > 0, $"{Fixtures.Rel(file)}: no frames");
            Assert.Equal(module.FrameCount, module.EnvelopeShapeWritten.Length);
        }
    }
}
