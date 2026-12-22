// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Jukebox.Plugin.Data.Models;
using Jukebox.Plugin.Jukebox;
using Microsoft.EntityFrameworkCore;

namespace Jukebox.Plugin.Data.Repository;

internal interface IJukeboxRepository
{
    Task<JukeboxUser?> FindUserByEmailAsync(string email);
    Task<JukeboxUser?> FindUserByTokenAsync(string token);
    void AddUser(JukeboxUser user);

    Task<IReadOnlyList<JukeboxEntry>> LoadQueueAsync();
    Task ReplaceQueueAsync(IReadOnlyList<JukeboxEntry> orderedEntries);
}

// Write methods stage only; the caller commits via IUnitOfWork<JukeboxContext>.
internal sealed class JukeboxRepository(JukeboxContext context) : IJukeboxRepository
{
    public Task<JukeboxUser?> FindUserByEmailAsync(string email)
    {
        return context.Users.FirstOrDefaultAsync(u => u.Email == email);
    }

    public Task<JukeboxUser?> FindUserByTokenAsync(string token)
    {
        return context.Users.FirstOrDefaultAsync(u => u.Token == token);
    }

    public void AddUser(JukeboxUser user)
    {
        context.Users.Add(user);
    }

    public async Task<IReadOnlyList<JukeboxEntry>> LoadQueueAsync()
    {
        var rows = await context.QueueEntries
            .AsNoTracking()
            .OrderBy(e => e.Position)
            .ToListAsync();

        return rows.ConvertAll(ToEntry);
    }

    // Stages the persisted queue to match the given ordered set. Reconciles by stable EntryId —
    // updates positions in place, inserts the new, removes the gone — so re-persisting an unchanged
    // entry never tries to delete-then-re-add the same key. One SaveChanges = one transaction, so the
    // table never holds a partial queue.
    public async Task ReplaceQueueAsync(IReadOnlyList<JukeboxEntry> orderedEntries)
    {
        var existing = await context.QueueEntries.ToDictionaryAsync(e => e.Id);
        var desiredIds = orderedEntries.Select(e => e.EntryId).ToHashSet();

        foreach (var row in existing.Values.Where(r => !desiredIds.Contains(r.Id)))
        {
            context.QueueEntries.Remove(row);
        }

        for (var i = 0; i < orderedEntries.Count; i++)
        {
            var entry = orderedEntries[i];
            if (existing.TryGetValue(entry.EntryId, out var row))
            {
                row.Position = i;
            }
            else
            {
                context.QueueEntries.Add(ToRow(entry, i));
            }
        }
    }

    private static JukeboxEntry ToEntry(JukeboxQueueEntry e)
        => new(
            e.Id, e.UserId, e.Username, e.CollectionId, e.TrackIndex,
            e.TrackTitle, e.Artist, e.CollectionName, e.ArtworkPath, e.DurationSeconds, e.AddedAt);

    private static JukeboxQueueEntry ToRow(JukeboxEntry e, int position)
        => new()
        {
            Id = e.EntryId,
            UserId = e.UserId,
            Username = e.Username,
            CollectionId = e.CollectionId,
            TrackIndex = e.TrackIndex,
            TrackTitle = e.TrackTitle,
            Artist = e.Artist,
            CollectionName = e.CollectionName,
            ArtworkPath = e.ArtworkPath,
            DurationSeconds = e.DurationSeconds,
            AddedAt = e.AddedAt,
            Position = position
        };
}