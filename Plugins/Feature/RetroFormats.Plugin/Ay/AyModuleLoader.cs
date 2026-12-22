// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text;

namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
///     Thrown when a file claims to be one of the AY formats — <c>.ay</c> (EMUL) or a <c>.psg</c> register dump
///     — but its structure is malformed. Shared by both loaders so either worker's Load reports the same way.
/// </summary>
internal sealed class AyFormatException(string message) : Exception(message);

/// <summary>
///     Parses the <c>.ay</c> (EMUL) file format into an <see cref="AyModule" />.
/// </summary>
/// <remarks>
///     Layout reference: the "EMUL" subtype of the ZXAY format (World of Spectrum Project AY). All multi-byte
///     values are big-endian. "Relative pointers" are signed 16-bit offsets added to the file offset of the
///     pointer field itself; a stored value of 0 denotes a null pointer.
///     <para>
///         Header:  0x00 "ZXAY" · 0x04 "EMUL" · 0x08 FileVersion · 0x09 PlayerVersion · 0x0A pSpecialPlayer(rel)
///         · 0x0C pAuthor(rel) · 0x0E pMisc(rel) · 0x10 NumOfSongs(count-1) · 0x11 FirstSong · 0x12 pSongsStructure(rel).
///     </para>
///     <para>
///         Song table entry (4 bytes): pName(rel) · pData(rel). Song data: AChan,BChan,CChan,Noise (bytes) ·
///         SongLength,FadeLength (be16) · HiReg,LoReg (bytes) · pPoints(rel) · pAddresses(rel). Points: Stack,
///         Init, Interrupt (be16 absolute Z80 addresses). Address blocks (6 bytes each, terminated by Address==0):
///         Address(be16) · Length(be16) · pData(rel).
///     </para>
/// </remarks>
internal static class AyModuleLoader
{
    private static readonly byte[] ZxaySignature = "ZXAY"u8.ToArray();
    private static readonly byte[] EmulSignature = "EMUL"u8.ToArray();

    /// <summary>
    ///     Cheap header check used by the agent registry to claim <c>.ay</c> files without a full parse.
    /// </summary>
    public static bool IsAyFile(ReadOnlySpan<byte> data) =>
        data.Length >= 8 &&
        data[..4].SequenceEqual(ZxaySignature) &&
        data[4..8].SequenceEqual(EmulSignature);

    public static AyModule Load(byte[] data)
    {
        if (!IsAyFile(data))
        {
            throw new AyFormatException("Not a ZXAY/EMUL (.ay) file.");
        }

        // NumOfSongs is stored as (count - 1): a single-song file holds 0 here.
        var songCount = data[0x10] + 1;
        var firstSong = data[0x11];
        var songTable = RelPtr(data, 0x12);
        if (songTable < 0)
        {
            throw new AyFormatException("Missing song table pointer.");
        }

        var author = ReadString(data, RelPtr(data, 0x0C));
        var misc = ReadString(data, RelPtr(data, 0x0E));

        var songs = new List<AySong>(songCount);
        for (var i = 0; i < songCount; i++)
        {
            var entry = songTable + i * 4;
            Require(data, entry + 4, "song table entry");
            var name = ReadString(data, RelPtr(data, entry));
            var dataPtr = RelPtr(data, entry + 2);
            if (dataPtr < 0)
            {
                throw new AyFormatException($"Song {i} has no data pointer.");
            }

            songs.Add(ReadSong(data, name, dataPtr));
        }

        if (firstSong >= songCount)
        {
            firstSong = 0;
        }

        return new AyModule(author, misc, firstSong, songs);
    }

    private static AySong ReadSong(byte[] data, string name, int at)
    {
        Require(data, at + 14, "song data");

        var songLength = Be16(data, at + 4);
        var fadeLength = Be16(data, at + 6);
        var hiReg = data[at + 8];
        var loReg = data[at + 9];

        var pointsPtr = RelPtr(data, at + 10);
        var addressesPtr = RelPtr(data, at + 12);
        if (pointsPtr < 0 || addressesPtr < 0)
        {
            throw new AyFormatException($"Song '{name}' is missing its points/addresses block.");
        }

        Require(data, pointsPtr + 6, "points block");
        var stack = Be16(data, pointsPtr);
        var init = Be16(data, pointsPtr + 2);
        var interrupt = Be16(data, pointsPtr + 4);

        var blocks = ReadBlocks(data, addressesPtr);

        // Init address 0 means "begin at the first loaded block" — a common convention in EMUL files.
        if (init == 0 && blocks.Count > 0)
        {
            init = blocks[0].Address;
        }

        return new AySong(name, songLength, fadeLength, stack, init, interrupt, hiReg, loReg, blocks);
    }

    private static List<AyMemoryBlock> ReadBlocks(byte[] data, int at)
    {
        var blocks = new List<AyMemoryBlock>();

        while (true)
        {
            Require(data, at + 6, "address block header");
            var address = Be16(data, at);
            if (address == 0)
            {
                break; // Address 0 terminates the list (Spectrum/Amstrad blocks never load at 0x0000).
            }

            var length = Be16(data, at + 2);
            var srcPtr = RelPtr(data, at + 4);

            var block = new byte[length];
            if (srcPtr >= 0)
            {
                // Files may declare a length that runs past EOF; copy what exists and leave the rest zeroed.
                var available = Math.Max(0, Math.Min(length, data.Length - srcPtr));
                Array.Copy(data, srcPtr, block, 0, available);
            }

            blocks.Add(new AyMemoryBlock(address, block));
            at += 6;
        }

        return blocks;
    }

    private static ushort Be16(byte[] d, int at) => (ushort)(d[at] << 8 | d[at + 1]);

    // Signed relative pointer: absolute file offset = field offset + signed16(stored value); 0 => null.
    private static int RelPtr(byte[] d, int at)
    {
        Require(d, at + 2, "relative pointer");
        var offset = unchecked((short)Be16(d, at));
        return offset == 0 ? -1 : at + offset;
    }

    private static string ReadString(byte[] d, int at)
    {
        if (at < 0 || at >= d.Length)
        {
            return string.Empty;
        }

        var end = at;
        while (end < d.Length && d[end] != 0)
        {
            end++;
        }

        return Encoding.Latin1.GetString(d, at, end - at).Trim();
    }

    private static void Require(byte[] d, int upTo, string what)
    {
        if (upTo > d.Length || upTo < 0)
        {
            throw new AyFormatException($"Truncated .ay file while reading {what}.");
        }
    }
}