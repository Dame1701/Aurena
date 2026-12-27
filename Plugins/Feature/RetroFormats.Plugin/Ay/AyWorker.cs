// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Polycode.NostalgicPlayer.Kit.Bases;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Containers.Flags;
using Polycode.NostalgicPlayer.Kit.Containers.Types;
using Polycode.NostalgicPlayer.Kit.Interfaces.Agents;
using Polycode.NostalgicPlayer.Kit.Interfaces.Agents.Players;
using Polycode.NostalgicPlayer.Kit.Utility.Interfaces;

namespace Polycode.NostalgicPlayer.Agent.Player.Ay;

/// <summary>
///     NostalgicPlayer player-agent worker for <c>.ay</c> (ZX Spectrum / Amstrad CPC) chiptunes. It runs the
///     tune's embedded Z80 code (via <see cref="AyReplayDriver" />), renders the AY chip plus the Spectrum beeper
///     to PCM, and — in BufferDirect mode, the same path SID uses — hands each 50 Hz frame of samples to the
///     virtual channels for the host to consume.
/// </summary>
public sealed class AyWorker(ISettingsFactory settingsFactory) : ModulePlayerAgentBase, IMixedBufferPlayer, IDuration, IAgentSettingsRegistrar
{
    private const double FramesPerSecond = 50.0;
    private const int FallbackDefaultLengthSeconds = 180; // used until the host setting is read

    // Many .ay tunes (especially beeper ones) declare no length (the SongLength field is optional and often
    // left 0 by the ripper). Rather than report a zero duration — which a host treats as an instantly-
    // finished track — such songs get a host-configurable default play time, then auto-advance, the way
    // chiptune players conventionally handle looping tunes. Read from settings so a track (re)start / rescan
    // picks up changes; seeded here for the brief window before the first read.
    private int _defaultLengthFrames = (int)(FallbackDefaultLengthSeconds * FramesPerSecond);
    private AyReplayDriver? _driver;
    private long? _endFrame;

    // Playback position and end, both counted in 50 Hz frames (one per Play). A song with a declared length
    // ends after its play + fade frames; a zero length means "unknown", so it loops until the user moves on.
    private long _framesPlayed;
    private short[] _left = [];

    private AyModule? _module;
    private short[] _right = [];
    private int _sampleRate;
    private int _songIndex;

    public override VirtualChannelType VirtualChannelType => VirtualChannelType.MixedBuffer;

    // IMixedBufferPlayer: this worker renders finished PCM itself, so it has no per-voice mixer state to
    // reconfigure and no per-channel visuals to report.
    public void ChangeMixerConfiguration(PlayerMixerInfo mixerInfo)
    {
    }

    public bool SupportVisualChannels => false;

    public ChannelChanged[]? VisualChannels => null;

    public override string[] FileExtensions => ["ay"];

    // AY chips have three tone channels; a TurboSound/dual-chip .ay would double this, but this driver
    // renders a single chip.
    public override int ModuleChannelCount => 3;

    public override SubSongInfo SubSongs => _module != null ? new SubSongInfo(_module.Songs.Count, _module.FirstSong) : base.SubSongs;

    public override string Title => _module != null && _songIndex < _module.Songs.Count ? _module.Songs[_songIndex].Name : string.Empty;

    public override string Author => _module?.Author ?? string.Empty;

    #region IAgentSettingsRegistrar

    // Identifies the settings owner to the host. In NostalgicPlayer this selects the settings window; hosts
    // like Aurena drive the same keys through their own editor.
    public Guid GetSettingsAgentId() => Guid.Parse("64E0D77F-FA02-4202-9A4C-FACEACA6C324");

    #endregion

    public override AgentResult Identify(PlayerFileInfo fileInfo)
    {
        var stream = fileInfo.ModuleStream;
        if (stream.Length < 8)
        {
            return AgentResult.Unknown;
        }

        stream.Seek(0, SeekOrigin.Begin);
        Span<byte> header = stackalloc byte[8];
        stream.ReadExactly(header);

        return AyModuleLoader.IsAyFile(header) ? AgentResult.Ok : AgentResult.Unknown;
    }

    public override AgentResult Load(PlayerFileInfo fileInfo, out string errorMessage)
    {
        try
        {
            var stream = fileInfo.ModuleStream;
            stream.Seek(0, SeekOrigin.Begin);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);

            _module = AyModuleLoader.Load(buffer.ToArray());
            _songIndex = _module.FirstSong;

            // Read the host's default-length setting now, before CalculateDuration (scan) or InitSound use it.
            var defaultSeconds = settingsFactory.GetSettings()
                .GetIntEntry("Ay", "DefaultLengthSeconds", FallbackDefaultLengthSeconds);

            _defaultLengthFrames = (int)(Math.Max(1, defaultSeconds) * FramesPerSecond);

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
            errorMessage = "No .ay module loaded.";
            return false;
        }

        _songIndex = Math.Clamp(songNumber, 0, _module.Songs.Count - 1);
        _endFrame = EndFrameFor(_module.Songs[_songIndex]);
        _framesPlayed = 0;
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
        _left = new short[rate]; // one frame is rate/50 samples; generous headroom avoids any edge overrun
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
            return;
        }

        VirtualChannels.MixedBufferChannels[0].PlayBuffer(_left, 0, (uint)count, PlayBufferFlag._16Bit);
        VirtualChannels.MixedBufferChannels[1].PlayBuffer(_right, 0, (uint)count, PlayBufferFlag._16Bit);

        _framesPlayed++;
        if (_framesPlayed >= _endFrame)
        {
            HasEndReached = true;
        }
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
            return; // wait until both the module and the output rate are known
        }

        // Mix levels are host settings (percent). Read them here so a track (re)start picks up any change.
        var settings = settingsFactory.GetSettings();
        var ayVolume = settings.GetIntEntry("Ay", "AyVolume", 100) / 100f;
        var beeperVolume = settings.GetIntEntry("Ay", "BeeperVolume", 100) / 100f;
        var stereoSeparation = settings.GetIntEntry("Ay", "StereoSeparation", 100) / 100f;

        _driver?.Dispose();
        _driver = new AyReplayDriver(_module.Songs[_songIndex], _sampleRate, ayVolume, beeperVolume, stereoSeparation);
    }

    #region IDuration

    public DurationInfo[] CalculateDuration()
    {
        if (_module == null)
        {
            return [];
        }

        var result = new DurationInfo[_module.Songs.Count];
        for (var i = 0; i < _module.Songs.Count; i++)
        {
            var total = TimeSpan.FromSeconds(EndFrameFor(_module.Songs[i]) / FramesPerSecond);

            // The BufferDirect seek path repositions by fast-forwarding the emulator, not by position
            // snapshots, so none are needed here — only the total time is consumed (for the seek bar).
            result[i] = new DurationInfo(total, []);
        }

        return result;
    }

    // The song's declared length in 50 Hz frames, or the (configurable) unknown-length default when it
    // declares none. Used for both the reported duration and the auto-advance point, so they always agree.
    private long EndFrameFor(AySong song) =>
        song.SongLength > 0 ? song.SongLength + song.FadeLength : _defaultLengthFrames;

    public void SetSongPosition(PositionInfo positionInfo)
    {
        // Not used: the BufferDirect path seeks by fast-forwarding the driver, never by snapshot.
    }

    public TimeSpan GetRestartTime() => TimeSpan.Zero;

    #endregion

}