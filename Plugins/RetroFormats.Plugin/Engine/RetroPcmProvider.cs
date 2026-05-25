// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.InteropServices;
using Audora.Core;
using Polycode.NostalgicPlayer.Kit.Bases;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Containers.Flags;
using Polycode.NostalgicPlayer.Kit.Interfaces;
using Polycode.NostalgicPlayer.Kit.Streams;
using RetroFormats.Plugin.Engine.Mixer;
using RetroFormats.Plugin.Engine.Mixer.Containers;

namespace RetroFormats.Plugin.Engine;

internal sealed class RetroPcmProvider : IPcmSampleProvider, IDisposable
{
    private const int MaxChannels = IChannel.MaxNumberOfChannels;

    private static readonly FieldInfo? WorkingPositionField = typeof(ModulePlayerWithPositionDurationAgentBase)
        .GetField("workingPositionSubSong", BindingFlags.NonPublic | BindingFlags.Instance);

    private static readonly ReadOnlyDictionary<SpeakerFlag, int> SpeakerMap =
        new(new Dictionary<SpeakerFlag, int>
        {
            { SpeakerFlag.FrontLeft, 0 },
            { SpeakerFlag.FrontRight, 1 }
        });

    private readonly IModulePlayerAgent _agent;
    private readonly int[][][]? _channelMap;
    private readonly DirectPcmChannel[]? _directChannels;
    private readonly DurationInfo[]? _durationInfo;
    private readonly bool _isBufferDirect;

    private readonly Lock _lock = new();
    private readonly MixerNormal? _mixer;
    private readonly MixerInfo _mixerInfo;
    private readonly int[]? _mixLeft;
    private readonly int[]? _mixRight;
    private readonly ChannelParser[]? _npChannels;
    private readonly int _subsongIndex;
    private volatile bool _isDisposed;

    private const int MaxBufferedChunks = 20;
    private readonly Queue<byte[]> _preBuffer = new();
    private readonly Lock _bufferLock = new();
    private Thread? _renderThread;
    private volatile bool _renderRunning;
    private volatile bool _streamEnded;
    private TimeSpan _pendingFastForward = TimeSpan.MinValue;

    public RetroPcmProvider(IModulePlayerAgent agent, string filePath, int subsongIndex, int sampleRate = 44100,
        int channelCount = 2)
    {
        _agent = agent;
        _subsongIndex = subsongIndex;
        SampleRate = sampleRate;
        ChannelCount = channelCount;

        using var loader = new SimpleLoader(filePath);
        using var fileStream = loader.OpenFile();
        var moduleStream = new ModuleStream(fileStream, false);
        var fileInfo = new PlayerFileInfo(filePath, moduleStream, loader);

        if (_agent.Load(fileInfo, out var loadError) != AgentResult.Ok)
        {
            throw new InvalidOperationException($"Failed to load '{filePath}': {loadError}");
        }

        if (!_agent.InitPlayer(out var initError))
        {
            throw new InvalidOperationException($"Failed to init player for '{filePath}': {initError}");
        }

        _isBufferDirect = (_agent.SupportFlags & ModulePlayerSupportFlag.BufferDirect) != 0;
        _mixerInfo = new MixerInfo { InterpolationMode = InterpolationMode.None };

        if (_isBufferDirect)
        {
            _directChannels = new DirectPcmChannel[MaxChannels];
            for (var i = 0; i < MaxChannels; i++)
            {
                _directChannels[i] = new DirectPcmChannel();
            }

            var directVirtual = new IChannel[MaxChannels];
            for (var i = 0; i < MaxChannels; i++)
                directVirtual[i] = _directChannels[i];
            _agent.VirtualChannels = directVirtual;
        }
        else
        {
            _mixer = new MixerNormal();
            _mixer.Initialize(MaxChannels, 2);
            _mixer.SetOutputFormat(new OutputInfo(2, sampleRate, 4096, SpeakerFlag.FrontLeft | SpeakerFlag.FrontRight));

            _npChannels = new ChannelParser[MaxChannels];
            for (var i = 0; i < MaxChannels; i++)
            {
                _npChannels[i] = new ChannelParser();
            }

            var npVirtual = new IChannel[MaxChannels];
            for (var i = 0; i < MaxChannels; i++)
                npVirtual[i] = _npChannels[i];
            _agent.VirtualChannels = npVirtual;

            var maxTickSamples = sampleRate / 10 + 64;
            _mixLeft = new int[maxTickSamples];
            _mixRight = new int[maxTickSamples];

            _channelMap = new int[MaxChannels][][];
            for (var i = 0; i < MaxChannels; i++)
            {
                _channelMap[i] = [_mixLeft, _mixRight];
            }
        }

        if (_agent is IDuration durationAgent)
        {
            _durationInfo = durationAgent.CalculateDuration();

            if (_agent is IModuleDuration moduleDurationAgent)
            {
                moduleDurationAgent.SetSubSong(subsongIndex, out _);
            }
        }

        if (!_agent.InitSound(subsongIndex, out var soundError))
        {
            throw new InvalidOperationException(
                $"Failed to init sound for '{filePath}' subsong {subsongIndex}: {soundError}");
        }

        // SetOutputFormat must come after InitSound for SID: CreateSidEmulation (called
        // inside InitSound) registers the SID chips, so InstalledSids() is 0 before it runs.
        _agent.SetOutputFormat((uint)sampleRate, channelCount);

        _agent.HasEndReached = false;
    }

    public int SampleRate { get; }
    public int ChannelCount { get; }

    public TimeSpan Duration =>
        _durationInfo != null && _subsongIndex < _durationInfo.Length
            ? _durationInfo[_subsongIndex].TotalTime
            : TimeSpan.Zero;

    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed) return;
            _isDisposed = true;
        }

        StopRendering();

        _mixer?.Cleanup();
        try
        {
            _agent.CleanupSound();
            _agent.CleanupPlayer();
        }
        catch
        {
            // Best-effort cleanup
        }
    }

    public void StartRendering()
    {
        lock (_lock)
        {
            if (_renderRunning || _isDisposed) return;
            _renderRunning = true;
        }

        _renderThread = new Thread(RenderLoop)
        {
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
            Name = "RetroAudioRender"
        };
        _renderThread.Start();
    }

    public void StopRendering()
    {
        _renderRunning = false;
        _renderThread?.Join(TimeSpan.FromMilliseconds(500));
        _renderThread = null;
    }

    public event EventHandler? EndReached;

    public (byte[] Data, bool HasEnded) FillBuffer()
    {
        if (_isDisposed) return ([], true);

        byte[]? data;
        bool hasEnded;
        lock (_bufferLock)
        {
            _preBuffer.TryDequeue(out data);
            hasEnded = _streamEnded && _preBuffer.Count == 0;
        }

        if (hasEnded) EndReached?.Invoke(this, EventArgs.Empty);
        return (data ?? [], hasEnded);
    }

    public void RestartSound(int subsongIndex)
    {
        StopRendering();

        lock (_lock)
        {
            if (_agent is IModuleDuration moduleDuration)
                moduleDuration.SetSubSong(subsongIndex, out _);
            _agent.InitSound(subsongIndex, out _);
            _agent.HasEndReached = false;
            _mixer?.ClearVoices();
        }

        lock (_bufferLock)
        {
            _preBuffer.Clear();
            _streamEnded = false;
        }

        StartRendering();
    }

    public TimeSpan Seek(TimeSpan targetTime)
    {
        StopRendering();

        TimeSpan actualTime;
        lock (_lock)
        {
            if (_isBufferDirect)
            {
                _agent.CleanupSound();
                _agent.InitSound(_subsongIndex, out _);
                _agent.SetOutputFormat((uint)SampleRate, ChannelCount);
                _agent.HasEndReached = false;
                _pendingFastForward = targetTime;
                actualTime = targetTime;
            }
            else if (_durationInfo == null || _subsongIndex >= _durationInfo.Length)
            {
                actualTime = TimeSpan.Zero;
            }
            else
            {
                var snapshots = _durationInfo[_subsongIndex].PositionInfo;
                if (snapshots == null || snapshots.Length == 0)
                {
                    actualTime = TimeSpan.Zero;
                }
                else
                {
                    var nearest = snapshots[0];
                    foreach (var snapshot in snapshots)
                    {
                        if (snapshot.Time <= targetTime) nearest = snapshot;
                        else break;
                    }

                    if (_agent is IDuration durationAgent)
                        durationAgent.SetSongPosition(nearest);

                    if (_agent is ModulePlayerWithPositionDurationAgentBase &&
                        WorkingPositionField?.GetValue(_agent) is int[] posArr)
                        Array.Fill(posArr, -1);

                    _agent.HasEndReached = false;
                    _mixer?.ClearVoices();
                    actualTime = nearest.Time;
                }
            }
        }

        lock (_bufferLock)
        {
            _preBuffer.Clear();
            _streamEnded = false;
        }

        StartRendering();
        return actualTime;
    }

    private void RenderLoop()
    {
        if (_isBufferDirect && _pendingFastForward != TimeSpan.MinValue)
        {
            var target = _pendingFastForward;
            _pendingFastForward = TimeSpan.MinValue;
            var targetSamples = (long)(target.TotalSeconds * SampleRate);
            long rendered = 0;
            while (rendered < targetSamples && _renderRunning && !_isDisposed)
            {
                lock (_lock)
                {
                    if (!_renderRunning || _isDisposed) break;
                    _agent.Play();
                }
                var tick = _directChannels![0].GetLatestBuffer().Length;
                if (tick == 0) break;
                rendered += tick;
                if (_agent.HasEndReached) break;
            }
            if (_agent.HasEndReached) _agent.HasEndReached = false;
        }

        while (_renderRunning && !_isDisposed)
        {
            bool shouldRender;
            lock (_bufferLock)
            {
                shouldRender = _preBuffer.Count < MaxBufferedChunks && !_streamEnded;
            }

            if (!shouldRender)
            {
                Thread.Sleep(5);
                continue;
            }

            byte[] data;
            bool ended;
            lock (_lock)
            {
                if (_isDisposed || !_renderRunning) break;
                _agent.Play();
                ended = _agent.HasEndReached;
                if (ended) _agent.HasEndReached = false;
                data = _isBufferDirect ? FillFromDirectChannels() : FillFromNpMixer();
            }

            lock (_bufferLock)
            {
                _preBuffer.Enqueue(data);
                if (ended) _streamEnded = true;
            }

            if (ended) break;
        }
    }

    private byte[] FillFromDirectChannels()
    {
        if (ChannelCount == 1)
        {
            var mono = _directChannels![0].GetLatestBuffer();
            var bytes = new byte[mono.Length * sizeof(short)];
            MemoryMarshal.Cast<short, byte>(mono).CopyTo(bytes);
            return bytes;
        }

        var left = _directChannels![0].GetLatestBuffer();
        var right = _directChannels![1].GetLatestBuffer();
        var samples = Math.Min(left.Length, right.Length);

        if (samples == 0)
        {
            return [];
        }

        var output = new byte[samples * 2 * sizeof(short)];
        for (var i = 0; i < samples; i++)
        {
            var offset = i * 4;
            output[offset] = (byte)(left[i] & 0xFF);
            output[offset + 1] = (byte)((left[i] >> 8) & 0xFF);
            output[offset + 2] = (byte)(right[i] & 0xFF);
            output[offset + 3] = (byte)((right[i] >> 8) & 0xFF);
        }

        return output;
    }

    private byte[] FillFromNpMixer()
    {
        var tickSamples = (int)(SampleRate / Math.Max(_agent.PlayingFrequency, 1f));
        if (tickSamples <= 0 || tickSamples > _mixLeft!.Length)
        {
            tickSamples = tickSamples <= 0 ? 0 : _mixLeft!.Length;
        }

        if (tickSamples == 0)
        {
            return [];
        }

        var voiceInfo = _mixer!.GetMixerChannels();
        var click = _mixer.GetClickConstant();
        for (var i = 0; i < MaxChannels; i++)
        {
            _npChannels![i].ParseInfo(voiceInfo[i], click, true, false);
        }

        Array.Clear(_mixLeft!, 0, tickSamples);
        Array.Clear(_mixRight!, 0, tickSamples);

        _mixer.Mixing(_mixerInfo, _channelMap!, 0, tickSamples, SpeakerMap);

        for (var i = 0; i < MaxChannels; i++)
        {
            _npChannels![i].Active(_mixer.IsActive(i));
        }

        _mixer.ConvertMixedData(_mixLeft!, tickSamples);
        _mixer.ConvertMixedData(_mixRight!, tickSamples);

        var output = new byte[tickSamples * 2 * sizeof(short)];
        for (var i = 0; i < tickSamples; i++)
        {
            var l = (short)Math.Clamp(_mixLeft![i] >> 16, short.MinValue, short.MaxValue);
            var r = (short)Math.Clamp(_mixRight![i] >> 16, short.MinValue, short.MaxValue);
            var offset = i * 4;
            output[offset] = (byte)(l & 0xFF);
            output[offset + 1] = (byte)((l >> 8) & 0xFF);
            output[offset + 2] = (byte)(r & 0xFF);
            output[offset + 3] = (byte)((r >> 8) & 0xFF);
        }

        return output;
    }
}