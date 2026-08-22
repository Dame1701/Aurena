// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Agent.Player.Ay;
using Xunit;

namespace Ay.Tests;

// Guards the beeper detector's toggle-count threshold: a tune that merely *clicks* the speaker a handful of
// times (a menu blip, a border poke that flips bit 4) must not be counted as beeper music. Real beeper tunes
// drive the speaker at audio rate (hundreds to tens of thousands of edges over the detection window — see the
// AyMachineDetectorTests fixtures), so counting the toggles, not just noticing one, is what stops an AY tune
// that happens not to reach an AY sound write in the window from being mis-badged "BEEPER".
public class AyBeeperToggleTests
{
    // A minimal .ay init routine that toggles the ULA speaker (bit 4 of port 0xFE) exactly five times and
    // returns. It never touches an AY port, so the driver stays machine-Unknown and records no AY write.
    //   LD A,#10 : OUT (#FE),A   ; speaker high  (toggle 1)
    //   XOR A    : OUT (#FE),A   ; speaker low   (toggle 2)
    //   LD A,#10 : OUT (#FE),A   ;               (toggle 3)
    //   XOR A    : OUT (#FE),A   ;               (toggle 4)
    //   LD A,#10 : OUT (#FE),A   ;               (toggle 5)
    //   RET
    private static readonly byte[] FiveClicks =
    [
        0x3E, 0x10, 0xD3, 0xFE,
        0xAF, 0xD3, 0xFE,
        0x3E, 0x10, 0xD3, 0xFE,
        0xAF, 0xD3, 0xFE,
        0x3E, 0x10, 0xD3, 0xFE,
        0xC9
    ];

    [Fact]
    public void A_handful_of_speaker_clicks_is_not_beeper_music()
    {
        var song = new AySong(
            Name: "clicks",
            SongLength: 0,
            FadeLength: 0,
            StackAddress: 0xFF00,
            InitAddress: 0x8000,
            InterruptAddress: 0,
            HiReg: 0,
            LoReg: 0,
            Blocks: [new AyMemoryBlock(0x8000, FiveClicks)]);

        using var driver = new AyReplayDriver(song, 44_100);
        for (var frame = 0; frame < 50; frame++)
        {
            driver.RunDetectionFrame();
            if (driver.SawAyWrite || driver.Faulted)
            {
                break;
            }
        }

        Assert.False(driver.SawAyWrite);
        // The clicks are counted (not merely noticed), and stay far below the music threshold the detector
        // applies — so this tune falls back to its "AY" badge rather than being mis-flagged beeper.
        Assert.Equal(5, driver.BeeperToggleCount);
    }
}
