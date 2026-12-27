// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Containers.Flags;
using Polycode.NostalgicPlayer.Kit.Containers.Types;
using Polycode.NostalgicPlayer.Kit.Interfaces.Channels;

namespace RetroFormats.Plugin.Engine.Mixer;

internal class Channel : IModuleChannel
{
    private short _currentSampleNumber;

    protected sbyte CurrentNote = -1;
    protected sbyte CurrentOctave = -1;
    protected SampleInfo CurrentSampleInfo = new();

    protected ChannelFlag Flags;
    protected uint Frequency;
    protected SampleInfo? NewSampleInfo;
    protected uint Panning;
    protected int SamplePosition;
    protected ushort Volume;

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
            throw new ArgumentException(@"Type of array must be sbyte[], short[] or byte[]", nameof(adr));
        }

        if (length == 0)
        {
            throw new ArgumentException(@"Length may not be zero", nameof(length));
        }

        if (startOffset >= adr.Length)
        {
            throw new ArgumentException(@"startOffset is bigger than sample array", nameof(startOffset));
        }

        if (startOffset + length > adr.Length)
        {
            throw new ArgumentException(@"startOffset+length is bigger than sample array", nameof(length));
        }

        SetPlaySampleInfo(sampleNumber, adr, startOffset, length, flag);
    }

    public void SetSample(uint startOffset, uint length)
    {
        if (length == 0)
        {
            throw new ArgumentException(@"Length may not be zero", nameof(length));
        }

        SetNewSampleInfo(CurrentSampleInfo.Sample.SampleData!, startOffset, length, PlaySampleFlag.None);
        NewSampleInfo!.Flags = CurrentSampleInfo.Flags;
    }

    public void SetSample(Array adr, uint startOffset, uint length, PlaySampleFlag flag = PlaySampleFlag.None)
    {
        ArgumentNullException.ThrowIfNull(adr);
        if (length == 0)
        {
            throw new ArgumentException(@"Length may not be zero", nameof(length));
        }

        SetNewSampleInfo(adr, startOffset, length, flag);
    }

    public void SetLoop(uint startOffset, uint length, ChannelLoopType type = ChannelLoopType.Normal)
    {
        var sampleInf = NewSampleInfo ?? CurrentSampleInfo;
        SetLoopInfo(sampleInf, sampleInf.Sample.SampleData!, startOffset, length, type);
    }

    public void SetLoop(Array adr, uint startOffset, uint length, ChannelLoopType type = ChannelLoopType.Normal)
    {
        ArgumentNullException.ThrowIfNull(adr);
        if (length == 0)
        {
            throw new ArgumentException(@"Length may not be zero", nameof(length));
        }

        var sampleInf = NewSampleInfo ?? CurrentSampleInfo;
        SetLoopInfo(sampleInf, adr, startOffset, length, type);
    }

    public void SetPosition(int position, bool relative)
    {
        if (!relative && position < 0)
        {
            throw new ArgumentException(@"Position may not be negative for absolute positions", nameof(position));
        }

        SamplePosition = position;
        Flags |= ChannelFlag.ChangePosition;
        if (relative)
        {
            Flags |= ChannelFlag.Relative;
        }
    }

    public void SetVolume(ushort vol)
    {
        if (vol > 256)
        {
            throw new ArgumentException(@"Volume should be between 0 and 256", nameof(vol));
        }

        Volume = vol;
        Flags |= ChannelFlag.Volume;
    }

    public void SetAmigaVolume(ushort vol)
    {
        if (vol > 64)
        {
            throw new ArgumentException(@"Volume should be between 0 and 64", nameof(vol));
        }

        Volume = (ushort)(vol * 4);
        Flags |= ChannelFlag.Volume;
    }

    public void SetPanning(ushort pan)
    {
        if (pan > 256 && pan != (ushort)ChannelPanningType.Surround)
        {
            throw new ArgumentException(@"Panning should be between 0 and 256 or 512 (Surround)", nameof(pan));
        }

        Panning = pan;
        Flags |= ChannelFlag.Panning;
    }

    public void SetFrequency(uint freq)
    {
        Frequency = freq;
        Flags |= ChannelFlag.Frequency;
    }

    public void SetAmigaPeriod(uint period)
    {
        if (period != 0)
        {
            if (period < 113)
            {
                period = 113;
            }

            Frequency = 3546895 / period;
        }
        else
        {
            Frequency = 0;
        }

        Flags |= ChannelFlag.Frequency;
    }

    public void SetSampleNumber(short sampleNumber)
    {
        _currentSampleNumber = sampleNumber;
        Flags |= ChannelFlag.VirtualTrig;
    }

    public void SetNote(byte octave, byte note)
    {
        CurrentOctave = (sbyte)octave;
        CurrentNote = (sbyte)note;
    }

    public bool IsActive => (Flags & ChannelFlag.Active) != 0;
    public bool IsMuted => (Flags & ChannelFlag.MuteIt) != 0;

    public void Mute()
    {
        Flags |= ChannelFlag.MuteIt;
        Flags &= ~ChannelFlag.Active;
    }

    public short GetSampleNumber()
        => _currentSampleNumber;

    public ushort GetVolume()
        => Volume;

    public uint GetFrequency()
        => Frequency;

    public uint GetSampleLength()
        => CurrentSampleInfo.Sample.Length;

    public int GetSamplePosition()
        => SamplePosition;

    // Not part of IModuleChannel: set only by a PaulaChannel wrapping this channel, so the mixer can ask it for
    // the next DMA buffer when the current one runs out (see MixerNormal.HandleInterrupt).
    public IPaulaChannel.InterruptHandler? Interrupt { get; set; }

    private void SetPlaySampleInfo(short sampleNumber, Array sampleData, uint startOffset, uint length,
        PlaySampleFlag playFlag)
    {
        _currentSampleNumber = sampleNumber;
        CurrentOctave = -1;
        CurrentNote = -1;

        Flags |= ChannelFlag.TrigIt;
        Flags &= ~ChannelFlag.MuteIt;

        NewSampleInfo = null;
        CurrentSampleInfo.Loop = null;

        SetSampleInfo(CurrentSampleInfo, sampleData, startOffset, length, playFlag);
    }

    private void SetNewSampleInfo(Array sampleData, uint startOffset, uint length, PlaySampleFlag playFlag)
    {
        NewSampleInfo = new SampleInfo();
        SetSampleInfo(NewSampleInfo, sampleData, startOffset, length, playFlag);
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
}

internal class Sample
{
    public Array? SampleData { get; set; }
    public uint Start { get; set; }
    public uint Length { get; set; }
}

internal class SampleInfo
{
    public ChannelSampleFlag Flags { get; set; }
    public Sample Sample { get; } = new();
    public Sample? Loop { get; set; }
}