// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
///     One block of Z80 code/data from an <c>.ay</c> (EMUL) file, to be mapped into the Z80's 64K address
///     space at <see cref="Address" /> before the replay routine runs.
/// </summary>
internal sealed record AyMemoryBlock(ushort Address, byte[] Data);

/// <summary>
///     A single sub-song within an <c>.ay</c> file. The AY chip is driven by running <see cref="InitAddress" />
///     once and then <see cref="InterruptAddress" /> once per 50 Hz frame on the Z80, trapping its writes to the
///     AY ports.
/// </summary>
internal sealed record AySong(
    string Name,
    ushort SongLength, // duration in 50 Hz frames; 0 = unknown (play until the caller stops)
    ushort FadeLength,
    ushort StackAddress,
    ushort InitAddress, // 0 => start execution at the first memory block's load address
    ushort InterruptAddress, // 0 => no song-specific interrupt handler (use the standard 0x0038 vector)
    byte HiReg,
    byte LoReg,
    IReadOnlyList<AyMemoryBlock> Blocks);

/// <summary>
///     A parsed <c>.ay</c> (EMUL) module: the ZX Spectrum / Amstrad CPC AY chiptune archive format. Both
///     machines are Z80 + AY-3-8910, so one parse + one replay model serves both (they differ only by clock).
/// </summary>
internal sealed record AyModule(
    string Author,
    string Misc,
    int FirstSong,
    IReadOnlyList<AySong> Songs);