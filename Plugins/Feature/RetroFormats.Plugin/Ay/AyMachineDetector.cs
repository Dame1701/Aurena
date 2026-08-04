// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>The machine a <c>.ay</c> tune targets, as detected from its replay code.</summary>
public enum AyTargetMachine
{
    Unknown,
    Spectrum,
    Cpc
}

// Works out which machine a .ay tune targets — ZX Spectrum or Amstrad CPC — which the EMUL format does not
// record in a header. The only authority is the replay code itself: AyReplayDriver resolves the machine
// from the first recognised AY port access (0xFFFD/0xBFFD ⇒ Spectrum, 0xF4xx PPI ⇒ CPC). So we run the
// tune's own Z80 for a bounded handful of 50 Hz frames until it touches a port, then read the result.
// Cheap and one-time (the caller runs it at scan, only for .ay): init code writes to the PSG on the very
// first frame or two, so the loop nearly always breaks immediately; the cap is just a safety net. Runs the
// CPU only (RunDetectionFrame) — a machine is read from the port writes, never the audio — so it never pays
// the ayumi/beeper DSP; that matters for pure-beeper tunes, which resolve no machine and so run the full cap.
// Kept free of any host/platform type so the .ay agent stays self-contained (upstreamable).
public static class AyMachineDetector
{
    private const int SampleRate = 44_100;
    private const int MaxFrames = 50;

    public static AyTargetMachine Detect(byte[] data)
    {
        AyModule module;
        try
        {
            module = AyModuleLoader.Load(data);
        }
        catch (AyFormatException)
        {
            // Not a parseable .ay after all — leave it unclassified for the caller to decide.
            return AyTargetMachine.Unknown;
        }

        if (module.Songs.Count == 0)
        {
            return AyTargetMachine.Unknown;
        }

        var song = module.Songs[Math.Clamp(module.FirstSong, 0, module.Songs.Count - 1)];
        var driver = new AyReplayDriver(song, SampleRate);
        try
        {
            for (var frame = 0; frame < MaxFrames; frame++)
            {
                driver.RunDetectionFrame();
                if (driver.TargetMachine != AyReplayDriver.Machine.Unknown || driver.Faulted)
                {
                    break;
                }
            }

            return driver.TargetMachine switch
            {
                AyReplayDriver.Machine.Cpc => AyTargetMachine.Cpc,
                AyReplayDriver.Machine.Spectrum => AyTargetMachine.Spectrum,
                _ => AyTargetMachine.Unknown
            };
        }
        finally
        {
            driver.Dispose();
        }
    }
}