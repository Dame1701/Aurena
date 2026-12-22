// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using RetroSound.Core.Models;

namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
///     A parsed <c>.psg</c> dump: the AY-3-8910 register state for every frame of the tune, already expanded
///     from the file's write stream into one complete 14-register snapshot per frame.
/// </summary>
/// <remarks>
///     Snapshots rather than the raw writes, because a snapshot is the unit the chip emulator renders and it
///     makes any frame directly addressable — which is what lets a seek jump straight to its target instead of
///     replaying the stream up to it. At 14 bytes a frame even a long tune costs a few hundred KB.
/// </remarks>
/// <param name="Machine">
///     The machine the file declares it was recorded on, or <see cref="AyTargetMachine.Unknown" /> when it
///     carries no marker (see <see cref="PsgMachineDetector" />). Carried for the host's badge; playback uses
///     <see cref="ChipClockHz" />.
/// </param>
/// <param name="ChipClockHz">The AY clock to play at — what sets the pitch of every period in the dump.</param>
/// <param name="FrameRateHz">Frames per second the dump was recorded at (50 on the Spectrum).</param>
/// <param name="FrameCount">Number of frames, so the tune's duration is exact — nothing is guessed.</param>
/// <param name="Registers">
///     <see cref="FrameCount" /> × <see cref="AyRegisterFrame.RegisterCount" /> bytes: frame <c>i</c>'s
///     registers start at <c>i * RegisterCount</c>.
/// </param>
/// <param name="EnvelopeShapeWritten">
///     Per frame, whether the dump rewrote R13 in it. Rewriting R13 restarts the envelope even with an
///     unchanged value, so the flag has to travel with the frame — a snapshot alone can't show it.
/// </param>
internal sealed record PsgModule(
    AyTargetMachine Machine,
    int ChipClockHz,
    double FrameRateHz,
    int FrameCount,
    byte[] Registers,
    bool[] EnvelopeShapeWritten)
{
    /// <summary>The 14 register values for one frame.</summary>
    public ReadOnlySpan<byte> FrameAt(int frame) =>
        Registers.AsSpan(frame * AyRegisterFrame.RegisterCount, AyRegisterFrame.RegisterCount);
}
