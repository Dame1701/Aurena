// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Testing;
using Jukebox.Plugin.Jukebox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Jukebox.Plugin.Tests;

// Pins the jukebox fairness algorithm: per-user queue limits, the add cooldown, and the
// interleaving rules in FindInsertionIndex/FirstNonAdjacentSlotFrom that stop one user from
// stacking the top of the queue or placing two of their tracks back-to-back.
//
// All tests call Activate() first so the service is active with nothing playing: that routes every
// AddTrackAsync straight through the insertion logic and leaves the entry in the queue, instead of
// the first add being pulled into now-playing by AdvanceInternal. The collection is never resolvable
// (no track stores), which is fine — queueing does not depend on hydration, only playback does.
public sealed class JukeboxFairnessTests
{
    private readonly IAudioPlayService _audio = Substitute.For<IAudioPlayService>();
    private readonly SyncBus _bus = new();
    private readonly IServiceScopeFactory _scopeFactory = Substitute.For<IServiceScopeFactory>();
    private readonly JukeboxSettings _settings = new()
    {
        CooldownEnabled = false
    };

    private JukeboxService CreateActiveService()
    {
        var service = new JukeboxService(
            _bus, _audio, Array.Empty<ITrackStore>(), _scopeFactory, _settings,
            NullLogger<JukeboxService>.Instance);
        service.Activate();
        return service;
    }

    private static Task<AddTrackResult> Add(JukeboxService service, string userId)
        => service.AddTrackAsync(
            userId, $"{userId}-name",
            Guid.NewGuid(), 0,
            $"{userId}-track", null, null, null, null);

    private static List<string> QueueUsers(JukeboxService service)
    {
        return service.Queue.Select(e => e.UserId).ToList();
    }

    // ── Plain append ──────────────────────────────────────────────────────────

    [Fact]
    public async Task DistinctUsers_AppendInArrivalOrder()
    {
        // Arrange
        var service = CreateActiveService();

        // Act
        await Add(service, "A");
        await Add(service, "B");
        await Add(service, "C");

        // Assert
        Assert.Equal(["A", "B", "C"], QueueUsers(service));
    }

    // ── Per-user limit ──────────────────────────────────────────────────────────

    [Fact]
    public async Task SameUser_CanQueueUpToThree()
    {
        // Arrange
        var service = CreateActiveService();

        // Act / Assert
        Assert.True((await Add(service, "A")).Success);
        Assert.True((await Add(service, "A")).Success);
        Assert.True((await Add(service, "A")).Success);
        Assert.Equal(3, service.Queue.Count(e => e.UserId == "A"));
    }

    [Fact]
    public async Task SameUser_FourthAddIsRejected()
    {
        // Arrange
        var service = CreateActiveService();
        await Add(service, "A");
        await Add(service, "A");
        await Add(service, "A");

        // Act
        var fourth = await Add(service, "A");

        // Assert
        Assert.False(fourth.Success);
        Assert.Null(fourth.Entry);
        Assert.Equal(3, service.Queue.Count(e => e.UserId == "A"));
    }

    // ── Cooldown ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Cooldown_BlocksRapidSecondAdd_AndReportsRemainingSeconds()
    {
        // Arrange
        _settings.CooldownEnabled = true;
        _settings.CooldownDurationSeconds = 30;
        var service = CreateActiveService();

        // Act
        var first = await Add(service, "A");
        var second = await Add(service, "A");

        // Assert
        Assert.True(first.Success);
        Assert.False(second.Success);
        Assert.NotNull(second.CooldownRemainingSeconds);
        Assert.InRange(second.CooldownRemainingSeconds!.Value, 1, 30);
        Assert.Single(service.Queue); // the blocked add was not queued
    }

    [Fact]
    public async Task Cooldown_Disabled_AllowsBackToBackAdds()
    {
        // Arrange
        _settings.CooldownEnabled = false;
        var service = CreateActiveService();

        // Act / Assert
        Assert.True((await Add(service, "A")).Success);
        Assert.True((await Add(service, "A")).Success);
    }

    // ── Interleaving / non-adjacency ─────────────────────────────────────────────

    [Fact]
    public async Task ThreeUsersRoundRobin_NeverPlacesSameUserBackToBack()
    {
        // Arrange
        var service = CreateActiveService();

        // Act — each user queues their max (3); interleave the arrivals.
        for (var round = 0; round < 3; round++)
        {
            await Add(service, "A");
            await Add(service, "B");
            await Add(service, "C");
        }

        // Assert
        var users = QueueUsers(service);
        for (var i = 1; i < users.Count; i++)
        {
            Assert.NotEqual(users[i - 1], users[i]);
        }
    }

    [Fact]
    public async Task ReturningUser_CannotJumpAheadOfTheUpNextWindow()
    {
        // Arrange — fill the first five slots with distinct users (the protected up-next window),
        // with user A sitting at the head.
        var service = CreateActiveService();
        foreach (var user in new[]
                 {
                     "A",
                     "B",
                     "C",
                     "D",
                     "E",
                     "F"
                 })
        {
            await Add(service, user);
        }

        // Act — A is already in the window, so a second A must land past the first five slots.
        await Add(service, "A");

        // Assert
        var users = QueueUsers(service);
        var secondAIndex = users.LastIndexOf("A");
        Assert.True(secondAIndex >= 5, $"second A landed at {secondAIndex}, inside the up-next window");
    }

    // ── Removal ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task RemoveEntry_OnlyOwnerCanRemove()
    {
        // Arrange
        var service = CreateActiveService();
        var added = await Add(service, "A");
        var entryId = added.Entry!.EntryId;

        // Act / Assert
        Assert.False(service.RemoveEntry(entryId, "B")); // not the owner
        Assert.Single(service.Queue);
        Assert.True(service.RemoveEntry(entryId, "A"));
        Assert.Empty(service.Queue);
    }

    // ── User status ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetUserStatus_ReportsQueuedCountAndPosition()
    {
        // Arrange
        var service = CreateActiveService();
        await Add(service, "A");
        await Add(service, "B");

        // Act
        var status = service.GetUserStatus("B");

        // Assert
        Assert.Equal(1, status.QueuedCount);
        Assert.Equal(2, status.NextPosition); // B sits second in the queue (1-based)
    }
}