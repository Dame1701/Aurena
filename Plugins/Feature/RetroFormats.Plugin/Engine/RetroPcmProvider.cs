// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.InteropServices;
using Aurena.Core;
using Microsoft.Extensions.Logging;
using Polycode.NostalgicPlayer.Kit.Bases;
using Polycode.NostalgicPlayer.Kit.Containers;
using Polycode.NostalgicPlayer.Kit.Containers.Flags;
using Polycode.NostalgicPlayer.Kit.Interfaces;
using Polycode.NostalgicPlayer.Kit.Streams;
using RetroFormats.Plugin.Engine.Mixer;
using RetroFormats.Plugin.Engine.Mixer.Containers;

namespace RetroFormats.Plugin.Engine;

internal sealed class RetroPcmProvider : IPcmSampleProvider, IRetroPcmSource, IDisposable
{
    private const int MaxChannels = IChannel.MaxNumberOfChannels;

    // One player tick of audio per rendered chunk — the finest granularity the agents step at, so the render
    // loop and its batch buffers are sized in whole ticks and a seek/stop discards at most one partial tick.
    private const int TicksPerChunk = 1;

    // Look-ahead cap: the render thread renders chunks ahead of the audio callback and parks once _preBuffer
    // holds this many (see the RenderLoop gate), so playback keeps flowing across scheduler jitter / a stalled
    // callback without underrunning. 80 ticks is the balance point — deep enough to ride out those stalls, but
    // bounded so buffered audio stays small and a seek/stop throws away little already-rendered emulator work
    // (_preBuffer is cleared on both).
    private const int MaxBufferedChunks = 80;

    // Minimum buffered audio the render thread must build before Load reports the tune ready to play, and
    // the ceiling on how long Load will wait for it. The sink clock starts pulling the instant playback
    // begins; without this lead a render thread not yet scheduled (CPU contended during the busy track-load
    // window) hands the bridge an empty buffer, heard as a stuttery/near-silent opening fraction of a
    // second. PrimePatience bounds the wait so a stalled or silent tune can never hang the load; the wait
    // runs only on the load/preroll path, never on the audio thread.
    private static readonly TimeSpan PrimeTarget = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan PrimePatience = TimeSpan.FromMilliseconds(400);

    private static readonly FieldInfo? WorkingPositionField = typeof(ModulePlayerWithPositionDurationAgentBase)
        .GetField("workingPositionSubSong", BindingFlags.NonPublic | BindingFlags.Instance);

    private static readonly ReadOnlyDictionary<SpeakerFlag, int> SpeakerMap =
        new(new Dictionary<SpeakerFlag, int>
        {
            {
                SpeakerFlag.FrontLeft, 0
            },
            {
                SpeakerFlag.FrontRight, 1
            }
        });

    private readonly IModulePlayerAgent _agent;
    private readonly Lock _bufferLock = new();
    private readonly int[][][]? _channelMap;
    private readonly short[]? _directBatchLeft;
    private readonly short[]? _directBatchRight;
    private readonly DirectPcmChannel[]? _directChannels;
    private readonly DurationInfo[]? _durationInfo;
    private readonly string _filePath;
    private readonly bool _isBufferDirect;

    private readonly Lock _lock = new();
    private readonly ILogger? _logger;
    private readonly MixerNormal? _mixer;
    private readonly MixerInfo _mixerInfo;
    private readonly int[]? _mixLeft;
    private readonly int[]? _mixRight;
    private readonly byte[]? _npBatchOutput;
    private readonly ChannelParser[]? _npChannels;
    private readonly Queue<byte[]> _preBuffer = new();
    private readonly ThreadPriority _renderPriority;
    private readonly int _subsongIndex;
    private long _bytesConsumed;
    // The agent's true emulation position in per-channel frames since the last InitSound. SID has no
    // random access, so a forward seek fast-forwards the delta from here and only a backward seek pays
    // for a reset-to-zero. Tracked on the direct path only (the mixer path seeks off its snapshot grid).
    private long _emulatorFrames;
    private bool _endReachedFired;
    private volatile bool _isDisposed;
    private volatile bool _isFastForwarding;
    private long _pendingFastForwardFrames;
    // Absolute target for a pending silent fast-forward (ISilentSeek agents only); TimeSpan.MinValue
    // when none is pending. Lets the render thread advance the emulator without synthesising audio.
    private TimeSpan _pendingSilentSeekTo = TimeSpan.MinValue;
    // Bumped on every StartRendering; each render thread captures its value and stops the instant the
    // field no longer matches. Guards against a StopRendering whose Join times out: the orphaned thread
    // can't resurrect itself when the next StartRendering re-raises _renderRunning — it sees a stale
    // epoch and exits, so two render threads can never drive the one agent at once.
    private volatile int _renderEpoch;
    private volatile bool _renderRunning;
    private Thread? _renderThread;
    private volatile bool _streamEnded;
    // A mixer-path seek can leave some NostalgicPlayer agents flagging end-of-stream on their first
    // tick after repositioning mid-song. Armed by a seek and consumed by the first post-seek end so
    // that one spurious end is swallowed rather than permanently terminating playback.
    private volatile bool _suppressOneEnd;

    /// <summary>
    ///     <paramref name="renderPriority" /> defaults to the priority playback needs: the synthesis thread has
    ///     to stay ahead of the audio callback, and falling behind is an audible dropout. An offline render has
    ///     no callback to underrun, and several run at once, so it passes <see cref="ThreadPriority.Normal" />
    ///     — a collection export at above-normal priority would preempt the UI thread on every core it uses.
    /// </summary>
    // Output-format defaults are the CD standard the rest of the pipeline expects: 44100 Hz, 2 channels (stereo),
    // and stereoSeparation as a 0–100 percent (100 = full separation, the mixer's widest stereo image).
    public RetroPcmProvider(IModulePlayerAgent agent, string filePath, int subsongIndex, int sampleRate = 44100,
        int channelCount = 2, int stereoSeparation = 100, PcmSampleFormat outputFormat = PcmSampleFormat.S16Le,
        ThreadPriority renderPriority = ThreadPriority.AboveNormal, ILogger? logger = null)
    {
        _agent = agent;
        _filePath = filePath;
        _logger = logger;
        _subsongIndex = subsongIndex;
        _renderPriority = renderPriority;
        SampleRate = sampleRate;
        ChannelCount = channelCount;
        Format = new PcmFormat(sampleRate, channelCount, outputFormat);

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
        _mixerInfo = new MixerInfo
        {
            InterpolationMode = InterpolationMode.None
        };

        var maxSamplesPerTick = sampleRate / 10 + 64;

        if (_isBufferDirect)
        {
            _directChannels = new DirectPcmChannel[MaxChannels];
            for (var i = 0; i < MaxChannels; i++)
            {
                _directChannels[i] = new DirectPcmChannel();
            }

            var directVirtual = new IChannel[MaxChannels];
            for (var i = 0; i < MaxChannels; i++)
            {
                directVirtual[i] = _directChannels[i];
            }

            _agent.VirtualChannels = directVirtual;

            _directBatchLeft = new short[TicksPerChunk * maxSamplesPerTick];
            _directBatchRight = new short[TicksPerChunk * maxSamplesPerTick];
        }
        else
        {
            _mixer = new MixerNormal();
            _mixer.Initialize(MaxChannels, 2);
            _mixer.SetOutputFormat(new OutputInfo(2, sampleRate, 4096, SpeakerFlag.FrontLeft | SpeakerFlag.FrontRight));
            _mixer.SetStereoSeparation(stereoSeparation);

            _npChannels = new ChannelParser[MaxChannels];
            for (var i = 0; i < MaxChannels; i++)
            {
                _npChannels[i] = new ChannelParser();
            }

            var npVirtual = new IChannel[MaxChannels];
            for (var i = 0; i < MaxChannels; i++)
            {
                npVirtual[i] = _npChannels[i];
            }

            _agent.VirtualChannels = npVirtual;

            _mixLeft = new int[maxSamplesPerTick];
            _mixRight = new int[maxSamplesPerTick];

            _channelMap = new int[MaxChannels][][];
            for (var i = 0; i < MaxChannels; i++)
            {
                _channelMap[i] = [_mixLeft, _mixRight];
            }

            _npBatchOutput = new byte[TicksPerChunk * maxSamplesPerTick * 2 * sizeof(short)];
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

        // BufferDirect players that advertise EnableChannels (HivelyTracker → AHX/THX/HVL) start with
        // every voice muted and only unmute inside ChangeMixerConfiguration. The full NostalgicPlayer
        // pushes that config through its mixer; here we drive the agent directly, so without this call
        // every Hively track renders pure silence. Also carries stereo separation to the direct path.
        var mixerConfig = new PlayerMixerInfo
        {
            StereoSeparator = stereoSeparation,
            InterpolationMode = InterpolationMode.None
        };
        Array.Fill(mixerConfig.ChannelsEnabled, true);
        _agent.ChangeMixerConfiguration(mixerConfig);

        _agent.HasEndReached = false;
    }
    public bool IsFastForwarding => _isFastForwarding;

    public TimeSpan Duration =>
        _durationInfo != null && _subsongIndex < _durationInfo.Length
            ? _durationInfo[_subsongIndex].TotalTime
            : TimeSpan.Zero;

    public event EventHandler? EndReached;

    // Widen the mixer's 16-bit output to the format this provider was asked for. Called once per rendered
    // chunk on the render thread, before the chunk is queued or counted, so the queue holds exactly what
    // FillBuffer hands out and there is only ever one byte-width in play downstream of it.
    private byte[] ToOutputFormat(byte[] rendered)
        => Format.SampleFormat switch
        {
            PcmSampleFormat.S16Le => rendered,
            PcmSampleFormat.F32Le => PcmConvert.S16LeToF32Le(rendered),
            _ => throw new NotSupportedException(
                $"The retro mixer renders 16-bit; it cannot be widened to {Format.SampleFormat}")
        };

    public (byte[] Data, bool HasEnded) FillBuffer()
    {
        if (_isDisposed)
        {
            return ([], true);
        }

        byte[]? data;
        bool hasEnded;
        bool shouldFireEnd;
        lock (_bufferLock)
        {
            _preBuffer.TryDequeue(out data);

            // Position is derived from bytes actually pulled for playback, so it tracks the audio
            // the engine consumes (and freezes when the engine stops pulling) rather than wall-clock.
            _bytesConsumed += data?.Length ?? 0;

            hasEnded = _streamEnded && _preBuffer.Count == 0;
            shouldFireEnd = hasEnded && !_endReachedFired;
            if (shouldFireEnd)
            {
                _endReachedFired = true;
            }
        }

        if (shouldFireEnd)
        {
            EndReached?.Invoke(this, EventArgs.Empty);
        }

        return (data ?? [], hasEnded);
    }

    public bool TryGetPosition(out TimeSpan position, out TimeSpan duration)
    {
        duration = Duration;

        long bytes;
        lock (_bufferLock)
        {
            bytes = _bytesConsumed;
        }

        position = PcmTiming.TimeForBytes(bytes, Format);
        if (duration > TimeSpan.Zero && position > duration)
        {
            position = duration;
        }

        return duration > TimeSpan.Zero;
    }

    public void Seek(TimeSpan targetTime)
    {
        StopRendering();

        // Suppress position reporting for the whole seek, not just once the render thread reaches
        // its fast-forward loop (see CanReportPosition). A position poll firing in that gap would
        // otherwise leak the pre-seek position, and on a quick reseek the UI snaps back to it. The
        // fast-forward clears this when it completes; seeks with no fast-forward clear it below.
        _isFastForwarding = true;

        TimeSpan actualTime;
        lock (_lock)
        {
            if (_isBufferDirect)
            {
                var targetFrames = PcmTiming.FramesBetween(TimeSpan.Zero, targetTime, SampleRate);

                if (targetFrames >= _emulatorFrames)
                {
                    // Seeking at or ahead of where the emulator already is: leave its state intact and
                    // only fast-forward the gap. This is the common case (scrubbing forward, resuming)
                    // and avoids re-emulating everything up to the click from the song start.
                    _agent.HasEndReached = false;
                    _pendingFastForwardFrames = targetFrames - _emulatorFrames;
                }
                else
                {
                    // Seeking behind the emulator. SID has no random access, so the only way back is to
                    // reset to the song start and fast-forward from zero.
                    _agent.CleanupSound();
                    _agent.InitSound(_subsongIndex, out _);

                    var directVirtual = new IChannel[MaxChannels];
                    for (var i = 0; i < MaxChannels; i++)
                    {
                        directVirtual[i] = _directChannels![i];
                    }

                    _agent.VirtualChannels = directVirtual;

                    _agent.SetOutputFormat((uint)SampleRate, ChannelCount);
                    _agent.HasEndReached = false;
                    _emulatorFrames = 0;
                    _pendingFastForwardFrames = targetFrames;
                }

                actualTime = targetTime;
                _isFastForwarding = _pendingFastForwardFrames > 0;

                // SID can advance the emulator silently, far cheaper than rendering-and-discarding the
                // skipped audio. Hand the render thread the absolute target; it supersedes the frame
                // budget above. Only meaningful while there's actually a gap to cover.
                if (_pendingFastForwardFrames > 0 && _agent is ISilentSeek)
                {
                    _pendingSilentSeekTo = targetTime;
                }
            }
            else if (_durationInfo == null || _subsongIndex >= _durationInfo.Length)
            {
                actualTime = TimeSpan.Zero;
                _isFastForwarding = false;
            }
            else
            {
                var snapshots = _durationInfo[_subsongIndex].PositionInfo;
                if (snapshots == null || snapshots.Length == 0)
                {
                    actualTime = TimeSpan.Zero;
                    _isFastForwarding = false;
                }
                else
                {
                    var nearest = snapshots[0];
                    foreach (var snapshot in snapshots)
                    {
                        if (snapshot.Time <= targetTime)
                        {
                            nearest = snapshot;
                        }
                        else
                        {
                            break;
                        }
                    }

                    if (_agent is IDuration durationAgent)
                    {
                        durationAgent.SetSongPosition(nearest);
                    }

                    if (_agent is ModulePlayerWithPositionDurationAgentBase &&
                        WorkingPositionField?.GetValue(_agent) is int[] posArr)
                    {
                        Array.Fill(posArr, -1);
                    }

                    _agent.HasEndReached = false;
                    _mixer?.ClearVoices();

                    // The position grid is coarse, so land on the snapshot at-or-before the click
                    // then render-and-discard the remainder up to the exact target (see RenderLoop)
                    // — the seek ends up sample-accurate rather than on the grid.
                    _pendingFastForwardFrames = PcmTiming.FramesBetween(nearest.Time, targetTime, SampleRate);
                    actualTime = targetTime;

                    // Landed exactly on the grid — no fast-forward to run, so stop suppressing reports.
                    _isFastForwarding = _pendingFastForwardFrames > 0;
                }
            }
        }

        lock (_bufferLock)
        {
            _preBuffer.Clear();
            _streamEnded = false;
            _endReachedFired = false;
            _suppressOneEnd = true;
            _bytesConsumed = PcmTiming.BytesForTime(actualTime, Format);
        }

        StartRendering();
    }

    public int SampleRate { get; }
    public int ChannelCount { get; }

    // The shape of the bytes FillBuffer hands out, and the single ruler every byte count in this class is
    // measured against — the queue, the consumed counter and the primed-buffer check all use it. The mixer
    // renders 16-bit whatever this says; conversion happens once on the render thread (see RenderLoop) so
    // nothing downstream of the queue has to know two widths.
    public PcmFormat Format { get; }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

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
        int epoch;
        lock (_lock)
        {
            if (_renderRunning || _isDisposed)
            {
                return;
            }

            _renderRunning = true;
            epoch = ++_renderEpoch;
        }

        _renderThread = new Thread(RenderLoop)
        {
            IsBackground = true,
            Priority = _renderPriority,
            Name = "RetroAudioRender"
        };
        _renderThread.Start(epoch);
    }

    public void StopRendering()
    {
        _renderRunning = false;
        _renderThread?.Join(TimeSpan.FromMilliseconds(500));
        _renderThread = null;
    }

    // Block the caller — the load/preroll path, never the audio thread — until the render thread has built
    // PrimeTarget of lead, the tune ends, or PrimePatience elapses, so the sink clock never starts against
    // an empty buffer (the stuttery-first-second glitch). Reuses the already-running render thread; it just
    // watches that thread's progress, sleeping so the render thread gets the CPU it is waiting on.
    public void WaitUntilPrimed()
    {
        var deadline = Environment.TickCount64 + (long)PrimePatience.TotalMilliseconds;
        while (!_isDisposed && Environment.TickCount64 < deadline)
        {
            long bufferedBytes = 0;
            bool ended;
            lock (_bufferLock)
            {
                ended = _streamEnded;
                foreach (var chunk in _preBuffer)
                {
                    bufferedBytes += chunk.Length;
                }
            }

            if (IsPrimed(PcmTiming.TimeForBytes(bufferedBytes, Format), ended, PrimeTarget))
            {
                return;
            }

            Thread.Sleep(2);
        }
    }

    // The prime threshold decision, pulled out pure so it is unit-testable without a synthesiser or real
    // time: end-of-stream primes regardless of how little was buffered (an ultra-short/silent tune must not
    // stall the load), otherwise the buffered lead must have reached the target (inclusive).
    internal static bool IsPrimed(TimeSpan buffered, bool ended, TimeSpan target)
        => ended || buffered >= target;

    public void RestartSound(int subsongIndex)
    {
        StopRendering();

        lock (_lock)
        {
            if (_agent is IModuleDuration moduleDuration)
            {
                moduleDuration.SetSubSong(subsongIndex, out _);
            }

            _agent.InitSound(subsongIndex, out _);
            _agent.HasEndReached = false;
            _mixer?.ClearVoices();
            _emulatorFrames = 0;
        }

        lock (_bufferLock)
        {
            _preBuffer.Clear();
            _streamEnded = false;
            _endReachedFired = false;
            _bytesConsumed = 0;
        }

        StartRendering();
    }

    // True while this render thread is still the current generation, playback is live and the provider
    // is not disposed. A thread whose epoch has been superseded stops even if _renderRunning is set
    // again by a later StartRendering.
    private bool RenderActive(int epoch)
        => _renderRunning && !_isDisposed && _renderEpoch == epoch;

    private void RenderLoop(object? state)
    {
        var epoch = (int)state!;

        try
        {
            RenderLoopCore(epoch);
        }
        catch (Exception ex)
        {
            // A synthesiser fault — e.g. an emulator buffer overrun on a malformed or edge-case tune — must
            // not escape this background thread: an unhandled throw here fail-fasts the whole app (the
            // 2026-08-07 Ninja.sid crash). Log the offending file, end the stream cleanly so the consumer
            // stops pulling, and let the rest of a scan (or the next track) carry on rather than crash.
            _logger?.LogError(ex,
                "Retro render thread faulted for '{Path}' (subsong {Subsong}); skipping file",
                _filePath, _subsongIndex);

            lock (_bufferLock)
            {
                _streamEnded = true;
            }
        }
    }

    private void RenderLoopCore(int epoch)
    {
        if (_pendingSilentSeekTo != TimeSpan.MinValue && _agent is ISilentSeek silentSeek)
        {
            // Cheapest fast-forward: let the agent advance its emulation to the target without
            // synthesising audio at all (SID). Supersedes the render-and-discard budget below.
            var target = _pendingSilentSeekTo;
            _pendingSilentSeekTo = TimeSpan.MinValue;
            _pendingFastForwardFrames = 0;

            lock (_lock)
            {
                if (RenderActive(epoch))
                {
                    silentSeek.SeekSilent(target);
                }
            }

            _emulatorFrames = PcmTiming.FramesBetween(TimeSpan.Zero, target, SampleRate);
            _isFastForwarding = false;
        }
        else if (_pendingFastForwardFrames > 0)
        {
            // Render-and-discard from where the emulator sits up to the exact click. The direct (SID)
            // path lands there by fast-forwarding the gap from the current position; the mixer path
            // lands on its coarse snapshot grid first and discards the remainder. Position is held
            // steady (IsFastForwarding) while this runs.
            var budget = _pendingFastForwardFrames;
            _pendingFastForwardFrames = 0;

            long rendered = 0;
            while (rendered < budget && RenderActive(epoch))
            {
                byte[] data;
                bool ended;
                lock (_lock)
                {
                    if (!RenderActive(epoch))
                    {
                        break;
                    }

                    (data, ended) = _isBufferDirect ? FillDirectBatched() : FillNpMixerBatched();
                }

                if (data.Length == 0)
                {
                    break;
                }

                rendered += data.Length / (ChannelCount * sizeof(short));
                if (ended)
                {
                    break;
                }
            }

            _isFastForwarding = false;
        }

        while (RenderActive(epoch))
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
                if (!RenderActive(epoch))
                {
                    break;
                }

                (data, ended) = _isBufferDirect ? FillDirectBatched() : FillNpMixerBatched();
                data = ToOutputFormat(data);
            }

            // Swallow a single end-of-stream that lands before any healthy audio has flowed since a
            // seek: that's the spurious post-reposition end. Disarm on the first real chunk so the
            // track's genuine end (which arrives only after playback has resumed) still terminates it.
            if (ended && _suppressOneEnd)
            {
                _suppressOneEnd = false;
                if (data.Length > 0)
                {
                    lock (_bufferLock)
                    {
                        _preBuffer.Enqueue(data);
                    }
                }

                continue;
            }

            lock (_bufferLock)
            {
                if (data.Length > 0)
                {
                    _preBuffer.Enqueue(data);
                    _suppressOneEnd = false;
                }

                if (ended)
                {
                    _streamEnded = true;
                }
            }

            if (ended)
            {
                break;
            }
        }
    }

    private (byte[] data, bool ended) FillDirectBatched()
    {
        var totalSamples = 0;
        var ended = false;

        for (var t = 0; t < TicksPerChunk; t++)
        {
            _agent.Play();

            var left = _directChannels![0].GetLatestBuffer();

            if (ChannelCount == 1)
            {
                if (left.Length == 0)
                {
                    break;
                }

                left.CopyTo(_directBatchLeft.AsSpan(totalSamples));
                totalSamples += left.Length;
            }
            else
            {
                var right = _directChannels![1].GetLatestBuffer();
                var samples = Math.Min(left.Length, right.Length);
                if (samples == 0)
                {
                    break;
                }

                left.CopyTo(_directBatchLeft.AsSpan(totalSamples));
                right.CopyTo(_directBatchRight!.AsSpan(totalSamples));
                totalSamples += samples;
            }

            if (_agent.HasEndReached)
            {
                _agent.HasEndReached = false;
                ended = true;
                break;
            }
        }

        if (totalSamples == 0)
        {
            return ([], false);
        }

        // totalSamples is per-channel frames; track the emulator's true position so a later seek can
        // fast-forward only the gap rather than re-emulate from the song start.
        _emulatorFrames += totalSamples;

        if (ChannelCount == 1)
        {
            var bytes = new byte[totalSamples * sizeof(short)];
            MemoryMarshal.Cast<short, byte>(_directBatchLeft.AsSpan(0, totalSamples)).CopyTo(bytes);
            return (bytes, ended);
        }

        var output = new byte[totalSamples * 2 * sizeof(short)];
        for (var i = 0; i < totalSamples; i++)
        {
            var offset = i * 4;
            output[offset] = (byte)(_directBatchLeft![i] & 0xFF);
            output[offset + 1] = (byte)(_directBatchLeft![i] >> 8 & 0xFF);
            output[offset + 2] = (byte)(_directBatchRight![i] & 0xFF);
            output[offset + 3] = (byte)(_directBatchRight![i] >> 8 & 0xFF);
        }

        return (output, ended);
    }

    private (byte[] data, bool ended) FillNpMixerBatched()
    {
        var outputOffset = 0;
        var ended = false;

        for (var t = 0; t < TicksPerChunk; t++)
        {
            _agent.Play();

            var tickSamples = (int)(SampleRate / Math.Max(_agent.PlayingFrequency, 1f));
            if (tickSamples <= 0 || tickSamples > _mixLeft!.Length)
            {
                tickSamples = tickSamples <= 0 ? 0 : _mixLeft!.Length;
            }

            if (tickSamples == 0)
            {
                break;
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

            for (var i = 0; i < tickSamples; i++)
            {
                var l = (short)Math.Clamp(_mixLeft![i] >> 16, short.MinValue, short.MaxValue);
                var r = (short)Math.Clamp(_mixRight![i] >> 16, short.MinValue, short.MaxValue);
                var offset = outputOffset + i * 4;
                _npBatchOutput![offset] = (byte)(l & 0xFF);
                _npBatchOutput![offset + 1] = (byte)(l >> 8 & 0xFF);
                _npBatchOutput![offset + 2] = (byte)(r & 0xFF);
                _npBatchOutput![offset + 3] = (byte)(r >> 8 & 0xFF);
            }

            outputOffset += tickSamples * 4;

            if (_agent.HasEndReached)
            {
                _agent.HasEndReached = false;
                ended = true;
                break;
            }
        }

        if (outputOffset == 0)
        {
            return ([], false);
        }

        var result = new byte[outputOffset];
        _npBatchOutput.AsSpan(0, outputOffset).CopyTo(result);
        return (result, ended);
    }
}