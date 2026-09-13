// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Microsoft.Extensions.Logging;
using GstState = Gst.State;
using Task = System.Threading.Tasks.Task;

namespace Albums.Plugin.Engine;

internal sealed class AlbumMediaPlayerEngine : PcmProviderEngineBase
{
    private readonly ILogger<AlbumMediaPlayerEngine> _logger;
    private readonly IMemoryMessageBus _messageBus;

    private readonly IPcmBusFormat _busFormat;

    public AlbumMediaPlayerEngine(
        IAudioRuntime runtime,
        IPcmBusFormat busFormat,
        IMemoryMessageBus messageBus,
        ILogger<AlbumMediaPlayerEngine> logger)
    {
        // Depend on IAudioRuntime only to force GStreamer init ordering before playback.
        _ = runtime;
        _busFormat = busFormat;
        _messageBus = messageBus;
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

        var provider = new AlbumPcmProvider(track.FilePath, track.Duration, _busFormat.Requested, _logger);
        provider.StateChanged += OnProviderStateChanged;
        provider.Error += OnProviderError;

        DisposeProvider(SetActiveProvider(provider, track));
        UpdateState(PlayerState.Paused);

        ReportSourceFormat(track);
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

    // Tell the transport what this track actually is — 16-bit FLAC at 44.1 kHz, 320 kbps MP3 — which no
    // downstream stage can answer: the decoded audio reaching the bus has already been converted to the
    // bus's float, and in fixed-rate mode resampled as well, so the file's own depth and rate only exist
    // here. Probing opens and prerolls the file, so it runs off the load path; a track change while it is
    // in flight makes the answer stale and it is dropped rather than published for the wrong track.
    private void ReportSourceFormat(ITrack track)
    {
        var trackId = track.Id;
        var filePath = track.FilePath;

        _ = Task.Run(() =>
        {
            try
            {
                var probed = AudioFileProbe.Probe(filePath);
                if (IsDisposed || ActiveTrack?.Id != trackId)
                {
                    return;
                }

                _messageBus.Publish(new PlayingSourceFormatChangedEvent(trackId, ToSourceFormat(probed)));
            }
            catch (Exception ex)
            {
                // A readout is not worth a crash on the thread pool — the transport simply shows no source.
                _logger.LogDebug(ex, "Album engine: could not probe '{FilePath}' for its source format", filePath);
            }
        });
    }

    // A failed probe reports null (an honest "could not tell") rather than a zeroed format. Bitrate is
    // deliberately dropped: it is the file's average, not a property of the stream reaching the bus.
    private static AudioSourceFormat? ToSourceFormat(TrackFileInfo? info)
        => info is null ? null : new AudioSourceFormat(info.Codec, info.SampleRateHz, info.BitDepth, info.Channels);

    // Local tracks must exist on disk; streamed tracks (e.g. podcast enclosures) carry an
    // http(s) URL that playbin opens directly, so don't gate those on File.Exists.
    private static bool IsPlayableSource(string filePath)
        => Uri.TryCreate(filePath, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
           || File.Exists(filePath);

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