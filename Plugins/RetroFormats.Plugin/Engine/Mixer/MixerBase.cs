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

internal abstract class MixerBase
{
    protected const int MasterVolume = 256;
    protected int mixerChannelCount;
    protected int mixerFrequency;
    protected int stereoSeparation = 128;
    protected int virtualChannelCount;
    protected VoiceInfo[] voiceInfo = null!;

    public void Initialize(int virtualChannels, int mixerChannels)
    {
        virtualChannelCount = virtualChannels;
        mixerChannelCount = mixerChannels;
        voiceInfo = new VoiceInfo[virtualChannelCount];
        ClearVoices();
        InitMixer();
    }

    public void Cleanup()
    {
        CleanupMixer();
        voiceInfo = null!;
    }

    public void ClearVoices()
    {
        for (var i = 0; i < virtualChannelCount; i++)
        {
            voiceInfo[i] = new VoiceInfo
            {
                Enabled = true,
                Kick = false,
                Active = false,
                Flags = VoiceFlag.None,
                SampleInfo = new VoiceSampleInfo(),
                Frequency = 10000,
                Volume = 0,
                Panning = (int)((i & 3) == 0 || (i & 3) == 3 ? ChannelPanningType.Left : ChannelPanningType.Right),
                RampVolume = 0,
                PanningVolume = new int[mixerChannelCount],
                OldPanningVolume = new int[mixerChannelCount],
                Current = 0,
                Increment = 0
            };
        }
    }

    public void SetOutputFormat(OutputInfo outputInformation)
    {
        mixerFrequency = outputInformation.Frequency;
    }

    public void SetStereoSeparation(int separation)
    {
        if (separation > 100)
        {
            separation = 100;
        }

        stereoSeparation = separation * 128 / 100;
    }

    public VoiceInfo[] GetMixerChannels()
    {
        return voiceInfo;
    }

    public bool IsActive(int channel)
    {
        return voiceInfo[channel].Active;
    }

    public void EnableChannel(int channel, bool enable)
    {
        voiceInfo[channel].Enabled = enable;
    }

    protected abstract void InitMixer();
    protected abstract void CleanupMixer();
    public abstract int GetClickConstant();

    public abstract void Mixing(MixerInfo currentMixerInfo, int[][][] channelMap, int offsetInFrames, int todoInFrames,
        ReadOnlyDictionary<SpeakerFlag, int> playerSpeakerToChannelMap);

    public abstract void ConvertMixedData(int[] buffer, int todoInFrames);
}