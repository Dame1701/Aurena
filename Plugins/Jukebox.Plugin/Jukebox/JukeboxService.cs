// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core;
using Audora.Core.Abstractions;
using Audora.Core.Enums;
using Audora.Core.Events;
using Audora.Core.Jukebox;
using Audora.Core.MessageBus;
using Audora.Core.Models;
using Jukebox.Plugin.Data.Repository;
using Jukebox.Plugin.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jukebox.Plugin.Jukebox;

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

        messageBus.SubscribeAsync<MediaEngineTrackChangedEvent>(OnTrackChangedAsync).BindToApplicationLifetime();
        messageBus.SubscribeAsync<JukeboxSettingsChangedEvent>(OnSettingsChangedAsync).BindToApplicationLifetime();
        messageBus.SubscribeAsync<AppModeChangedEvent>(OnAppModeChangedAsync).BindToApplicationLifetime();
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
        var refreshNextTrack = false;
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
                if (_nowPlaying is null)
                {
                    AdvanceInternal();
                    return Task.FromResult(new AddTrackResult(true, null, addedEntry, cooldownSeconds));
                }
            }

            // The new entry is now the imminent next track — tell the audio service to
            // preload it. This covers the common case where the queue was empty when the
            // current track started (so nothing was preloaded) and a user has since queued.
            refreshNextTrack = pos == 0 && _nowPlaying is not null;
        }

        if (refreshNextTrack)
        {
            _audioService.UpdateNextTrack();
        }

        PublishState();
        return Task.FromResult(new AddTrackResult(true, null, addedEntry, cooldownSeconds));
    }

    public bool RemoveEntry(Guid entryId, string userId)
    {
        var refreshNextTrack = false;
        lock (_lock)
        {
            var entry = _queue.FirstOrDefault(e => e.EntryId == entryId && e.UserId == userId);
            if (entry is null)
            {
                return false;
            }

            refreshNextTrack = _queue.IndexOf(entry) == 0 && _nowPlaying is not null;
            _queue.Remove(entry);
            // Entry was still queued (not playing) — cancelling it resets the cooldown
            _cooldowns.Remove(userId);
        }

        if (refreshNextTrack)
        {
            _audioService.UpdateNextTrack();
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
            _audioService.NextTrackProvider = null;
            _audioService.TrackAdvancedByProvider = null;
        }

        PublishState();
    }

    public void TakeOver()
    {
        lock (_lock)
        {
            _isActive = true;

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
        await context.Database.MigrateAsync();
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
                {
                    return pos;
                }
            }

            return _queue.Count;
        }

        // User is not in the up-next window. Find their last track and insert after it,
        // so new users always append at the end rather than jumping to the front.
        for (var i = _queue.Count - 1; i >= 0; i--)
        {
            if (_queue[i].UserId != userId)
            {
                continue;
            }

            for (var pos = i + 1; pos <= _queue.Count; pos++)
            {
                var prev = pos > 0 ? _queue[pos - 1].UserId : null;
                var next = pos < _queue.Count ? _queue[pos].UserId : null;
                if (prev != userId && next != userId)
                {
                    return pos;
                }
            }

            return _queue.Count;
        }

        // User has no tracks in the queue — append at the end.
        return _queue.Count;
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
            _audioService.Stop();
            TakeOver();
        }
        else
        {
            Deactivate();
            _audioService.Stop();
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
                _audioService.NextTrackProvider = null;
                _audioService.TrackAdvancedByProvider = null;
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
            _audioService.NextTrackProvider = null;
            _audioService.TrackAdvancedByProvider = null;
            _audioService.Stop();
            PublishState();
            return;
        }

        _nowPlaying = _queue[0];
        _queue.RemoveAt(0);
        _audioService.NextTrackProvider = PeekNextJukeboxTrack;
        _audioService.TrackAdvancedByProvider = OnJukeboxTrackAdvanced;
        PlayEntry(_nowPlaying);
        PublishState();
    }

    private ITrack? PeekNextJukeboxTrack()
    {
        lock (_lock)
        {
            if (_queue.Count == 0)
            {
                return null;
            }

            var entry = _queue[0];
            foreach (var store in _trackStores)
            {
                var collection = store.GetItem(entry.CollectionId);
                if (collection is not null && entry.TrackIndex < collection.OrderedTracks.Count)
                {
                    return collection.OrderedTracks[entry.TrackIndex];
                }
            }

            return null;
        }
    }

    private void OnJukeboxTrackAdvanced()
    {
        lock (_lock)
        {
            if (_queue.Count > 0)
            {
                _nowPlaying = _queue[0];
                _queue.RemoveAt(0);
            }
            else
            {
                _nowPlaying = null;
                _isActive = false;
                _audioService.NextTrackProvider = null;
                _audioService.TrackAdvancedByProvider = null;
            }
        }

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