// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using GLib;
using Gst;
using Gst.App;
using Microsoft.Extensions.Logging;
using Array = System.Array;
using EventArgs = System.EventArgs;
using EventHandler = System.EventHandler;
using GstState = Gst.State;
using GstConstants = Gst.Constants;
using SeekType = Gst.SeekType;
using Uri = System.Uri;

namespace Albums.Plugin.Engine;

internal sealed class AlbumPcmProvider : IPcmSampleProvider, IDisposable
{
    private const double SeekEndGuardSeconds = 0.5;

    private readonly AppSink _appsink;
    private readonly Bus _bus;
    private readonly TimeSpan _estimatedDuration;
    private readonly Lock _lock = new();
    private readonly ILogger _logger;
    private readonly Element _playbin;
    private readonly Queue<byte[]> _samples = new();
    private TimeSpan _effectiveDuration;
    private volatile bool _hasEnded;
    private bool _isDisposed;

    // estimatedDuration is the scan-time estimate from track metadata — used as the timeline
    // ruler only until the decoder prerolls and reports a real, queryable duration.
    public AlbumPcmProvider(string filePath, TimeSpan estimatedDuration, ILogger logger)
    {
        _estimatedDuration = estimatedDuration;
        _logger = logger;

        _playbin = ElementFactory.Make("playbin", null)
                   ?? throw new InvalidOperationException("Failed to create GStreamer playbin element");

        _playbin["uri"] = Uri.TryCreate(filePath, UriKind.Absolute, out var sourceUri)
                          && sourceUri.Scheme is "http" or "https" or "file"
            ? sourceUri.AbsoluteUri
            : new Uri(Path.GetFullPath(filePath)).AbsoluteUri;
        _playbin["flags"] = 2;

        _appsink = new AppSink("audio-sink");
        _appsink.Caps = Caps.FromString("audio/x-raw,format=S16LE,rate=44100,channels=2,layout=interleaved");
        _appsink.EmitSignals = true;
        _appsink.MaxBuffers = 16;
        _appsink.Drop = false;
        _appsink.Sync = true;

        _playbin["audio-sink"] = _appsink;

        _appsink.NewSample += OnNewSample;
        _appsink.Eos += OnAppsinkEos;

        _bus = _playbin.Bus ?? throw new InvalidOperationException("Failed to get playbin bus");
        _bus.AddSignalWatch();
        _bus.Message += OnBusMessage;
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        // SetState(Null) blocks until the streaming thread has stopped, so it must come
        // first: detaching handlers or freeing the pipeline while a NewSample/bus callback
        // is still in flight is a native use-after-free when a track is switched mid-buffer.
        _playbin.SetState(GstState.Null);

        _appsink.NewSample -= OnNewSample;
        _appsink.Eos -= OnAppsinkEos;
        _bus.Message -= OnBusMessage;
        _bus.RemoveSignalWatch();

        _playbin.Dispose();
    }

    public event EventHandler? EndReached;

    public (byte[] Data, bool HasEnded) FillBuffer()
    {
        byte[]? data;
        bool hasEnded;
        lock (_lock)
        {
            _samples.TryDequeue(out data);
            hasEnded = _hasEnded && _samples.Count == 0;
        }

        if (hasEnded)
        {
            EndReached?.Invoke(this, EventArgs.Empty);
        }

        return (data ?? [], hasEnded);
    }

    public bool TryGetPosition(out TimeSpan position, out TimeSpan duration)
    {
        duration = ResolveEffectiveDuration();
        if (duration <= TimeSpan.Zero || !_playbin.QueryPosition(Format.Time, out var ns))
        {
            position = TimeSpan.Zero;
            return false;
        }

        position = TimeSpan.FromTicks(ns / 100);
        return true;
    }

    public void Seek(TimeSpan target)
    {
        lock (_lock)
        {
            _samples.Clear();
        }

        // Stop a hair shy of the end so a 100% seek can't land on end-of-stream and fire a
        // spurious EOS.
        var duration = ResolveEffectiveDuration();
        var targetSeconds = Math.Min(Math.Max(target.TotalSeconds, 0.0),
            Math.Max(duration.TotalSeconds - SeekEndGuardSeconds, 0.0));
        var nanoseconds = (long)(targetSeconds * GstConstants.SECOND);

        _playbin.Seek(
            1.0,
            Format.Time,
            SeekFlags.Flush | SeekFlags.Accurate,
            SeekType.Set, nanoseconds,
            SeekType.None, -1);
    }

    public event Action<GstState>? StateChanged;
    public event Action<string, string>? Error;

    public void Play()
    {
        _playbin.SetState(GstState.Playing);
    }

    public void Pause()
    {
        _playbin.SetState(GstState.Paused);
    }

    // The decoder-queried duration is the single source of truth for the timeline once the
    // stream has prerolled; cache it and fall back to the scan estimate until then.
    private TimeSpan ResolveEffectiveDuration()
    {
        lock (_lock)
        {
            if (_effectiveDuration > TimeSpan.Zero)
            {
                return _effectiveDuration;
            }
        }

        if (_playbin.QueryDuration(Format.Time, out var ns) && ns > 0)
        {
            lock (_lock)
            {
                _effectiveDuration = TimeSpan.FromTicks(ns / 100);
                return _effectiveDuration;
            }
        }

        return _estimatedDuration;
    }

    private void OnNewSample(object? sender, SignalArgs e)
    {
        using var sample = _appsink.TryPullSample(0);
        if (sample == null)
        {
            return;
        }

        var buffer = sample.Buffer;
        if (buffer == null)
        {
            return;
        }

        if (!buffer.Map(out var mapInfo, MapFlags.Read))
        {
            return;
        }

        try
        {
            if (mapInfo.Data.Length == 0)
            {
                return;
            }

            var data = new byte[mapInfo.Data.Length];
            Array.Copy(mapInfo.Data, data, data.Length);
            lock (_lock)
            {
                _samples.Enqueue(data);
            }
        }
        finally
        {
            buffer.Unmap(mapInfo);
        }
    }

    private void OnAppsinkEos(object? sender, EventArgs e)
    {
        lock (_lock)
        {
            _hasEnded = true;
        }
    }

    // Runs on the GLib loop thread as a native→managed signal callback. It must NEVER throw: an
    // exception unwinding into the native GLib frame can tear down the shared MainLoop, silently
    // killing all bus dispatch (including the output pipeline's spectrum/VU messages) for the rest
    // of the session while audio keeps flowing.
    private void OnBusMessage(object? sender, MessageArgs e)
    {
        try
        {
            switch (e.Message.Type)
            {
                case MessageType.StateChanged:
                    if (e.Message.Src == _playbin)
                    {
                        e.Message.ParseStateChanged(out _, out var newState, out _);
                        if (newState != GstState.Ready)
                        {
                            StateChanged?.Invoke(newState);
                        }
                    }

                    break;

                case MessageType.Error:
                    e.Message.ParseError(out var err, out var debug);
                    lock (_lock)
                    {
                        _hasEnded = true;
                    }

                    Error?.Invoke(err?.Message ?? "Unknown error", debug ?? string.Empty);
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Album PCM provider: bus message handler threw ({Type}) — swallowed to keep the GLib loop alive",
                e.Message.Type);
        }
    }
}