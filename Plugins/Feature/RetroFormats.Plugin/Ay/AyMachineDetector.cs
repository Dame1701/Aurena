// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
///     The machine an AY file targets: detected from a <c>.ay</c> tune's replay code, or declared by a
///     <c>.psg</c> dump's machine marker (<see cref="PsgMachineDetector" />).
/// </summary>
public enum AyTargetMachine
{
    Unknown,
    Spectrum,
    Cpc
}

/// <summary>
///     What a <c>.ay</c> file was detected to be: the target machine (a whole-file property — every subsong
///     shares the same code and hardware), plus, <em>per subsong</em>, whether that subsong is pure ZX Spectrum
///     1-bit <em>beeper</em> music rather than AY-chip music. Beeper-vs-AY is orthogonal to the machine and can
///     differ between subsongs of one file (a menu of tunes where some drive the AY and some the beeper), so it
///     is resolved for each subsong separately: a subsong is beeper only when it never wrote an AY sound register
///     but drove the ULA speaker as music. A CPC always reaches the AY, so a CPC subsong is never beeper.
/// </summary>
public sealed record AyDetectionResult(AyTargetMachine Machine, IReadOnlyList<bool> BeeperBySubsong)
{
    // Whether the given subsong is beeper music. An index the detector didn't see (out of range) is treated
    // as not-beeper, so a caller's stray subsong number can never conjure a wrong badge.
    public bool IsBeeper(int subsong) =>
        subsong >= 0 && subsong < BeeperBySubsong.Count && BeeperBySubsong[subsong];
}

// Works out which machine a .ay file targets — ZX Spectrum or Amstrad CPC — which the EMUL format does not
// record in a header, and which of its subsongs are beeper rather than AY. The only authority is the replay
// code itself: AyReplayDriver resolves the machine from the first recognised AY port access (0xFFFD/0xBFFD ⇒
// Spectrum, 0xF4xx PPI ⇒ CPC), and reports the AY-write / speaker-toggle activity a beeper verdict needs. So
// we run each subsong's own Z80 for a bounded handful of 50 Hz frames and read the result. The machine is a
// whole-file property (all subsongs share the code), so the first subsong that resolves one fixes it for the
// file; the beeper verdict is taken per subsong, since a single file can hold both AY and beeper tunes.
// Cheap and one-time (the caller runs it at scan, only for .ay): an AY subsong writes the PSG on the first
// frame or two and breaks immediately; only a beeper (or silent) subsong runs the full cap. Runs the CPU only
// (RunDetectionFrame) — read from the port writes, never the audio — so it never pays the ayumi/beeper DSP.
// Kept free of any host/platform type so the .ay agent stays self-contained (upstreamable).
public static class AyMachineDetector
{
    private const int SampleRate = 44_100;
    private const int MaxFrames = 50;

    // Minimum speaker toggles over the detection window to call a tune "beeper music" rather than an
    // incidental click/border-poke. A 1-bit beeper tune drives the speaker at audio rate (many hundreds of
    // edges over these ~50 frames), so a generous floor cleanly separates real beeper music from an AY tune
    // that merely blipped the speaker and, in our replay window, happened not to reach an AY sound write.
    private const int MinBeeperToggles = 64;

    public static AyDetectionResult Detect(byte[] data)
    {
        AyModule module;
        try
        {
            module = AyModuleLoader.Load(data);
        }
        catch (AyFormatException)
        {
            // Not a parseable .ay after all — leave it unclassified for the caller to decide.
            return new AyDetectionResult(AyTargetMachine.Unknown, []);
        }

        if (module.Songs.Count == 0)
        {
            return new AyDetectionResult(AyTargetMachine.Unknown, []);
        }

        var beeperBySubsong = new bool[module.Songs.Count];
        var machine = AyTargetMachine.Unknown;

        for (var i = 0; i < module.Songs.Count; i++)
        {
            using var driver = new AyReplayDriver(module.Songs[i], SampleRate);
            for (var frame = 0; frame < MaxFrames; frame++)
            {
                driver.RunDetectionFrame();

                // An AY sound write resolves the machine (and tells us this subsong isn't beeper), so stop
                // early. A beeper (or silent) subsong resolves no machine and runs the full cap, accumulating
                // speaker toggles.
                if (driver.SawAyWrite || driver.Faulted)
                {
                    break;
                }
            }

            // Beeper only when this subsong drove the speaker as *music* (cleared the toggle threshold) and
            // never drove the AY chip.
            beeperBySubsong[i] = !driver.SawAyWrite && driver.BeeperToggleCount >= MinBeeperToggles;

            // The machine is a whole-file property, so the first subsong that resolves one fixes it for all.
            if (machine == AyTargetMachine.Unknown)
            {
                machine = driver.TargetMachine switch
                {
                    AyReplayDriver.Machine.Cpc => AyTargetMachine.Cpc,
                    AyReplayDriver.Machine.Spectrum => AyTargetMachine.Spectrum,
                    _ => AyTargetMachine.Unknown
                };
            }
        }

        // A pure 1-bit beeper tune drives the ZX Spectrum's ULA speaker as music — hardware the Amstrad CPC
        // simply lacks (a CPC always reaches the AY, so a CPC subsong is never beeper). So a file with any
        // beeper subsong is a Spectrum rip: override a CPC verdict that a stray PPI-looking port write
        // produced during the beeper replay (Manic Miner's iconic beeper title was being tagged Amstrad).
        // The machine is whole-file, so one beeper subsong settles the whole file.
        if (machine == AyTargetMachine.Cpc && Array.Exists(beeperBySubsong, isBeeper => isBeeper))
        {
            machine = AyTargetMachine.Spectrum;
        }

        // The caller maps a beeper-only (Unknown-machine) file to the far more common Spectrum.
        return new AyDetectionResult(machine, beeperBySubsong);
    }
}