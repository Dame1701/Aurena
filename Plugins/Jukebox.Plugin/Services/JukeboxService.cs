// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Enums;
using Audora.Core.Events;
using Audora.Core.Jukebox;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Jukebox.Plugin.Configuration;
using Jukebox.Plugin.Data;
using Microsoft.Extensions.DependencyInjection;

namespace Jukebox.Plugin.Services;

public sealed class JukeboxService : IJukeboxService
{
    private const int MaxTracksPerUser = 3;
    private const int UpNextWindow = 5;
    private readonly IAudioPlayService _audioService;
    private readonly Dictionary<string, DateTime> _cooldowns = new();
    private readonly object _lock = new();

    private readonly IMemoryMessageBus _messageBus;

    private readonly List<JukeboxEntry> _queue = new();
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly JukeboxSettings _settings;

    private readonly IEnumerable<ITrackStore> _trackStores;

    // Set before publishing MediaEngineTrackChangedEvent so we can ignore our own events
    private (Guid CollectionId, int TrackIndex)? _expectedPlay;
    private bool _isActive;

    private JukeboxEntry? _nowPlaying;

    // Position (0–1) saved when switching to Player mode, so TakeOver() can resume mid-track.
    private float _savedPosition = float.NaN;
    // When the reload path is taken in TakeOver(), this carries the position to seek to
    // once AudioPlayService fires TrackChangedEvent (i.e. after the track is loaded).
    private float _seekAfterLoad = float.NaN;

    public JukeboxService(
        IMemoryMessageBus messageBus,
        IAudioPlayService audioService,
        IEnumerable<ITrackStore> trackStores,
        IServiceScopeFactory scopeFactory,
        JukeboxSettings settings)
    {
        _messageBus = messageBus;
        _audioService = audioService;
        _trackStores = trackStores;
        _scopeFactory = scopeFactory;
        _settings = settings;

        _ = messageBus.SubscribeAsync<MediaEngineTrackPlaybackFinishedEvent>(OnTrackFinishedAsync);
        _ = messageBus.SubscribeAsync<MediaEngineTrackChangedEvent>(OnTrackChangedAsync);
        _ = messageBus.Subscribe<TrackChangedEvent>(OnTrackChanged);
        _ = messageBus.SubscribeAsync<JukeboxSettingsChangedEvent>(OnSettingsChangedAsync);
        _ = messageBus.SubscribeAsync<AppModeChangedEvent>(OnAppModeChangedAsync);
        _ = InitDbAsync();
    }

    public bool IsActive
    {
        get
        {
            lock (_lock)
            {
                return _isActive;
            }
        }
    }

    public JukeboxEntry? NowPlaying
    {
        get
        {
            lock (_lock)
            {
                return _nowPlaying;
            }
        }
    }

    public IReadOnlyList<JukeboxEntry> Queue
    {
        get
        {
            lock (_lock)
            {
                return _queue.ToList();
            }
        }
    }

    public Task<AddTrackResult> AddTrackAsync(
        string userId, string username,
        Guid collectionId, int trackIndex,
        string trackTitle, string? artist, string? collectionName, double? durationSeconds)
    {
        JukeboxEntry? addedEntry;
        int? cooldownSeconds = null;
        lock (_lock)
        {
            var userCount = _queue.Count(e => e.UserId == userId);
            if (userCount >= MaxTracksPerUser)
            {
                return Task.FromResult(new AddTrackResult(
                    false,
                    $"You've got {MaxTracksPerUser} tracks in the queue — more room opens once one plays",
                    null));
            }

            if (_settings.CooldownEnabled && _cooldowns.TryGetValue(userId, out var lastAdd))
            {
                var cooldown = TimeSpan.FromSeconds(_settings.CooldownDurationSeconds);
                var elapsed = DateTime.UtcNow - lastAdd;
                if (elapsed < cooldown)
                {
                    var remaining = (int)Math.Ceiling((cooldown - elapsed).TotalSeconds);
                    return Task.FromResult(new AddTrackResult(
                        false,
                        $"Next track unlocks in {remaining}s",
                        null,
                        remaining));
                }
            }

            var pos = FindInsertionIndex(userId);
            addedEntry = new JukeboxEntry(
                Guid.NewGuid(), userId, username,
                collectionId, trackIndex,
                trackTitle, artist, collectionName, durationSeconds,
                DateTime.UtcNow);

            _queue.Insert(pos, addedEntry);
            _cooldowns[userId] = DateTime.UtcNow;

            cooldownSeconds = _settings.CooldownEnabled ? _settings.CooldownDurationSeconds : null;

            if (!_isActive)
            {
                _isActive = true;
                if (_nowPlaying is null && _audioService.State != PlayerState.Playing)
                {
                    AdvanceInternal();
                    return Task.FromResult(new AddTrackResult(true, null, addedEntry, cooldownSeconds));
                }
            }
        }

        PublishState();
        return Task.FromResult(new AddTrackResult(true, null, addedEntry, cooldownSeconds));
    }

    public bool RemoveEntry(Guid entryId, string userId)
    {
        lock (_lock)
        {
            var entry = _queue.FirstOrDefault(e => e.EntryId == entryId && e.UserId == userId);
            if (entry is null)
            {
                return false;
            }

            _queue.Remove(entry);
            // Entry was still queued (not playing) — cancelling it resets the cooldown
            _cooldowns.Remove(userId);
        }

        PublishState();
        return true;
    }

    public JukeboxUserStatus GetUserStatus(string userId)
    {
        lock (_lock)
        {
            var count = _queue.Count(e => e.UserId == userId);

            var inCooldown = false;
            int? cooldownRemaining = null;
            if (_settings.CooldownEnabled && _cooldowns.TryGetValue(userId, out var lastAdd))
            {
                var cooldown = TimeSpan.FromSeconds(_settings.CooldownDurationSeconds);
                var elapsed = DateTime.UtcNow - lastAdd;
                if (elapsed < cooldown)
                {
                    inCooldown = true;
                    cooldownRemaining = (int)Math.Ceiling((cooldown - elapsed).TotalSeconds);
                }
            }

            int? nextPos = null;
            var idx = _queue.FindIndex(e => e.UserId == userId);
            if (idx >= 0)
            {
                nextPos = idx + 1;
            }

            return new JukeboxUserStatus(count, inCooldown, cooldownRemaining, nextPos);
        }
    }

    public JukeboxState GetState()
    {
        lock (_lock)
        {
            return new JukeboxState(_isActive, _nowPlaying, _queue.ToArray());
        }
    }

    public void Activate()
    {
        lock (_lock)
        {
            _isActive = true;
        }

        PublishState();
    }

    public void Deactivate()
    {
        lock (_lock)
        {
            _isActive = false;
        }

        PublishState();
    }

    public void TakeOver()
    {
        lock (_lock)
        {
            _isActive = true;

            // If the engine still has the jukebox track loaded (e.g. we only paused to
            // enter player mode without navigating away), resume from the current position
            // rather than reloading from the beginning.
            if (_nowPlaying is not null
                && _audioService.State != PlayerState.NoMedia
                && _audioService.PlayingTrackCollection?.CollectionId == _nowPlaying.CollectionId
                && _audioService.PlayingTrackIndex == _nowPlaying.TrackIndex)
            {
                _savedPosition = float.NaN; // GStreamer already has the right position
                _audioService.Play();
                PublishState();
                return;
            }

            // Track needs reloading. If we have a saved position, carry it forward so
            // OnTrackChanged can seek to it once AudioPlayService finishes loading.
            if (!float.IsNaN(_savedPosition))
            {
                _seekAfterLoad = _savedPosition;
                _savedPosition = float.NaN;
            }

            if (_nowPlaying is not null)
            {
                _queue.Insert(0, _nowPlaying);
                _nowPlaying = null;
            }

            AdvanceInternal();
        }
    }

    private async Task InitDbAsync()
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<JukeboxContext>();
        await context.Database.EnsureCreatedAsync();
    }

    private int FindInsertionIndex(string userId)
    {
        // If user already has a track in the Up Next window, push past it and find
        // the earliest non-adjacent slot from there.
        if (_queue.Take(UpNextWindow).Any(e => e.UserId == userId))
        {
            for (var pos = UpNextWindow; pos <= _queue.Count; pos++)
            {
                var prev = pos > 0 ? _queue[pos - 1].UserId : null;
                var next = pos < _queue.Count ? _queue[pos].UserId : null;
                if (prev != userId && next != userId)
                    return pos;
            }
            return _queue.Count;
        }

        // User is not in the up-next window. Find their last track and insert after it,
        // so new users always append at the end rather than jumping to the front.
        for (var i = _queue.Count - 1; i >= 0; i--)
        {
            if (_queue[i].UserId != userId) continue;
            for (var pos = i + 1; pos <= _queue.Count; pos++)
            {
                var prev = pos > 0 ? _queue[pos - 1].UserId : null;
                var next = pos < _queue.Count ? _queue[pos].UserId : null;
                if (prev != userId && next != userId)
                    return pos;
            }
            return _queue.Count;
        }

        // User has no tracks in the queue — append at the end.
        return _queue.Count;
    }

    private void OnTrackChanged(TrackChangedEvent _)
    {
        float seekTo;
        lock (_lock)
        {
            seekTo = _seekAfterLoad;
            _seekAfterLoad = float.NaN;
        }

        if (!float.IsNaN(seekTo))
        {
            _audioService.Position = seekTo;
        }
    }

    private Task OnTrackFinishedAsync(MediaEngineTrackPlaybackFinishedEvent _)
    {
        bool shouldAdvance;
        lock (_lock)
        {
            shouldAdvance = _isActive;
        }

        if (shouldAdvance)
        {
            Advance();
        }

        return Task.CompletedTask;
    }

    private Task OnSettingsChangedAsync(JukeboxSettingsChangedEvent e)
    {
        _settings.CooldownEnabled = e.CooldownEnabled;
        _settings.CooldownDurationSeconds = e.CooldownDurationSeconds;
        return Task.CompletedTask;
    }

    private Task OnAppModeChangedAsync(AppModeChangedEvent e)
    {
        if (e.Mode == AppMode.Jukebox)
        {
            TakeOver();
        }
        else
        {
            // Save position before pausing so TakeOver() can seek back to it later.
            _savedPosition = _audioService.Position;
            Deactivate();
            _audioService.Pause();
        }

        return Task.CompletedTask;
    }

    private Task OnTrackChangedAsync(MediaEngineTrackChangedEvent e)
    {
        bool deactivate;
        lock (_lock)
        {
            if (_expectedPlay.HasValue &&
                _expectedPlay.Value.CollectionId == e.TrackCollection.CollectionId &&
                _expectedPlay.Value.TrackIndex == e.TrackIndex)
            {
                _expectedPlay = null;
                return Task.CompletedTask;
            }

            // External play — take over detected
            deactivate = _isActive;
            if (deactivate)
            {
                _isActive = false;
                _expectedPlay = null;
            }
        }

        if (deactivate)
        {
            PublishState();
        }

        return Task.CompletedTask;
    }

    private void Advance()
    {
        lock (_lock)
        {
            AdvanceInternal();
        }
    }

    // Must be called with _lock held.
    private void AdvanceInternal()
    {
        if (_queue.Count == 0)
        {
            _nowPlaying = null;
            _isActive = false;
            PublishState();
            return;
        }

        _nowPlaying = _queue[0];
        _queue.RemoveAt(0);
        PlayEntry(_nowPlaying);
        PublishState();
    }

    private void PlayEntry(JukeboxEntry entry)
    {
        TrackCollection? collection = null;
        foreach (var store in _trackStores)
        {
            collection = store.GetItem(entry.CollectionId);
            if (collection is not null)
            {
                break;
            }
        }

        if (collection is null)
        {
            // Collection gone — skip to next without holding the lock
            Advance();
            return;
        }

        _expectedPlay = (collection.CollectionId, entry.TrackIndex);
        _messageBus.Publish(new MediaEngineTrackChangedEvent(collection, entry.TrackIndex));
    }

    private void PublishState()
    {
        _messageBus.Publish(new JukeboxQueueChangedEvent(GetState()));
    }
}