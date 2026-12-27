// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Bases;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Containers.Flags;
using Polycode.NostalgicPlayer.Kit.Containers.Types;
using Polycode.NostalgicPlayer.Kit.Interfaces.Agents.Players;
using Polycode.NostalgicPlayer.Kit.Utility.Interfaces;

namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
///     NostalgicPlayer player-agent worker for <c>.psg</c> AY register dumps. It renders one recorded frame per
///     <see cref="Play" /> (via <see cref="PsgReplayDriver" />) and — in BufferDirect mode, the same path
///     <c>.ay</c> and SID use — hands each frame of samples to the virtual channels for the host to consume.
/// </summary>
/// <remarks>
///     A dump has no init routine, no subsongs and no metadata, and its length is the number of recorded frames
///     — so unlike <c>.ay</c>, the duration here is exact and the unknown-length fallback never applies. It
///     shares the AY mix settings, since it is the same chip through the same renderer.
/// </remarks>
public sealed class PsgWorker(ISettingsFactory settingsFactory) : ModulePlayerAgentBase, IMixedBufferPlayer, IDuration, ISilentSeek
{
    private PsgReplayDriver? _driver;
    private short[] _left = [];
    private PsgModule? _module;
    private short[] _right = [];
    private int _sampleRate;

    public override VirtualChannelType VirtualChannelType => VirtualChannelType.MixedBuffer;

    // IMixedBufferPlayer: this worker renders finished PCM itself, so it has no per-voice mixer state to
    // reconfigure and no per-channel visuals to report.
    public void ChangeMixerConfiguration(PlayerMixerInfo mixerInfo)
    {
    }

    public bool SupportVisualChannels => false;

    public ChannelChanged[]? VisualChannels => null;

    public override string[] FileExtensions => ["psg"];

    // The AY's three tone channels. A dump of a TurboSound (dual-chip) machine holds only the first chip's
    // writes, so three is the whole of what a .psg can carry.
    public override int ModuleChannelCount => 3;

    public override AgentResult Identify(PlayerFileInfo fileInfo)
    {
        var stream = fileInfo.ModuleStream;
        if (stream.Length < 16)
        {
            return AgentResult.Unknown;
        }

        stream.Seek(0, SeekOrigin.Begin);
        Span<byte> header = stackalloc byte[4];
        stream.ReadExactly(header);

        return PsgModuleLoader.IsPsgFile(header) ? AgentResult.Ok : AgentResult.Unknown;
    }

    public override AgentResult Load(PlayerFileInfo fileInfo, out string errorMessage)
    {
        try
        {
            var stream = fileInfo.ModuleStream;
            stream.Seek(0, SeekOrigin.Begin);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);

            _module = PsgModuleLoader.Load(buffer.ToArray());

            errorMessage = string.Empty;
            return AgentResult.Ok;
        }
        catch (AyFormatException ex)
        {
            errorMessage = ex.Message;
            _module = null;
            return AgentResult.Error;
        }
    }

    public override bool InitSound(int songNumber, out string errorMessage)
    {
        if (!base.InitSound(songNumber, out errorMessage))
        {
            return false;
        }

        if (_module == null)
        {
            errorMessage = "No .psg dump loaded.";
            return false;
        }

        HasEndReached = false;
        BuildDriver();
        return true;
    }

    public void SetOutputFormat(uint mixerFrequency, int channels)
    {
        var rate = (int)mixerFrequency;
        if (rate == _sampleRate && _driver != null)
        {
            return; // a re-issue during a seek: InitSound already rebuilt the driver at this rate
        }

        _sampleRate = rate;
        _left = new short[rate]; // one frame is rate/FrameRateHz samples; a second of headroom covers any rate
        _right = new short[rate];
        BuildDriver();
    }

    public override void Play()
    {
        if (_driver == null)
        {
            return;
        }

        var count = _driver.RenderFrame(_left, _right);
        if (count <= 0)
        {
            HasEndReached = true; // the dump has run out — there is no loop point to return to
            return;
        }

        VirtualChannels.MixedBufferChannels[0].PlayBuffer(_left, 0, (uint)count, PlayBufferFlag._16Bit);
        VirtualChannels.MixedBufferChannels[1].PlayBuffer(_right, 0, (uint)count, PlayBufferFlag._16Bit);
    }

    public override void CleanupSound()
    {
        _driver?.Dispose();
        _driver = null;
    }

    public override void CleanupPlayer()
    {
        CleanupSound();
        base.CleanupPlayer();
    }

    private void BuildDriver()
    {
        if (_module == null || _sampleRate <= 0)
        {
            return; // wait until both the dump and the output rate are known
        }

        // The AY mix is a host setting (percent), shared with .ay — same chip, same renderer. Read here so a
        // track (re)start picks up any change. There is no beeper level: a dump holds AY writes only.
        var settings = settingsFactory.GetSettings();
        var ayVolume = settings.GetIntEntry("Ay", "AyVolume", 100) / 100f;
        var stereoSeparation = settings.GetIntEntry("Ay", "StereoSeparation", 100) / 100f;

        _driver?.Dispose();
        _driver = new PsgReplayDriver(_module, _sampleRate, ayVolume, stereoSeparation);
    }

    #region ISilentSeek

    /// <summary>
    ///     Repositions to <paramref name="position" />. Each frame of a dump carries its whole register state,
    ///     so this is a jump — the host's render-and-discard fast-forward never has to run.
    /// </summary>
    public void SeekSilent(TimeSpan position)
    {
        if (_module == null)
        {
            return;
        }

        _driver?.SeekToFrame((int)Math.Round(position.TotalSeconds * _module.FrameRateHz));
    }

    #endregion

    #region IDuration

    public DurationInfo[] CalculateDuration()
    {
        if (_module == null)
        {
            return [];
        }

        var total = TimeSpan.FromSeconds(_module.FrameCount / _module.FrameRateHz);

        // No position snapshots: seeking goes through SeekSilent, which addresses frames directly. Only the
        // total time is consumed (for the seek bar).
        return [new DurationInfo(total, [])];
    }

    public void SetSongPosition(PositionInfo positionInfo)
    {
        // Not used: the BufferDirect path seeks through SeekSilent, never by snapshot.
    }

    public TimeSpan GetRestartTime() => TimeSpan.Zero;

    #endregion
}
