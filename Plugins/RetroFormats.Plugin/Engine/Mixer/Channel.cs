// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
//  Based on NostalgicPlayer source (NostalgicPlayer license applies).
// --------------------------------------------------------------

using Polycode.NostalgicPlayer.Kit.Containers.Flags;
using Polycode.NostalgicPlayer.Kit.Containers.Types;
using Polycode.NostalgicPlayer.Kit.Interfaces;

namespace RetroFormats.Plugin.Engine.Mixer;

internal class Channel : IChannel
{
    protected sbyte currentNote = -1;
    protected sbyte currentOctave = -1;
    protected short currentSampleNumber;

    protected ChannelFlag flags;
    protected uint frequency;
    protected SampleInfo? newSampleInfo;
    protected uint panning;
    protected SampleInfo sampleInfo = new();
    protected int samplePosition;
    protected ushort volume;

    public void PlayBuffer(Array adr, uint startOffset, uint length, PlayBufferFlag flag = PlayBufferFlag.None)
    {
        var playFlag = PlaySampleFlag.None;
        if ((flag & PlayBufferFlag._16Bit) != 0)
        {
            playFlag |= PlaySampleFlag._16Bit;
        }

        PlaySample(-1, adr, startOffset, length, playFlag);
    }

    public void PlaySample(short sampleNumber, Array adr, uint startOffset, uint length,
        PlaySampleFlag flag = PlaySampleFlag.None)
    {
        ArgumentNullException.ThrowIfNull(adr);
        if (adr.GetType() != typeof(sbyte[]) && adr.GetType() != typeof(short[]) && adr.GetType() != typeof(byte[]))
        {
            throw new ArgumentException("Type of array must be sbyte[], short[] or byte[]", nameof(adr));
        }

        if (length == 0)
        {
            throw new ArgumentException("Length may not be zero", nameof(length));
        }

        if (startOffset >= adr.Length)
        {
            throw new ArgumentException("startOffset is bigger than sample array", nameof(startOffset));
        }

        if (startOffset + length > adr.Length)
        {
            throw new ArgumentException("startOffset+length is bigger than sample array", nameof(length));
        }

        SetPlaySampleInfo(sampleNumber, adr, startOffset, length, flag);
    }

    public void SetSample(uint startOffset, uint length)
    {
        if (length == 0)
        {
            throw new ArgumentException("Length may not be zero", nameof(length));
        }

        SetNewSampleInfo(sampleInfo.Sample.SampleData!, startOffset, length, PlaySampleFlag.None);
        newSampleInfo!.Flags = sampleInfo.Flags;
    }

    public void SetSample(Array adr, uint startOffset, uint length, PlaySampleFlag flag = PlaySampleFlag.None)
    {
        ArgumentNullException.ThrowIfNull(adr);
        if (length == 0)
        {
            throw new ArgumentException("Length may not be zero", nameof(length));
        }

        SetNewSampleInfo(adr, startOffset, length, flag);
    }

    public void SetLoop(uint startOffset, uint length, ChannelLoopType type = ChannelLoopType.Normal)
    {
        var sampleInf = newSampleInfo ?? sampleInfo;
        SetLoopInfo(sampleInf, sampleInf.Sample.SampleData!, startOffset, length, type);
    }

    public void SetLoop(Array adr, uint startOffset, uint length, ChannelLoopType type = ChannelLoopType.Normal)
    {
        ArgumentNullException.ThrowIfNull(adr);
        if (length == 0)
        {
            throw new ArgumentException("Length may not be zero", nameof(length));
        }

        var sampleInf = newSampleInfo ?? sampleInfo;
        SetLoopInfo(sampleInf, adr, startOffset, length, type);
    }

    public void SetPosition(int position, bool relative)
    {
        if (!relative && position < 0)
        {
            throw new ArgumentException("Position may not be negative for absolute positions", nameof(position));
        }

        samplePosition = position;
        flags |= ChannelFlag.ChangePosition;
        if (relative)
        {
            flags |= ChannelFlag.Relative;
        }
    }

    public void SetVolume(ushort vol)
    {
        if (vol > 256)
        {
            throw new ArgumentException("Volume should be between 0 and 256", nameof(vol));
        }

        volume = vol;
        flags |= ChannelFlag.Volume;
    }

    public void SetAmigaVolume(ushort vol)
    {
        if (vol > 64)
        {
            throw new ArgumentException("Volume should be between 0 and 64", nameof(vol));
        }

        volume = (ushort)(vol * 4);
        flags |= ChannelFlag.Volume;
    }

    public void SetPanning(ushort pan)
    {
        if (pan > 256 && pan != (ushort)ChannelPanningType.Surround)
        {
            throw new ArgumentException("Panning should be between 0 and 256 or 512 (Surround)", nameof(pan));
        }

        panning = pan;
        flags |= ChannelFlag.Panning;
    }

    public void SetFrequency(uint freq)
    {
        frequency = freq;
        flags |= ChannelFlag.Frequency;
    }

    public void SetAmigaPeriod(uint period)
    {
        if (period != 0)
        {
            if (period < 113)
            {
                period = 113;
            }

            frequency = 3546895 / period;
        }
        else
        {
            frequency = 0;
        }

        flags |= ChannelFlag.Frequency;
    }

    public void SetSampleNumber(short sampleNumber)
    {
        currentSampleNumber = sampleNumber;
        flags |= ChannelFlag.VirtualTrig;
    }

    public void SetNote(byte octave, byte note)
    {
        currentOctave = (sbyte)octave;
        currentNote = (sbyte)note;
    }

    public bool IsActive => (flags & ChannelFlag.Active) != 0;
    public bool IsMuted => (flags & ChannelFlag.MuteIt) != 0;

    public void Mute()
    {
        flags |= ChannelFlag.MuteIt;
        flags &= ~ChannelFlag.Active;
    }

    public short GetSampleNumber()
    {
        return currentSampleNumber;
    }

    public ushort GetVolume()
    {
        return volume;
    }

    public uint GetFrequency()
    {
        return frequency;
    }

    public uint GetSampleLength()
    {
        return sampleInfo.Sample.Length;
    }

    public int GetSamplePosition()
    {
        return samplePosition;
    }

    public IChannel.InterruptHandler? Interrupt { get; set; }

    private void SetPlaySampleInfo(short sampleNumber, Array sampleData, uint startOffset, uint length,
        PlaySampleFlag playFlag)
    {
        currentSampleNumber = sampleNumber;
        currentOctave = -1;
        currentNote = -1;

        flags |= ChannelFlag.TrigIt;
        flags &= ~ChannelFlag.MuteIt;

        newSampleInfo = null;
        sampleInfo.Loop = null;

        SetSampleInfo(sampleInfo, sampleData, startOffset, length, playFlag);
    }

    private void SetNewSampleInfo(Array sampleData, uint startOffset, uint length, PlaySampleFlag playFlag)
    {
        newSampleInfo = new SampleInfo();
        SetSampleInfo(newSampleInfo, sampleData, startOffset, length, playFlag);
    }

    private static void SetSampleInfo(SampleInfo sampleInf, Array sampleData, uint startOffset, uint length,
        PlaySampleFlag playFlag)
    {
        sampleInf.Sample.SampleData = sampleData;
        sampleInf.Sample.Start = startOffset;
        sampleInf.Sample.Length = length;
        sampleInf.Flags = ChannelSampleFlag.None;

        if ((playFlag & PlaySampleFlag._16Bit) != 0)
        {
            sampleInf.Flags |= ChannelSampleFlag._16Bit;
        }

        if ((playFlag & PlaySampleFlag.Stereo) != 0)
        {
            sampleInf.Flags |= ChannelSampleFlag.Stereo;
        }

        if ((playFlag & PlaySampleFlag.Backwards) != 0)
        {
            sampleInf.Flags |= ChannelSampleFlag.Backwards;
        }
    }

    private static void SetLoopInfo(SampleInfo sampleInf, Array sampleData, uint startOffset, uint length,
        ChannelLoopType type)
    {
        sampleInf.Loop = new Sample
        {
            SampleData = sampleData,
            Start = startOffset,
            Length = length
        };

        if (type == ChannelLoopType.PingPong)
        {
            sampleInf.Flags |= ChannelSampleFlag.PingPong;
        }
    }

    protected class Sample
    {
        public Array? SampleData { get; set; }
        public uint Start { get; set; }
        public uint Length { get; set; }
    }

    protected class SampleInfo
    {
        public ChannelSampleFlag Flags { get; set; }
        public Sample Sample { get; } = new();
        public Sample? Loop { get; set; }
    }
}