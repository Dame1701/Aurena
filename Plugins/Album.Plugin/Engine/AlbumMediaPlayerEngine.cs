// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.Services;
using Microsoft.Extensions.Logging;
using GstState = Gst.State;

namespace Album.Plugin.Engine;

internal sealed class AlbumMediaPlayerEngine : PcmProviderEngineBase
{
    private readonly ILogger<AlbumMediaPlayerEngine> _logger;

    public AlbumMediaPlayerEngine(
        IAudioRuntime runtime,
        ILogger<AlbumMediaPlayerEngine> logger)
    {
        // Depend on IAudioRuntime only to force GStreamer init ordering before playback.
        _ = runtime;
        _logger = logger;
    }

    // GStreamer reports a stale position during the post-seek flush, so hold reports briefly.
    protected override int SeekSettleMs => 500;

    public override void Load(ITrack track)
    {
        if (IsDisposed)
        {
            return;
        }

        if (!IsPlayableSource(track.FilePath))
        {
            _logger.LogWarning("Album engine: track source not found: '{FilePath}'", track.FilePath);
            DisposeProvider(SetActiveProvider(null, track));
            UpdateState(PlayerState.NoMedia);
            return;
        }

        var provider = new AlbumPcmProvider(track.FilePath, track.Duration);
        provider.StateChanged += OnProviderStateChanged;
        provider.Error += OnProviderError;

        DisposeProvider(SetActiveProvider(provider, track));
        UpdateState(PlayerState.Paused);
    }

    public override void Play()
    {
        if (IsDisposed)
        {
            return;
        }

        (Provider as AlbumPcmProvider)?.Play();
        UpdateState(PlayerState.Playing);
    }

    public override void Pause()
    {
        if (IsDisposed)
        {
            return;
        }

        (Provider as AlbumPcmProvider)?.Pause();
        UpdateState(PlayerState.Paused);
    }

    public override void Stop()
    {
        if (IsDisposed)
        {
            return;
        }

        DisposeProvider(SetActiveProvider(null, null));
        UpdateState(PlayerState.NoMedia);
    }

    protected override void DisposeProvider(IPcmSampleProvider? provider)
    {
        if (provider is not AlbumPcmProvider album)
        {
            return;
        }

        album.StateChanged -= OnProviderStateChanged;
        album.Error -= OnProviderError;
        album.Dispose();
    }

    // Local tracks must exist on disk; streamed tracks (e.g. podcast enclosures) carry an
    // http(s) URL that playbin opens directly, so don't gate those on File.Exists.
    private static bool IsPlayableSource(string filePath)
    {
        return (System.Uri.TryCreate(filePath, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
               || File.Exists(filePath);
    }

    private void OnProviderStateChanged(GstState newState)
    {
        var mapped = newState switch
        {
            GstState.Playing => PlayerState.Playing,
            GstState.Paused => PlayerState.Paused,
            _ => PlayerState.NoMedia
        };

        UpdateState(mapped);
    }

    private void OnProviderError(string message, string debug)
    {
        _logger.LogError("Album engine: pipeline error: {Error} | Debug: {Debug}", message, debug);
        UpdateState(PlayerState.NoMedia);
    }
}
