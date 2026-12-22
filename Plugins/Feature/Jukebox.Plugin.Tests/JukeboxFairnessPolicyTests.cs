// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Jukebox.Plugin.Jukebox;

namespace Jukebox.Plugin.Tests;

// Pins the pure positional rules in JukeboxFairnessPolicy.FindInsertionIndex directly (the
// service-level JukeboxFairnessTests already cover the same rules end-to-end through AddTrackAsync;
// these exercise the math in isolation, free of queue/cooldown/hydration setup): an unseen user
// appends, a returning user lands after their last track without sitting next to themselves, and a
// user already in the protected up-next window is pushed past it.
public sealed class JukeboxFairnessPolicyTests
{
    // Mirrors the private JukeboxFairnessPolicy.UpNextWindow — the count of head slots a returning
    // user cannot jump into.
    private const int ProtectedWindow = 5;

    // ── Append paths ──────────────────────────────────────────────────────────

    [Fact]
    public void EmptyQueue_InsertsAtHead()
    {
        // Arrange
        var queue = QueueOf();

        // Act
        var pos = JukeboxFairnessPolicy.FindInsertionIndex(queue, "A");

        // Assert
        Assert.Equal(0, pos);
    }

    [Fact]
    public void UnseenUser_AppendsAtTail()
    {
        // Arrange
        var queue = QueueOf("A", "B", "C");

        // Act
        var pos = JukeboxFairnessPolicy.FindInsertionIndex(queue, "D");

        // Assert
        Assert.Equal(queue.Count, pos);
    }

    // ── Returning user ───────────────────────────────────────────────────────

    [Fact]
    public void ReturningUserPastWindow_InsertsAfterTheirLastTrack_SkippingTheAdjacentSlot()
    {
        // Arrange — A's only track sits at index 5, just outside the protected window; the slot
        // immediately after it (6) would put a second A back-to-back with the first.
        var queue = QueueOf("B", "C", "D", "E", "F", "A", "G", "H");
        var existingAIndex = queue.FindIndex(e => e.UserId == "A");

        // Act
        var pos = JukeboxFairnessPolicy.FindInsertionIndex(queue, "A");

        // Assert
        Assert.True(pos > existingAIndex, "second A should land after the first");
        Assert.NotEqual("A", queue[pos - 1].UserId);
        Assert.NotEqual("A", queue[pos].UserId);
    }

    // ── Up-next window protection ──────────────────────────────────────────────

    [Fact]
    public void UserAlreadyInUpNextWindow_IsPushedPastTheProtectedWindow()
    {
        // Arrange — A sits at the head, inside the protected up-next window.
        var queue = QueueOf("A", "B", "C", "D", "E", "F", "G");

        // Act
        var pos = JukeboxFairnessPolicy.FindInsertionIndex(queue, "A");

        // Assert
        Assert.True(pos >= ProtectedWindow, $"second A landed at {pos}, inside the up-next window");
    }

    private static List<JukeboxEntry> QueueOf(params string[] userIds)
    {
        return userIds
            .Select(userId => new JukeboxEntry(
                Guid.NewGuid(), userId, $"{userId}-name",
                Guid.NewGuid(), 0,
                $"{userId}-track", null, null, null, null,
                DateTime.UtcNow))
            .ToList();
    }
}