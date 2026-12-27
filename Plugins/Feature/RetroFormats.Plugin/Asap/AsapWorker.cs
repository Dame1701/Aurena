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
using SfAsap = Sf.Asap;

namespace Polycode.NostalgicPlayer.Agent.Player.Asap;

/// <summary>
///     NostalgicPlayer player-agent worker for Atari 8-bit POKEY chiptunes. It drives the vendored ASAP engine
///     (<see cref="SfAsap.ASAP" />) — 6502 + POKEY emulation — which renders finished interleaved 16-bit PCM in a
///     single <c>Generate</c> call. In BufferDirect mode (the same path SID uses) each block of samples is
///     de-interleaved into the virtual channels for the host to consume.
/// </summary>
public sealed class AsapWorker(ISettingsFactory settingsFactory) : ModulePlayerAgentBase, IMixedBufferPlayer, IDuration, IAgentSettingsRegistrar
{
    // Samples-per-channel emitted per Play call. A block of this size is rendered, split into the virtual
    // channels, then handed to the host; the base calls Play often enough to keep the mixer fed.
    private const int BufferSize = 512;

    private const int FallbackDefaultLengthSeconds = 180; // used until the host setting is read

    // ASAP formats are self-contained module files (unlike Ay's companion .d8/.d15 sample files, deferred).
    // Internal rather than private so ExternalDurationRefresh can name the same set: these are the formats
    // whose stored duration falls back to DefaultAsapLengthSeconds, and a second hand-kept list would drift.
    internal static readonly string[] Extensions =
        ["sap", "cmc", "cm3", "cmr", "cms", "dmc", "dlt", "mpt", "mpd", "rmt", "tmc", "tm8", "tm2", "fc"];

    private SfAsap.ASAP? _asap;
    private int _blockShift; // bytes-per-frame = 1 << _blockShift for S16LE (== native channel count)
    private int _channels = 2; // the tune's native channel count (1 = mono POKEY, 2 = dual-POKEY stereo)

    // Many chiptunes declare no length (they loop). Such songs get a host-configurable default play time and
    // then auto-advance, the way chiptune players conventionally handle looping tunes. Read from settings so a
    // track (re)start / rescan picks up changes.
    private int _defaultLengthMs = FallbackDefaultLengthSeconds * 1000;
    private SfAsap.ASAPInfo? _info;
    private short[] _left = [];
    private byte[] _renderBuffer = [];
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

    public override string[] FileExtensions => Extensions;

    // POKEY tunes are mono; a dual-POKEY (stereo) tune reports two channels. ASAP renders interleaved to match.
    public override int ModuleChannelCount => _channels;

    public override SubSongInfo SubSongs =>
        _info != null ? new SubSongInfo(_info.GetSongs(), _info.GetDefaultSong()) : base.SubSongs;

    public override string Title => _info?.GetTitleOrFilename() ?? string.Empty;

    public override string Author => _info?.GetAuthor() ?? string.Empty;

    #region IAgentSettingsRegistrar

    // Identifies the settings owner to the host (matches the agent's format id in AsapAgent.cs).
    public Guid GetSettingsAgentId() => Guid.Parse("3182DF70-44B4-4F26-9420-813A1233196E");

    #endregion

    public override AgentResult Identify(PlayerFileInfo fileInfo)
    {
        // Cheap extension gate first, then confirm by actually parsing the metadata — several ASAP formats
        // share extensions with unrelated files, so the parse is what really claims the file.
        if (!SfAsap.ASAPInfo.IsOurFile(fileInfo.FileName))
        {
            return AgentResult.Unknown;
        }

        try
        {
            var bytes = ReadAll(fileInfo);
            var info = new SfAsap.ASAPInfo();
            info.Load(fileInfo.FileName, bytes, bytes.Length);
            return AgentResult.Ok;
        }
        catch (SfAsap.ASAPFormatException)
        {
            return AgentResult.Unknown;
        }
    }

    public override AgentResult Load(PlayerFileInfo fileInfo, out string errorMessage)
    {
        try
        {
            var bytes = ReadAll(fileInfo);

            var asap = new SfAsap.ASAP();
            asap.Load(fileInfo.FileName, bytes, bytes.Length);

            _asap = asap;
            _info = asap.GetInfo();
            _channels = Math.Clamp(_info.GetChannels(), 1, 2);
            _songIndex = _info.GetDefaultSong();

            // Read the host's default-length setting now, before CalculateDuration (scan) or InitSound use it.
            var defaultSeconds = settingsFactory.GetSettings()
                .GetIntEntry("Asap", "DefaultLengthSeconds", FallbackDefaultLengthSeconds);
            _defaultLengthMs = Math.Max(1, defaultSeconds) * 1000;

            errorMessage = string.Empty;
            return AgentResult.Ok;
        }
        catch (SfAsap.ASAPFormatException ex)
        {
            errorMessage = ex.Message;
            _asap = null;
            _info = null;
            return AgentResult.Error;
        }
    }

    public override bool InitSound(int songNumber, out string errorMessage)
    {
        if (!base.InitSound(songNumber, out errorMessage))
        {
            return false;
        }

        if (_asap == null || _info == null)
        {
            errorMessage = "No ASAP module loaded.";
            return false;
        }

        _songIndex = Math.Clamp(songNumber, 0, _info.GetSongs() - 1);
        HasEndReached = false;
        StartSong();
        return true;
    }

    public void SetOutputFormat(uint mixerFrequency, int channels)
    {
        _sampleRate = (int)mixerFrequency;

        // Each Play emits BufferSize samples per channel, so Play runs at sampleRate/BufferSize Hz — tell the
        // base so its time/position tracking is accurate (default is 50 Hz, which would misreport the clock).
        PlayingFrequency = (float)_sampleRate / BufferSize;

        AllocateBuffers();
        StartSong(); // (re)start at the new rate; guarded, so harmless if InitSound hasn't run yet
    }

    public override void Play()
    {
        if (_asap == null || _renderBuffer.Length == 0)
        {
            return;
        }

        var wantedBytes = _renderBuffer.Length;
        var gotBytes = _asap.Generate(_renderBuffer, wantedBytes, SfAsap.ASAPSampleFormat.S16LE);
        var frames = gotBytes >> _blockShift; // samples per channel actually produced

        if (frames > 0)
        {
            // BufferDirect always drives two output channels (VirtualChannels[0] = left, [1] = right), so a
            // stereo tune de-interleaves its frame-major PCM (L,R,L,R, ...) and a mono tune duplicates each
            // sample to both. Filling only one channel would stall the direct render (it reads both).
            if (_channels == 2)
            {
                for (int i = 0, k = 0; i < frames; i++, k += 4)
                {
                    _left[i] = (short)(_renderBuffer[k] | _renderBuffer[k + 1] << 8);
                    _right[i] = (short)(_renderBuffer[k + 2] | _renderBuffer[k + 3] << 8);
                }
            }
            else
            {
                for (int i = 0, k = 0; i < frames; i++, k += 2)
                {
                    var sample = (short)(_renderBuffer[k] | _renderBuffer[k + 1] << 8);
                    _left[i] = sample;
                    _right[i] = sample;
                }
            }

            VirtualChannels.MixedBufferChannels[0].PlayBuffer(_left, 0, (uint)frames, PlayBufferFlag._16Bit);
            VirtualChannels.MixedBufferChannels[1].PlayBuffer(_right, 0, (uint)frames, PlayBufferFlag._16Bit);
        }

        // A short read means the engine hit the song's duration (or detected silence): the song has ended.
        if (gotBytes < wantedBytes)
        {
            HasEndReached = true;
        }
    }

    // (Re)prepares the engine to play the current song at the current output rate. Guarded so it can be called
    // from both InitSound and SetOutputFormat regardless of their order.
    private void StartSong()
    {
        if (_asap == null || _info == null || _sampleRate <= 0)
        {
            return;
        }

        _asap.SetSampleRate(_sampleRate);

        var known = _info.GetDuration(_songIndex); // milliseconds, or -1 when the tune declares no length
        var durationMs = known > 0 ? known : _defaultLengthMs;
        _asap.PlaySong(_songIndex, durationMs);
    }

    private void AllocateBuffers()
    {
        if (_channels <= 0)
        {
            return;
        }

        _blockShift = _channels; // S16LE: 4 bytes/frame stereo, 2 bytes/frame mono
        _renderBuffer = new byte[BufferSize << _blockShift];
        _left = new short[BufferSize];
        _right = new short[BufferSize];
    }

    private static byte[] ReadAll(PlayerFileInfo fileInfo)
    {
        var stream = fileInfo.ModuleStream;
        stream.Seek(0, SeekOrigin.Begin);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    #region IDuration

    public DurationInfo[] CalculateDuration()
    {
        if (_info == null)
        {
            return [];
        }

        var songs = _info.GetSongs();
        var result = new DurationInfo[songs];
        for (var i = 0; i < songs; i++)
        {
            var ms = _info.GetDuration(i);
            var total = TimeSpan.FromMilliseconds(ms > 0 ? ms : _defaultLengthMs);

            // The BufferDirect path has no position snapshots; only the total time is consumed (seek bar).
            result[i] = new DurationInfo(total, []);
        }

        return result;
    }

    public void SetSongPosition(PositionInfo positionInfo)
    {
        // Not used: the BufferDirect path has no position snapshots to restore.
    }

    public TimeSpan GetRestartTime() => TimeSpan.Zero;

    #endregion

}