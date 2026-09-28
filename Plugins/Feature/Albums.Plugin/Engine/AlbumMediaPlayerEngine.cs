// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.Core.TypedIds;
using Microsoft.Extensions.Logging;
using GstState = Gst.State;

namespace Albums.Plugin.Engine;

internal sealed class AlbumMediaPlayerEngine : PcmProviderEngineBase
{
    private readonly ILogger<AlbumMediaPlayerEngine> _logger;
    private readonly IMemoryMessageBus _messageBus;

    private readonly IPcmBusFormat _busFormat;

    // Whether this track already explained itself with a specific reason, so the generic "could not be
    // played" doesn't overwrite the more useful one. Reset per Load, which is the only place a provider
    // is created, so it can never describe the previous track.
    private bool _reasonAlreadyGiven;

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

        _reasonAlreadyGiven = false;

        if (!IsPlayableSource(track.FilePath))
        {
            // The library outlasted the file: moved, renamed, deleted, or on a drive that isn't mounted.
            // Nothing is opened, so no pipeline error follows to explain it — said here or not at all.
            _logger.LogWarning("Album engine: track source not found: '{FilePath}'", track.FilePath);
            _reasonAlreadyGiven = true;
            _messageBus.PublishSync(new PlaybackWarningEvent(PlaybackWarningKind.FileMissing, string.Empty));
            DisposeProvider(SetActiveProvider(null, track));
            UpdateState(PlayerState.NoMedia);
            return;
        }

        var trackId = track.Id;
        var provider = new AlbumPcmProvider(
            track.FilePath, track.Duration, _busFormat.Requested, _busFormat.AcceptsSourceFormat, _logger);
        provider.StateChanged += OnProviderStateChanged;
        provider.Error += OnProviderError;
        provider.MissingPlugin += OnProviderMissingPlugin;
        provider.SourceFormatResolved += source => PublishSourceFormat(trackId, source);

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
        album.MissingPlugin -= OnProviderMissingPlugin;
        album.Dispose();
    }

    // Tell the transport what this track actually is — 16-bit FLAC at 44.1 kHz, MP3 — which no downstream
    // stage can answer: the audio reaching the bus has already been converted to the bus's float, and in
    // fixed-rate mode resampled as well, so the file's own depth and rate survive nowhere else.
    //
    // The provider's own pipeline is what answers, on the GLib loop thread as it prerolls and tags arrive.
    // Nothing else opens the file: a Discoverer over a file this engine already has playing meant a second
    // decode chain built at the very moment the first one was, for a readout worth none of that.
    //
    // A report that arrives after the track has moved on describes the wrong track and is dropped.
    private void PublishSourceFormat(TrackId trackId, AudioSourceFormat source)
    {
        if (IsDisposed || ActiveTrack?.Id != trackId)
        {
            return;
        }

        _messageBus.Publish(new PlayingSourceFormatChangedEvent(trackId, source));
    }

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

        // Anything else that stops a file playing — truncated, corrupt, not the kind of file its name
        // claims. Said plainly rather than by quoting GStreamer, whose wording is about streams and
        // pipelines and would tell the user only about our plumbing.
        if (!_reasonAlreadyGiven)
        {
            _reasonAlreadyGiven = true;
            _messageBus.PublishSync(new PlaybackWarningEvent(PlaybackWarningKind.Failed, string.Empty));
        }

        UpdateState(PlayerState.NoMedia);
    }

    // A pipeline that errored is not a track that finished. Reporting a finish advanced to the next track
    // exactly as a real ending does, which skipped past the unplayable file without a word — and the
    // advance's own load then cleared the warning that had just said why. Stop on it instead: the reason
    // stays on screen and the user decides whether to skip.
    protected override void OnProviderEndReached()
    {
        if (Provider is AlbumPcmProvider { HasFailed: true })
        {
            return;
        }

        base.OnProviderEndReached();
    }

    // A format this build claims but this GStreamer cannot decode — a packaging problem, not a broken file,
    // and the one thing the user can act on. PublishSync to match the routing engine's own load-time publish
    // of this event, so the clear that a following track issues can never be overtaken by this set and leave
    // a warning standing over a track that plays.
    private void OnProviderMissingPlugin(string description)
    {
        _logger.LogError("Album engine: GStreamer has no plugin for this file — missing '{Missing}'", description);
        _reasonAlreadyGiven = true;
        _messageBus.PublishSync(new PlaybackWarningEvent(PlaybackWarningKind.MissingDecoder, description));
    }
}