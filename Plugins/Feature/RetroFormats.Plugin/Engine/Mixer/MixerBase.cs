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
    protected int MixerChannelCount;
    protected int MixerFrequency;
    protected int StereoSeparation = 128;
    protected int VirtualChannelCount;
    protected VoiceInfo[] VoiceInfo = null!;

    public void Initialize(int virtualChannels, int mixerChannels)
    {
        VirtualChannelCount = virtualChannels;
        MixerChannelCount = mixerChannels;
        VoiceInfo = new VoiceInfo[VirtualChannelCount];
        ClearVoices();
        InitMixer();
    }

    public void Cleanup()
    {
        CleanupMixer();
        VoiceInfo = null!;
    }

    public void ClearVoices()
    {
        for (var i = 0; i < VirtualChannelCount; i++)
        {
            VoiceInfo[i] = new VoiceInfo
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
                PanningVolume = new int[MixerChannelCount],
                OldPanningVolume = new int[MixerChannelCount],
                Current = 0,
                Increment = 0
            };
        }
    }

    public void SetOutputFormat(OutputInfo outputInformation)
    {
        MixerFrequency = outputInformation.Frequency;
    }

    public void SetStereoSeparation(int separation)
    {
        if (separation > 100)
        {
            separation = 100;
        }

        StereoSeparation = separation * 128 / 100;
    }

    public VoiceInfo[] GetMixerChannels()
        => VoiceInfo;

    public bool IsActive(int channel)
        => VoiceInfo[channel].Active;

    public void EnableChannel(int channel, bool enable)
    {
        VoiceInfo[channel].Enabled = enable;
    }

    protected abstract void InitMixer();
    protected abstract void CleanupMixer();
    public abstract int GetClickConstant();

    public abstract void Mixing(MixerInfo currentMixerInfo, int[][][] channelMap, int offsetInFrames, int todoInFrames,
        ReadOnlyDictionary<SpeakerFlag, int> playerSpeakerToChannelMap);

    public abstract void ConvertMixedData(int[] buffer, int todoInFrames);
}