// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Containers.Types;
using Polycode.NostalgicPlayer.Kit.Interfaces.Channels;
using RetroFormats.Plugin.Engine.Mixer;

namespace RetroFormats.Plugin.Engine;

/// <summary>
///     Builds the virtual channels a NostalgicPlayer agent plays into, in the shape its
///     <see cref="VirtualChannelType" /> asks for. A <c>MixedBuffer</c> agent renders finished PCM into
///     <see cref="DirectPcmChannel" />s; every other kind drives mixer <see cref="ChannelParser" />s, directly
///     (<c>Module</c>, <c>Buffer</c>) or through a <see cref="PaulaChannel" /> (<c>Paula</c>).
/// </summary>
internal static class AgentChannels
{
    public const int MaxChannels = IModuleChannel.MaxNumberOfChannels;

    public static DirectPcmChannel[] NewDirect()
        => New<DirectPcmChannel>();

    public static ChannelParser[] NewMixer()
        => New<ChannelParser>();

    public static VirtualChannelInfo ForDirect(DirectPcmChannel[] channels)
        => new(channels.ToArray<IMixedBufferChannel>());

    public static VirtualChannelInfo ForMixer(VirtualChannelType type, ChannelParser[] channels)
        => type switch
        {
            VirtualChannelType.Module => new VirtualChannelInfo(channels.ToArray<IModuleChannel>()),
            VirtualChannelType.Buffer => new VirtualChannelInfo(channels.ToArray<IBufferChannel>()),
            VirtualChannelType.Paula => new VirtualChannelInfo(
                channels.Select(IPaulaChannel (channel) => new PaulaChannel(channel)).ToArray()),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Not a mixer-driven channel type")
        };

    // Channels that go nowhere, for driving an agent without playing it (duration scans).
    public static VirtualChannelInfo Detached(VirtualChannelType type)
        => type == VirtualChannelType.MixedBuffer ? ForDirect(NewDirect()) : ForMixer(type, NewMixer());

    private static T[] New<T>()
        where T : new()
    {
        var channels = new T[MaxChannels];
        for (var i = 0; i < channels.Length; i++)
        {
            channels[i] = new T();
        }

        return channels;
    }
}
