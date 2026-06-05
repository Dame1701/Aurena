// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using GLib;
using Gst;
using Gst.App;
using Array = System.Array;
using EventArgs = System.EventArgs;
using EventHandler = System.EventHandler;
using GstState = Gst.State;
using GstConstants = Gst.Constants;
using SeekType = Gst.SeekType;
using Uri = System.Uri;

namespace Album.Plugin.Engine;

internal sealed class AlbumPcmProvider : IPcmSampleProvider, IDisposable
{
    private readonly AppSink _appsink;
    private readonly Bus _bus;
    private readonly Lock _lock = new();
    private readonly Element _playbin;
    private readonly Queue<byte[]> _samples = new();
    private volatile bool _hasEnded;
    private bool _isDisposed;

    public AlbumPcmProvider(string filePath)
    {
        _playbin = ElementFactory.Make("playbin", null)
                   ?? throw new InvalidOperationException("Failed to create GStreamer playbin element");

        _playbin["uri"] = new Uri(Path.GetFullPath(filePath)).AbsoluteUri;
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

        _appsink.NewSample -= OnNewSample;
        _appsink.Eos -= OnAppsinkEos;

        _bus.Message -= OnBusMessage;
        _bus.RemoveSignalWatch();

        _playbin.SetState(GstState.Null);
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

    public void Seek(float positionPercent, TimeSpan duration)
    {
        lock (_lock)
        {
            _samples.Clear();
        }

        var nanoseconds = (long)(duration.TotalSeconds * positionPercent / 100.0 * GstConstants.SECOND);
        _playbin.Seek(
            1.0,
            Format.Time,
            SeekFlags.Flush | SeekFlags.Accurate,
            SeekType.Set, nanoseconds,
            SeekType.None, -1);
    }

    public bool QueryPosition(out TimeSpan position)
    {
        if (_playbin.QueryPosition(Format.Time, out var ns))
        {
            position = TimeSpan.FromTicks(ns / 100);
            return true;
        }

        position = TimeSpan.Zero;
        return false;
    }

    public bool QueryDuration(out TimeSpan duration)
    {
        if (_playbin.QueryDuration(Format.Time, out var ns))
        {
            duration = TimeSpan.FromTicks(ns / 100);
            return true;
        }

        duration = TimeSpan.Zero;
        return false;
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

    private void OnBusMessage(object? sender, MessageArgs e)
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
}