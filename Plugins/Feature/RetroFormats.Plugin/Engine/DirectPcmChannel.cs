// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Containers.Flags;
using Polycode.NostalgicPlayer.Kit.Interfaces.Channels;

namespace RetroFormats.Plugin.Engine;

/// <summary>
///     Receives the finished PCM a <c>VirtualChannelType.MixedBuffer</c> agent (SID, Hively, Xmp, ASAP, AY, PSG)
///     renders each tick: one channel per output speaker, read back by the render loop.
/// </summary>
internal sealed class DirectPcmChannel : IMixedBufferChannel
{
    private short[]? _buffer;
    private uint _length;
    private uint _offset;
    private PlayBufferFlag _flag;

    public void PlayBuffer(Array adr, uint startOffset, uint length, PlayBufferFlag flag)
    {
        _buffer = (short[])adr;
        _offset = startOffset;
        _length = length;
        _flag = flag;
    }

    public Array? GetBuffer()
        => _buffer;

    public uint GetStartOffset()
        => _offset;

    public uint GetBufferLength()
        => _length;

    public PlayBufferFlag GetPlayBufferFlag()
        => _flag;

    public ReadOnlySpan<short> GetLatestBuffer()
        => _buffer is null ? ReadOnlySpan<short>.Empty : _buffer.AsSpan((int)_offset, (int)_length);
}
