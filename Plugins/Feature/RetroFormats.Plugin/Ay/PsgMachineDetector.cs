// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Buffers.Binary;
using System.Text;

namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
///     Reads the machine a <c>.psg</c> dump was recorded on, when the file says so.
/// </summary>
/// <remarks>
///     The PSG format itself records no machine, and a dump of register writes holds no replay code to infer
///     one from — so unlike <c>.ay</c> there is nothing to detect by emulation. What it does have is ten bytes
///     of header (0x06-0x0F) that the format reserves and every writer leaves zero, and every reader skips. A
///     dumper that knows which machine it is watching stamps them:
///     <code>
///     0x06-0x08  machine tag, 3 ASCII bytes — "CPC"
///     0x09       tag version, 1
///     0x0A-0x0D  AY clock in Hz, little-endian uint32 — 0 means the machine's standard clock
///     0x0E-0x0F  reserved, zero
///     </code>
///     A file carrying this plays and badges from what it declares; one without it falls back to the format's
///     conventions, which are the ZX Spectrum's (see <see cref="PsgModuleLoader" />). Other PSG players ignore
///     the whole block, so a stamped file stays playable everywhere.
///     <para>
///         The clock travels with the machine because it, not the badge, is what decides pitch: the same tone
///         period sounds nearly an octave apart on the Spectrum's 1.77 MHz and the CPC's 1 MHz. So a dumper
///         that rescales periods to the PSG convention as it writes stamps the clock it scaled <em>to</em>,
///         rather than leaving the field 0 — 0 asks for its machine's own clock, which would retune the file.
///     </para>
/// </remarks>
public static class PsgMachineDetector
{
    private const int TagOffset = 0x06;
    private const int TagLength = 3;
    private const int VersionOffset = 0x09;
    private const int ClockOffset = 0x0A;
    private const int HeaderSize = 0x10;

    private const string CpcTag = "CPC";

    /// <summary>
    ///     The machine the dump declares, or <see cref="AyTargetMachine.Unknown" /> when it carries no marker.
    ///     Reads the header only — the caller can hand it the whole file.
    /// </summary>
    public static AyTargetMachine Detect(ReadOnlySpan<byte> data) =>
        TryRead(data, out var machine, out _) ? machine : AyTargetMachine.Unknown;

    /// <summary>
    ///     Reads the marker, reporting the declared machine and the AY clock to play it at (the machine's
    ///     standard clock when the marker leaves it 0).
    /// </summary>
    internal static bool TryRead(ReadOnlySpan<byte> data, out AyTargetMachine machine, out int chipClockHz)
    {
        machine = AyTargetMachine.Unknown;
        chipClockHz = 0;

        if (!PsgModuleLoader.IsPsgFile(data) || data.Length < HeaderSize)
        {
            return false;
        }

        // The version byte doubles as the "is there a marker at all" flag: an unmarked file's reserved block
        // is zero. A version beyond the one below is still read for these fields, which is what a versioned
        // prefix is for — if a later revision ever moves them, this reader has to move with it.
        if (data[VersionOffset] == 0)
        {
            return false;
        }

        var tag = Encoding.ASCII.GetString(data.Slice(TagOffset, TagLength));
        if (tag != CpcTag)
        {
            // Only the Amstrad has a tag today, because only an Amstrad dumper writes one. A tag this reader
            // doesn't know is treated as no marker rather than guessed at.
            return false;
        }

        machine = AyTargetMachine.Cpc;

        var declaredClock = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(ClockOffset, 4));
        chipClockHz = declaredClock > 0 ? (int)declaredClock : AyChipClocks.Cpc;

        return true;
    }
}
