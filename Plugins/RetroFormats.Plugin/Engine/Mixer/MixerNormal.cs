// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
//  Based on NostalgicPlayer source (NostalgicPlayer license applies).
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Containers.Flags;
using Polycode.NostalgicPlayer.Kit.Containers.Types;
using RetroFormats.Plugin.Engine.Mixer.Containers;

namespace RetroFormats.Plugin.Engine.Mixer;

internal sealed class MixerNormal : MixerBase
{
    private const int FracBits = 11;
    private const int FracMask = (1 << FracBits) - 1;
    private const int ClickShift = 6;
    private const int ClickBuffer = 1 << ClickShift;
    private const int MixBitShift = 7;

    protected override void InitMixer()
    {
    }

    protected override void CleanupMixer()
    {
    }

    public override int GetClickConstant()
    {
        return ClickBuffer;
    }

    public override void Mixing(MixerInfo currentMixerInfo, int[][][] channelMap, int offsetInFrames, int todoInFrames,
        ReadOnlyDictionary<SpeakerFlag, int> playerSpeakerToChannelMap)
    {
        for (var t = 0; t < virtualChannelCount; t++)
        {
            var vnf = voiceInfo[t];
            var vsi = vnf.SampleInfo;

            if (vnf.Kick)
            {
                vnf.Current = (long)vsi.Sample.Start << FracBits;
                vnf.Kick = false;
                vnf.Active = true;
            }

            if (vnf.Frequency == 0)
            {
                vnf.Active = false;
            }

            if (vnf.Active)
            {
                vnf.Increment = ((long)vnf.Frequency << FracBits) / mixerFrequency;

                if ((vsi.Flags & SampleFlag.Reverse) != 0)
                {
                    vnf.Increment = -vnf.Increment;
                }

                if ((vnf.Flags & VoiceFlag.ChangePosition) != 0)
                {
                    var newPosition = vnf.RelativePosition
                        ? (vnf.Current >> FracBits) + vnf.NewPosition
                        : vnf.NewPosition;

                    var limit = vsi.Loop != null
                        ? vsi.Loop.Start + vsi.Loop.Length
                        : (long)(vsi.Sample.Start + vsi.Sample.Length);

                    if (newPosition >= 0 && newPosition < limit)
                    {
                        vnf.Current = newPosition << FracBits;
                    }

                    vnf.Flags &= ~VoiceFlag.ChangePosition;
                }

                var vol = vnf.Enabled ? vnf.Volume : 0;
                Array.Copy(vnf.PanningVolume, vnf.OldPanningVolume, vnf.PanningVolume.Length);

                var frontLeft = playerSpeakerToChannelMap[SpeakerFlag.FrontLeft];
                var frontRight = playerSpeakerToChannelMap[SpeakerFlag.FrontRight];

                if (vnf.Panning != (int)ChannelPanningType.Surround)
                {
                    var pan = (vnf.Panning - 128) * stereoSeparation / 128 + 128;
                    vnf.PanningVolume[frontLeft] = (vol * ((int)ChannelPanningType.Right - pan)) >> 8;
                    vnf.PanningVolume[frontRight] = (vol * pan) >> 8;
                }
                else
                {
                    vol /= 2;
                    if (currentMixerInfo.SurroundMode == SurroundMode.DolbyProLogic)
                    {
                        vnf.PanningVolume[frontLeft] = vnf.PanningVolume[frontRight] = vol;
                    }
                    else
                    {
                        vnf.PanningVolume[frontLeft] = 0;
                        vnf.PanningVolume[frontRight] = 0;
                    }
                }

                AddChannel(currentMixerInfo, vnf, channelMap[t], offsetInFrames, todoInFrames,
                    playerSpeakerToChannelMap);
            }
        }
    }

    public override void ConvertMixedData(int[] buffer, int todoInFrames)
    {
        MixConvertTo32(buffer, todoInFrames);
    }

    private void AddChannel(MixerInfo currentMixerInfo, VoiceInfo vnf, int[][] mixingBuffers, int offsetInFrames,
        int todoInFrames, ReadOnlyDictionary<SpeakerFlag, int> playerSpeakerToChannelMap)
    {
        var vsi = vnf.SampleInfo;
        var sampleData = vsi.Sample.SampleData;

        if (sampleData == null)
        {
            vnf.Current = 0;
            vnf.Active = false;
            return;
        }

        var idxEnd = vsi.Sample.Length != 0 ? ((long)(vsi.Sample.Start + vsi.Sample.Length) << FracBits) - 1 : 0;
        long idxLoopStart = 0, idxLoopEnd = 0;

        if (vsi.Loop != null)
        {
            idxLoopStart = (long)vsi.Loop.Start << FracBits;
            idxLoopEnd = vsi.Loop.Length != 0 ? ((long)(vsi.Loop.Start + vsi.Loop.Length) << FracBits) - 1 : 0;
        }

        while (todoInFrames > 0)
        {
            if ((vsi.Flags & SampleFlag.Reverse) != 0)
            {
                if (vsi.Loop != null && vnf.Current < idxLoopStart)
                {
                    if ((vsi.Flags & SampleFlag.Bidi) != 0)
                    {
                        vnf.Current = idxLoopStart + (idxLoopStart - vnf.Current);
                        vnf.Increment = -vnf.Increment;
                        vsi.Flags &= ~SampleFlag.Reverse;
                    }
                    else
                    {
                        vnf.Current = idxLoopEnd - (idxLoopStart - vnf.Current);
                    }
                }
                else if (vnf.Current < 0)
                {
                    vnf.Current = 0;
                    vnf.Active = false;
                    break;
                }
            }
            else
            {
                void SetNewSample()
                {
                    vnf.SampleInfo = vnf.NewSampleInfo!;
                    vnf.NewSampleInfo = null;
                    vsi = vnf.SampleInfo;
                    vnf.Current = (long)vsi.Sample.Start << FracBits;
                    idxEnd = vsi.Sample.Length != 0
                        ? ((long)(vsi.Sample.Start + vsi.Sample.Length) << FracBits) - 1
                        : 0;

                    if (vsi.Loop != null)
                    {
                        idxLoopStart = (long)vsi.Loop.Start << FracBits;
                        idxLoopEnd = vsi.Loop.Length != 0
                            ? ((long)(vsi.Loop.Start + vsi.Loop.Length) << FracBits) - 1
                            : 0;
                    }
                    else
                    {
                        idxLoopStart = 0;
                        idxLoopEnd = 0;
                    }

                    sampleData = vsi.Sample.SampleData;
                }

                bool HandleInterrupt()
                {
                    if (vnf.Interrupt == null)
                    {
                        return false;
                    }

                    var result = vnf.Interrupt();
                    if (result != null)
                    {
                        vsi.Sample.SampleData = result.NewSampleAddress;
                        vsi.Sample.Start = result.StartOffset;
                        vsi.Sample.Length = result.Length;
                        sampleData = result.NewSampleAddress;
                        vnf.Current = (long)result.StartOffset << FracBits;
                        idxEnd = result.Length != 0 ? ((long)(result.StartOffset + result.Length) << FracBits) - 1 : 0;

                        var maxIdx = ((long)sampleData.Length << FracBits) - 1;
                        if (idxEnd > maxIdx)
                        {
                            idxEnd = maxIdx;
                        }

                        idxLoopStart = vnf.Current;
                        idxLoopEnd = idxEnd;
                    }
                    else
                    {
                        vnf.Current = 0;
                        vnf.Active = false;
                    }

                    return true;
                }

                if (vsi.Loop != null)
                {
                    if (vnf.Current >= idxLoopEnd)
                    {
                        if (vnf.NewSampleInfo != null)
                        {
                            SetNewSample();
                        }
                        else if (!HandleInterrupt())
                        {
                            sampleData = vsi.Loop.SampleData;
                            var newLoopStart = (long)vsi.Loop.Start << FracBits;
                            var newLoopEnd = vsi.Loop.Length != 0
                                ? ((long)(vsi.Loop.Start + vsi.Loop.Length) << FracBits) - 1
                                : 0;

                            if ((vnf.SampleInfo.Flags & SampleFlag.Bidi) != 0)
                            {
                                vnf.Current = newLoopEnd - (vnf.Current - idxLoopEnd);
                                vnf.Increment = -vnf.Increment;
                                vsi.Flags |= SampleFlag.Reverse;
                            }
                            else
                            {
                                vnf.Current = newLoopStart + (vnf.Current - idxLoopEnd);
                            }

                            idxLoopStart = newLoopStart;
                            idxLoopEnd = newLoopEnd;
                        }
                    }
                }
                else
                {
                    if (vnf.Current >= idxEnd)
                    {
                        if (vnf.NewSampleInfo != null)
                        {
                            SetNewSample();
                        }
                        else if (!HandleInterrupt())
                        {
                            vnf.Current = 0;
                            vnf.Active = false;
                            break;
                        }
                    }
                }
            }

            var end = (vsi.Flags & SampleFlag.Reverse) != 0
                ? vsi.Loop != null ? idxLoopStart : 0L
                : vsi.Loop != null
                    ? idxLoopEnd
                    : idxEnd;

            int done;
            if ((vnf.Increment > 0 && vnf.Current >= end) ||
                (vnf.Increment < 0 && vnf.Current <= end) ||
                vnf.Increment == 0)
            {
                done = 0;
            }
            else
            {
                done = Math.Min((int)((end - vnf.Current) / vnf.Increment + 1), todoInFrames);
                if (done < 0)
                {
                    done = 0;
                }
            }

            if (done == 0)
            {
                vnf.Active = false;
                break;
            }

            var endPos = vnf.Current + done * vnf.Increment;

            if (vnf.Volume != 0)
            {
                var newCurrent = endPos;
                var rampVolume = vnf.RampVolume;

                var frontLeft = playerSpeakerToChannelMap[SpeakerFlag.FrontLeft];
                var frontRight = playerSpeakerToChannelMap[SpeakerFlag.FrontRight];

                if ((vsi.Flags & SampleFlag.Stereo) != 0)
                {
                    if (vnf.PanningVolume[frontLeft] != 0)
                    {
                        newCurrent = MixSample(currentMixerInfo, vnf, sampleData!, 0, 2, vnf.PanningVolume[frontLeft],
                            vnf.OldPanningVolume[frontLeft], ref rampVolume, mixingBuffers[frontLeft], offsetInFrames,
                            done);
                    }

                    if (vnf.PanningVolume[frontRight] != 0)
                    {
                        rampVolume = vnf.RampVolume;
                        newCurrent = MixSample(currentMixerInfo, vnf, sampleData!, 1, 2, vnf.PanningVolume[frontRight],
                            vnf.OldPanningVolume[frontRight], ref rampVolume, mixingBuffers[frontRight], offsetInFrames,
                            done);
                    }
                }
                else if (vnf.Panning == (int)ChannelPanningType.Surround &&
                         currentMixerInfo.SurroundMode == SurroundMode.DolbyProLogic)
                {
                    for (var i = 0; i < mixingBuffers.Length; i++)
                    {
                        if (vnf.PanningVolume[i] != 0)
                        {
                            rampVolume = vnf.RampVolume;
                            newCurrent = i == frontRight
                                ? MixSample(currentMixerInfo, vnf, sampleData!, 0, 1, -vnf.PanningVolume[i],
                                    vnf.OldPanningVolume[i], ref rampVolume, mixingBuffers[i], offsetInFrames, done)
                                : MixSample(currentMixerInfo, vnf, sampleData!, 0, 1, vnf.PanningVolume[i],
                                    vnf.OldPanningVolume[i], ref rampVolume, mixingBuffers[i], offsetInFrames, done);
                        }
                    }
                }
                else
                {
                    for (var i = 0; i < mixingBuffers.Length; i++)
                    {
                        if (vnf.PanningVolume[i] != 0)
                        {
                            rampVolume = vnf.RampVolume;
                            newCurrent = MixSample(currentMixerInfo, vnf, sampleData!, 0, 1, vnf.PanningVolume[i],
                                vnf.OldPanningVolume[i], ref rampVolume, mixingBuffers[i], offsetInFrames, done);
                        }
                    }
                }

                vnf.RampVolume = rampVolume;
                vnf.Current = newCurrent;
            }
            else
            {
                vnf.Current = endPos;
            }

            todoInFrames -= done;
            offsetInFrames += done;
        }
    }

    private long MixSample(MixerInfo currentMixerInfo, VoiceInfo vnf, Array sampleData, uint sampleStartOffset,
        int sampleStep, int volume, int oldVolume, ref int rampVolume, int[] mixingBuffer, int offsetInFrames,
        int todoInFrames)
    {
        if (currentMixerInfo.InterpolationMode == InterpolationMode.Always)
        {
            if ((vnf.SampleInfo.Flags & SampleFlag._16Bits) != 0)
            {
                return Mix16Interpolation(SampleHelper.ConvertSampleTypeTo16Bit(sampleData, sampleStartOffset),
                    sampleStep, mixingBuffer, offsetInFrames, vnf.Current, vnf.Increment, todoInFrames, volume,
                    oldVolume, ref rampVolume);
            }

            return Mix8Interpolation(SampleHelper.ConvertSampleTypeTo8Bit(sampleData, sampleStartOffset), sampleStep,
                mixingBuffer, offsetInFrames, vnf.Current, vnf.Increment, todoInFrames, volume, oldVolume,
                ref rampVolume);
        }

        if ((vnf.SampleInfo.Flags & SampleFlag._16Bits) != 0)
        {
            return Mix16Normal(SampleHelper.ConvertSampleTypeTo16Bit(sampleData, sampleStartOffset), sampleStep,
                mixingBuffer, offsetInFrames, vnf.Current, vnf.Increment, todoInFrames, volume);
        }

        return Mix8Normal(SampleHelper.ConvertSampleTypeTo8Bit(sampleData, sampleStartOffset), sampleStep, mixingBuffer,
            offsetInFrames, vnf.Current, vnf.Increment, todoInFrames, volume);
    }

    private static long Mix8Normal(Span<sbyte> source, int sampleStep, int[] dest, int offsetInFrames, long index,
        long increment, int todoInFrames, int volume)
    {
        var len = source.Length;
        while (todoInFrames-- != 0)
        {
            var idx = (index >> FracBits) * sampleStep;
            if (idx >= len)
            {
                break;
            }

            dest[offsetInFrames++] += volume * (source[(int)idx] << 8);
            index += increment;
        }

        return index;
    }

    private static long Mix8Interpolation(Span<sbyte> source, int sampleStep, int[] dest, int offsetInFrames,
        long index, long increment, int todoInFrames, int volume, int oldVolume, ref int rampVolume)
    {
        var len = source.Length;

        if (rampVolume != 0)
        {
            oldVolume -= volume;
            while (todoInFrames-- != 0)
            {
                var idx = (int)((index >> FracBits) * sampleStep);
                if (idx >= len)
                {
                    break;
                }

                var a = (long)source[idx] << 8;
                var b = idx + sampleStep >= len ? a : (long)source[idx + sampleStep] << 8;
                var sample = (int)(a + (((b - a) * (index & FracMask)) >> FracBits));
                index += increment;
                dest[offsetInFrames++] += (((volume << ClickShift) + oldVolume * rampVolume) * sample) >> ClickShift;
                if (--rampVolume == 0)
                {
                    break;
                }
            }

            if (todoInFrames < 0)
            {
                return index;
            }
        }

        while (todoInFrames-- != 0)
        {
            var idx = (int)((index >> FracBits) * sampleStep);
            if (idx >= len)
            {
                break;
            }

            var a = (long)source[idx] << 8;
            var b = idx + sampleStep >= len ? a : (long)source[idx + sampleStep] << 8;
            var sample = (int)(a + (((b - a) * (index & FracMask)) >> FracBits));
            index += increment;
            dest[offsetInFrames++] += volume * sample;
        }

        return index;
    }

    private static long Mix16Normal(Span<short> source, int sampleStep, int[] dest, int offsetInFrames, long index,
        long increment, int todoInFrames, int volume)
    {
        var len = source.Length;
        while (todoInFrames-- != 0)
        {
            var idx = (index >> FracBits) * sampleStep;
            if (idx >= len)
            {
                break;
            }

            dest[offsetInFrames++] += volume * source[(int)idx];
            index += increment;
        }

        return index;
    }

    private static long Mix16Interpolation(Span<short> source, int sampleStep, int[] dest, int offsetInSamples,
        long index, long increment, int todoInFrames, int volume, int oldVolume, ref int rampVolume)
    {
        var len = source.Length;

        if (rampVolume != 0)
        {
            oldVolume -= volume;
            while (todoInFrames-- != 0)
            {
                var idx = (int)((index >> FracBits) * sampleStep);
                if (idx >= len)
                {
                    break;
                }

                long a = source[idx];
                var b = idx + sampleStep >= len ? a : source[idx + sampleStep];
                var sample = (int)(a + (((b - a) * (index & FracMask)) >> FracBits));
                index += increment;
                dest[offsetInSamples++] += (((volume << ClickShift) + oldVolume * rampVolume) * sample) >> ClickShift;
                if (--rampVolume == 0)
                {
                    break;
                }
            }

            if (todoInFrames < 0)
            {
                return index;
            }
        }

        while (todoInFrames-- != 0)
        {
            var idx = (int)((index >> FracBits) * sampleStep);
            if (idx >= len)
            {
                break;
            }

            long a = source[idx];
            var b = idx + sampleStep >= len ? a : source[idx + sampleStep];
            var sample = (int)(a + (((b - a) * (index & FracMask)) >> FracBits));
            index += increment;
            dest[offsetInSamples++] += volume * sample;
        }

        return index;
    }

    private static void MixConvertTo32(int[] buffer, int todoInFrames)
    {
        var offset = 0;
        var remain = todoInFrames & 3;

        for (todoInFrames >>= 2; todoInFrames != 0; todoInFrames--)
        {
            var x1 = (long)buffer[offset] << MixBitShift;
            var x2 = (long)buffer[offset + 1] << MixBitShift;
            var x3 = (long)buffer[offset + 2] << MixBitShift;
            var x4 = (long)buffer[offset + 3] << MixBitShift;

            x1 = x1 >= 2147483647 ? 2147483646 : x1 < -2147483647 ? -2147483647 : x1;
            x2 = x2 >= 2147483647 ? 2147483646 : x2 < -2147483647 ? -2147483647 : x2;
            x3 = x3 >= 2147483647 ? 2147483646 : x3 < -2147483647 ? -2147483647 : x3;
            x4 = x4 >= 2147483647 ? 2147483646 : x4 < -2147483647 ? -2147483647 : x4;

            buffer[offset] = (int)x1;
            buffer[offset + 1] = (int)x2;
            buffer[offset + 2] = (int)x3;
            buffer[offset + 3] = (int)x4;
            offset += 4;
        }

        while (remain-- != 0)
        {
            var x1 = (long)buffer[offset] << MixBitShift;
            x1 = x1 >= 2147483647 ? 2147483646 : x1 < -2147483647 ? -2147483647 : x1;
            buffer[offset++] = (int)x1;
        }
    }
}