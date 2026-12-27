// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Containers.Flags;
using Polycode.NostalgicPlayer.Kit.Containers.Types;
using Polycode.NostalgicPlayer.Kit.Interfaces.Channels;
using RetroFormats.Plugin.Engine.Mixer.Containers;

namespace RetroFormats.Plugin.Engine.Mixer;

// Also the IBufferChannel for VirtualChannelType.Buffer agents (Sawteeth): a buffer channel is a module channel
// that is handed a whole rendered buffer, at its own rate, every tick.
internal class ChannelParser : Channel, IBufferChannel
{
    void IBufferChannel.PlayBuffer(Array adr, uint startOffset, uint length, PlayBufferFlag flag, uint frequency)
    {
        PlayBuffer(adr, startOffset, length, flag);
        SetFrequency(frequency);
    }

    uint IBufferChannel.GetBufferLength()
        => GetSampleLength();

    public void ParseInfo(VoiceInfo voiceInfo, int clickBuffer, bool channelEnabled, bool bufferMode)
    {
        voiceInfo.Interrupt = Interrupt;

        var voiceInfoFlags = voiceInfo.Flags;
        var sampleInfoFlags = voiceInfo.SampleInfo.Flags;

        if ((Flags & ChannelFlag.Volume) != 0)
        {
            if (Math.Abs(voiceInfo.Volume - Volume) > 32)
            {
                voiceInfo.RampVolume = clickBuffer;
            }

            voiceInfo.Volume = Volume;
        }

        if ((Flags & ChannelFlag.Panning) != 0)
        {
            if (Panning == (int)ChannelPanningType.Surround)
            {
                voiceInfo.Panning = (int)ChannelPanningType.Surround;
            }
            else
            {
                if (Math.Abs(voiceInfo.Panning - Panning) > 48)
                {
                    voiceInfo.RampVolume = clickBuffer;
                }

                voiceInfo.Panning = (int)Panning;
            }
        }

        if ((Flags & ChannelFlag.Frequency) != 0)
        {
            voiceInfo.Frequency = Frequency;
        }

        if ((Flags & ChannelFlag.MuteIt) != 0)
        {
            voiceInfo.Active = false;
            voiceInfo.Kick = false;
            voiceInfoFlags = VoiceFlag.None;
            sampleInfoFlags = SampleFlag.None;
        }
        else
        {
            if (CurrentSampleInfo.Sample.SampleData != null || NewSampleInfo?.Sample.SampleData != null)
            {
                if (NewSampleInfo != null && !IsActive)
                {
                    CurrentSampleInfo = NewSampleInfo;
                    Flags |= ChannelFlag.TrigIt;
                    NewSampleInfo = null;
                }

                if ((Flags & ChannelFlag.TrigIt) != 0)
                {
                    var sample = CurrentSampleInfo.Sample;
                    var voiceSampleInfo = voiceInfo.SampleInfo;
                    var voiceSample = voiceSampleInfo.Sample;

                    voiceInfoFlags = VoiceFlag.None;
                    sampleInfoFlags = SampleFlag.None;

                    voiceSample.SampleData = sample.SampleData;
                    voiceSample.Start = sample.Start;
                    voiceSample.Length = sample.Length;

                    if ((CurrentSampleInfo.Flags & ChannelSampleFlag.Backwards) != 0)
                    {
                        voiceSample.Start = sample.Length - sample.Start - 1;
                        sampleInfoFlags |= SampleFlag.Reverse;
                    }

                    voiceInfo.NewSampleInfo = null;
                    voiceInfo.Kick = true;

                    if ((CurrentSampleInfo.Flags & ChannelSampleFlag._16Bit) != 0)
                    {
                        sampleInfoFlags |= SampleFlag._16Bits;
                    }

                    if ((CurrentSampleInfo.Flags & ChannelSampleFlag.Stereo) != 0)
                    {
                        sampleInfoFlags |= SampleFlag.Stereo;
                    }

                    if (CurrentSampleInfo.Loop != null)
                    {
                        var loopSample = CurrentSampleInfo.Loop;
                        if (loopSample.Length > 2)
                        {
                            var loopVoiceSample = voiceSampleInfo.Loop = new VoiceSample();
                            loopVoiceSample.SampleData = loopSample.SampleData;
                            loopVoiceSample.Start = loopSample.Start;
                            loopVoiceSample.Length = loopSample.Length;

                            if ((CurrentSampleInfo.Flags & ChannelSampleFlag.Backwards) != 0)
                            {
                                loopVoiceSample.Start = loopSample.Length - loopSample.Start - 1;
                            }

                            if ((CurrentSampleInfo.Flags & ChannelSampleFlag.PingPong) != 0)
                            {
                                sampleInfoFlags |= SampleFlag.Bidi;
                            }
                        }
                        else
                        {
                            voiceSampleInfo.Loop = null;
                        }

                        CurrentSampleInfo.Loop = null;
                    }
                    else
                    {
                        voiceSampleInfo.Loop = null;
                    }
                }

                if ((Flags & ChannelFlag.ChangePosition) != 0)
                {
                    voiceInfo.NewPosition = SamplePosition;
                    voiceInfo.RelativePosition = (Flags & ChannelFlag.Relative) != 0;
                    voiceInfoFlags |= VoiceFlag.ChangePosition;
                }

                if (!bufferMode && NewSampleInfo != null)
                {
                    var newSample = NewSampleInfo.Sample;
                    if (newSample.Length > 2)
                    {
                        var newVoiceSampleInfo = voiceInfo.NewSampleInfo = new VoiceSampleInfo();
                        var newVoiceSample = newVoiceSampleInfo.Sample;

                        newVoiceSample.SampleData = newSample.SampleData;
                        newVoiceSample.Start = newSample.Start;
                        newVoiceSample.Length = newSample.Length;

                        if ((NewSampleInfo.Flags & ChannelSampleFlag.Backwards) != 0)
                        {
                            newVoiceSample.Start = newSample.Length - newSample.Start - 1;
                            sampleInfoFlags |= SampleFlag.Reverse;
                        }

                        if ((NewSampleInfo.Flags & ChannelSampleFlag._16Bit) != 0)
                        {
                            sampleInfoFlags |= SampleFlag._16Bits;
                        }

                        if ((NewSampleInfo.Flags & ChannelSampleFlag.Stereo) != 0)
                        {
                            sampleInfoFlags |= SampleFlag.Stereo;
                        }

                        if (NewSampleInfo.Loop is { Length: > 2 })
                        {
                            var loopSample = NewSampleInfo.Loop;
                            var loopVoiceSample = newVoiceSampleInfo.Loop = new VoiceSample();
                            loopVoiceSample.SampleData = loopSample.SampleData;
                            loopVoiceSample.Start = loopSample.Start;
                            loopVoiceSample.Length = loopSample.Length;

                            if ((CurrentSampleInfo.Flags & ChannelSampleFlag.Backwards) != 0)
                            {
                                loopVoiceSample.Start = loopSample.Length - loopSample.Start - 1;
                            }

                            if ((CurrentSampleInfo.Flags & ChannelSampleFlag.PingPong) != 0)
                            {
                                sampleInfoFlags |= SampleFlag.Bidi;
                            }
                        }
                    }

                    NewSampleInfo = null;
                }
            }
        }

        voiceInfo.Flags = voiceInfoFlags;
        voiceInfo.SampleInfo.Flags = sampleInfoFlags;
        Flags = ChannelFlag.None;
    }

    public void Active(bool active)
    {
        if (active)
        {
            Flags |= ChannelFlag.Active;
        }
        else
        {
            Flags &= ~ChannelFlag.Active;
        }
    }
}