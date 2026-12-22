// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Jukebox.Plugin.Jukebox;

// Tracks the per-user add cooldown. Reads the live settings instance, so a settings change takes
// effect immediately. Not internally synchronised — the caller (JukeboxService) holds the queue lock
// for every call, matching the rest of the queue state it sits beside.
internal sealed class JukeboxCooldownTracker(JukeboxSettings settings)
{
    private readonly Dictionary<string, DateTime> _lastAdd = new();

    // Remaining cooldown for the user in whole seconds, or null when cooldown is disabled or elapsed.
    public int? RemainingSeconds(string userId)
    {
        if (!settings.CooldownEnabled || !_lastAdd.TryGetValue(userId, out var lastAdd))
        {
            return null;
        }

        var cooldown = TimeSpan.FromSeconds(settings.CooldownDurationSeconds);
        var elapsed = DateTime.UtcNow - lastAdd;
        if (elapsed >= cooldown)
        {
            return null;
        }

        return (int)Math.Ceiling((cooldown - elapsed).TotalSeconds);
    }

    public void Record(string userId)
    {
        _lastAdd[userId] = DateTime.UtcNow;
    }

    // Cancelling a still-queued track resets the user's cooldown.
    public void Clear(string userId)
    {
        _lastAdd.Remove(userId);
    }
}