// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using RetroSound.Core.Models;

namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
///     Parses the <c>.psg</c> file format into a <see cref="PsgModule" />.
/// </summary>
/// <remarks>
///     A PSG file is a recording of what a tune wrote to the AY chip, frame by frame, rather than code to run —
///     so unlike <c>.ay</c> there is no Z80 and no replay routine here, just a stream to expand.
///     <para>
///         Header (16 bytes): 0x00 <c>"PSG"</c> · 0x03 0x1A · 0x04 FileVersion · 0x05 PlayerFrequency in Hz
///         (0 = the 50 Hz default) · 0x06-0x0F reserved. The data that follows is a stream of one-byte tokens:
///         0xFF starts a frame, 0xFE is followed by a count of <em>four-frame</em> groups to repeat the current
///         register state for, 0xFD ends the tune, and anything else is a register number followed by its value.
///     </para>
///     <para>
///         Registers 14 and 15 are the chip's I/O ports rather than sound, and selector bytes above 15 are
///         undefined; both are consumed (value byte included) and ignored. A truncated file simply ends — the
///         frames read so far still play, which is what every other PSG player does.
///     </para>
///     <para>
///         The reserved bytes may carry a machine marker (see <see cref="PsgMachineDetector" />), which fixes
///         the chip clock. Without one the clock is the Spectrum's, because that is the clock PSG tooling has
///         always assumed and so the one a dump's periods were computed against — an unmarked file plays the
///         same whatever machine the host decides to badge it as.
///     </para>
/// </remarks>
internal static class PsgModuleLoader
{
    private const int HeaderSize = 16;
    private const int FrameRateOffset = 0x05;
    private const double DefaultFrameRateHz = 50.0;

    private const byte EndOfMusic = 0xFD;
    private const byte MultipleFrames = 0xFE;
    private const byte FrameStart = 0xFF;

    // One 0xFE count unit is four frames, not one.
    private const int FramesPerMultipleUnit = 4;

    // R13 is the envelope shape; a write to it restarts the envelope, which the frame has to carry.
    private const int EnvelopeShapeRegister = 13;

    private static readonly byte[] PsgSignature = "PSG\x1a"u8.ToArray();

    /// <summary>
    ///     Cheap header check used by the agent registry to claim <c>.psg</c> files without a full parse.
    /// </summary>
    public static bool IsPsgFile(ReadOnlySpan<byte> data) =>
        data.Length >= PsgSignature.Length && data[..PsgSignature.Length].SequenceEqual(PsgSignature);

    public static PsgModule Load(byte[] data)
    {
        if (!IsPsgFile(data) || data.Length < HeaderSize)
        {
            throw new AyFormatException("Not a PSG (.psg) register dump.");
        }

        var frameRate = data[FrameRateOffset] == 0 ? DefaultFrameRateHz : data[FrameRateOffset];

        if (!PsgMachineDetector.TryRead(data, out var machine, out var chipClockHz))
        {
            chipClockHz = AyChipClocks.Spectrum;
        }

        var registers = new List<byte>(data.Length);
        var envelopeFlags = new List<bool>(data.Length / AyRegisterFrame.RegisterCount);
        var current = new byte[AyRegisterFrame.RegisterCount];
        var frameOpen = false;
        var envelopeWritten = false;

        // A frame holds every register write made up to the next frame token, so it can only be snapshotted
        // once that token arrives (or the stream ends) — hence open/close rather than emit-on-sight.
        void CloseFrame()
        {
            if (!frameOpen)
            {
                return;
            }

            registers.AddRange(current);
            envelopeFlags.Add(envelopeWritten);
            envelopeWritten = false;
            frameOpen = false;
        }

        void StartFrame()
        {
            CloseFrame();
            frameOpen = true;
        }

        var at = HeaderSize;
        while (at < data.Length && data[at] != EndOfMusic)
        {
            var token = data[at++];
            switch (token)
            {
                case FrameStart:
                    StartFrame();
                    break;

                case MultipleFrames:
                    if (at >= data.Length)
                    {
                        break; // truncated: the count byte is missing, so there is nothing to repeat
                    }

                    var frames = data[at++] * FramesPerMultipleUnit;
                    for (var i = 0; i < frames; i++)
                    {
                        StartFrame(); // each one closes the previous, repeating the register state
                    }

                    break;

                default:
                    if (at >= data.Length)
                    {
                        break; // truncated: a register number with no value byte
                    }

                    var value = data[at++];
                    if (!frameOpen)
                    {
                        StartFrame(); // writes before the first frame token still belong to a frame
                    }

                    if (token >= AyRegisterFrame.RegisterCount)
                    {
                        break; // an I/O port (14/15) or an undefined selector: not sound
                    }

                    current[token] = value;
                    if (token == EnvelopeShapeRegister)
                    {
                        envelopeWritten = true;
                    }

                    break;
            }
        }

        CloseFrame();

        if (envelopeFlags.Count == 0)
        {
            throw new AyFormatException("The PSG dump contains no frames.");
        }

        return new PsgModule(
            machine, chipClockHz, frameRate, envelopeFlags.Count, registers.ToArray(), envelopeFlags.ToArray());
    }
}
