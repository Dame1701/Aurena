// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Jukebox;

namespace Jukebox.Plugin.Jukebox;

// The positional fairness rules: where a user's new track lands in the queue so no one can stack the
// top of the queue or sit two of their own tracks back-to-back. Pure over the queue snapshot + user;
// the caller holds the queue lock and owns the per-user limit and cooldown checks.
internal static class JukeboxFairnessPolicy
{
    public const int MaxTracksPerUser = 3;
    private const int UpNextWindow = 5;

    public static int FindInsertionIndex(IReadOnlyList<JukeboxEntry> queue, string userId)
    {
        var userIsInUpNextWindow = queue.Take(UpNextWindow).Any(e => e.UserId == userId);
        if (userIsInUpNextWindow)
        {
            // Push past the protected window so they can't keep stacking the top of the queue.
            return FirstNonAdjacentSlotFrom(queue, UpNextWindow, userId);
        }

        // Returning user: insert after their last queued track so they append rather than jump ahead.
        for (var i = queue.Count - 1; i >= 0; i--)
        {
            if (queue[i].UserId == userId)
            {
                return FirstNonAdjacentSlotFrom(queue, i + 1, userId);
            }
        }

        return queue.Count;
    }

    private static int FirstNonAdjacentSlotFrom(IReadOnlyList<JukeboxEntry> queue, int start, string userId)
    {
        for (var pos = start; pos <= queue.Count; pos++)
        {
            var prev = pos > 0 ? queue[pos - 1].UserId : null;
            var next = pos < queue.Count ? queue[pos].UserId : null;
            if (prev != userId && next != userId)
            {
                return pos;
            }
        }

        return queue.Count;
    }
}
