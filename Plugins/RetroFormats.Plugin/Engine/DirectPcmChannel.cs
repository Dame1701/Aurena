// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Polycode.NostalgicPlayer.Kit.Containers.Flags;
using Polycode.NostalgicPlayer.Kit.Containers.Types;
using Polycode.NostalgicPlayer.Kit.Interfaces;

namespace RetroFormats.Plugin.Engine;

internal sealed class DirectPcmChannel : IChannel
{
    private short[]? _buffer;
    private uint _length;
    private uint _offset;

    public void PlayBuffer(Array adr, uint startOffset, uint length, PlayBufferFlag flag = PlayBufferFlag.None)
    {
        _buffer = (short[])adr;
        _offset = startOffset;
        _length = length;
    }

    // The remaining IChannel methods are for VirtualChannel-mode agents.
    // BufferDirect agents only call PlayBuffer(), so these are intentional no-ops.
    public void PlaySample(short sampleNumber, Array adr, uint startOffset, uint length,
        PlaySampleFlag flag = PlaySampleFlag.None)
    {
    }

    public void SetSample(uint startOffset, uint length)
    {
    }

    public void SetSample(Array adr, uint startOffset, uint length, PlaySampleFlag flag = PlaySampleFlag.None)
    {
    }

    public void SetLoop(uint startOffset, uint length, ChannelLoopType type = ChannelLoopType.Normal)
    {
    }

    public void SetLoop(Array adr, uint startOffset, uint length, ChannelLoopType type = ChannelLoopType.Normal)
    {
    }

    public void SetPosition(int position, bool relative)
    {
    }

    public void SetVolume(ushort vol)
    {
    }

    public void SetAmigaVolume(ushort vol)
    {
    }

    public void SetPanning(ushort pan)
    {
    }

    public void SetFrequency(uint freq)
    {
    }

    public void SetAmigaPeriod(uint period)
    {
    }

    public void SetSampleNumber(short sampleNumber)
    {
    }

    public void SetNote(byte octave, byte note)
    {
    }

    public void Mute()
    {
    }

    public bool IsActive => _buffer is not null;
    public bool IsMuted => false;

    public short GetSampleNumber()
    {
        return -1;
    }

    public ushort GetVolume()
    {
        return 256;
    }

    public uint GetFrequency()
    {
        return 0;
    }

    public uint GetSampleLength()
    {
        return _length;
    }

    public int GetSamplePosition()
    {
        return 0;
    }

    public IChannel.InterruptHandler? Interrupt { get; set; }

    public ReadOnlySpan<short> GetLatestBuffer()
    {
        return _buffer is null ? ReadOnlySpan<short>.Empty : _buffer.AsSpan((int)_offset, (int)_length);
    }
}