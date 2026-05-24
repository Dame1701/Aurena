// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
//  Based on NostalgicPlayer source (NostalgicPlayer license applies).
// --------------------------------------------------------------

using Polycode.NostalgicPlayer.Kit.Containers.Flags;
using Polycode.NostalgicPlayer.Kit.Containers.Types;
using RetroFormats.Plugin.Engine.Mixer.Containers;

namespace RetroFormats.Plugin.Engine.Mixer;

internal class ChannelParser : Channel
{
    public void ParseInfo(VoiceInfo voiceInfo, int clickBuffer, bool channelEnabled, bool bufferMode)
    {
        voiceInfo.Interrupt = Interrupt;

        var voiceInfoFlags = voiceInfo.Flags;
        var sampleInfoFlags = voiceInfo.SampleInfo.Flags;

        if ((flags & ChannelFlag.Volume) != 0)
        {
            if (Math.Abs(voiceInfo.Volume - volume) > 32)
            {
                voiceInfo.RampVolume = clickBuffer;
            }

            voiceInfo.Volume = volume;
        }

        if ((flags & ChannelFlag.Panning) != 0)
        {
            if (panning == (int)ChannelPanningType.Surround)
            {
                voiceInfo.Panning = (int)ChannelPanningType.Surround;
            }
            else
            {
                if (Math.Abs(voiceInfo.Panning - panning) > 48)
                {
                    voiceInfo.RampVolume = clickBuffer;
                }

                voiceInfo.Panning = (int)panning;
            }
        }

        if ((flags & ChannelFlag.Frequency) != 0)
        {
            voiceInfo.Frequency = frequency;
        }

        if ((flags & ChannelFlag.MuteIt) != 0)
        {
            voiceInfo.Active = false;
            voiceInfo.Kick = false;
            voiceInfoFlags = VoiceFlag.None;
            sampleInfoFlags = SampleFlag.None;
        }
        else
        {
            if (sampleInfo.Sample.SampleData != null || newSampleInfo?.Sample?.SampleData != null)
            {
                if (newSampleInfo != null && !IsActive)
                {
                    sampleInfo = newSampleInfo;
                    flags |= ChannelFlag.TrigIt;
                    newSampleInfo = null;
                }

                if ((flags & ChannelFlag.TrigIt) != 0)
                {
                    var sample = sampleInfo.Sample;
                    var voiceSampleInfo = voiceInfo.SampleInfo;
                    var voiceSample = voiceSampleInfo.Sample;

                    voiceInfoFlags = VoiceFlag.None;
                    sampleInfoFlags = SampleFlag.None;

                    voiceSample.SampleData = sample.SampleData;
                    voiceSample.Start = sample.Start;
                    voiceSample.Length = sample.Length;

                    if ((sampleInfo.Flags & ChannelSampleFlag.Backwards) != 0)
                    {
                        voiceSample.Start = sample.Length - sample.Start - 1;
                        sampleInfoFlags |= SampleFlag.Reverse;
                    }

                    voiceInfo.NewSampleInfo = null;
                    voiceInfo.Kick = true;

                    if ((sampleInfo.Flags & ChannelSampleFlag._16Bit) != 0)
                    {
                        sampleInfoFlags |= SampleFlag._16Bits;
                    }

                    if ((sampleInfo.Flags & ChannelSampleFlag.Stereo) != 0)
                    {
                        sampleInfoFlags |= SampleFlag.Stereo;
                    }

                    if (sampleInfo.Loop != null)
                    {
                        var loopSample = sampleInfo.Loop;
                        if (loopSample.Length > 2)
                        {
                            var loopVoiceSample = voiceSampleInfo.Loop = new VoiceSample();
                            loopVoiceSample.SampleData = loopSample.SampleData;
                            loopVoiceSample.Start = loopSample.Start;
                            loopVoiceSample.Length = loopSample.Length;

                            if ((sampleInfo.Flags & ChannelSampleFlag.Backwards) != 0)
                            {
                                loopVoiceSample.Start = loopSample.Length - loopSample.Start - 1;
                            }

                            if ((sampleInfo.Flags & ChannelSampleFlag.PingPong) != 0)
                            {
                                sampleInfoFlags |= SampleFlag.Bidi;
                            }
                        }
                        else
                        {
                            voiceSampleInfo.Loop = null;
                        }

                        sampleInfo.Loop = null;
                    }
                    else
                    {
                        voiceSampleInfo.Loop = null;
                    }
                }

                if ((flags & ChannelFlag.ChangePosition) != 0)
                {
                    voiceInfo.NewPosition = samplePosition;
                    voiceInfo.RelativePosition = (flags & ChannelFlag.Relative) != 0;
                    voiceInfoFlags |= VoiceFlag.ChangePosition;
                }

                if (!bufferMode && newSampleInfo != null)
                {
                    var newSample = newSampleInfo.Sample;
                    if (newSample.Length > 2)
                    {
                        var newVoiceSampleInfo = voiceInfo.NewSampleInfo = new VoiceSampleInfo();
                        var newVoiceSample = newVoiceSampleInfo.Sample;

                        newVoiceSample.SampleData = newSample.SampleData;
                        newVoiceSample.Start = newSample.Start;
                        newVoiceSample.Length = newSample.Length;

                        if ((newSampleInfo.Flags & ChannelSampleFlag.Backwards) != 0)
                        {
                            newVoiceSample.Start = newSample.Length - newSample.Start - 1;
                            sampleInfoFlags |= SampleFlag.Reverse;
                        }

                        if ((newSampleInfo.Flags & ChannelSampleFlag._16Bit) != 0)
                        {
                            sampleInfoFlags |= SampleFlag._16Bits;
                        }

                        if ((newSampleInfo.Flags & ChannelSampleFlag.Stereo) != 0)
                        {
                            sampleInfoFlags |= SampleFlag.Stereo;
                        }

                        if (newSampleInfo.Loop != null && newSampleInfo.Loop.Length > 2)
                        {
                            var loopSample = newSampleInfo.Loop;
                            var loopVoiceSample = newVoiceSampleInfo.Loop = new VoiceSample();
                            loopVoiceSample.SampleData = loopSample.SampleData;
                            loopVoiceSample.Start = loopSample.Start;
                            loopVoiceSample.Length = loopSample.Length;

                            if ((sampleInfo.Flags & ChannelSampleFlag.Backwards) != 0)
                            {
                                loopVoiceSample.Start = loopSample.Length - loopSample.Start - 1;
                            }

                            if ((sampleInfo.Flags & ChannelSampleFlag.PingPong) != 0)
                            {
                                sampleInfoFlags |= SampleFlag.Bidi;
                            }
                        }
                    }

                    newSampleInfo = null;
                }
            }
        }

        voiceInfo.Flags = voiceInfoFlags;
        voiceInfo.SampleInfo.Flags = sampleInfoFlags;
        flags = ChannelFlag.None;
    }

    public void Active(bool active)
    {
        if (active)
        {
            flags |= ChannelFlag.Active;
        }
        else
        {
            flags &= ~ChannelFlag.Active;
        }
    }
}