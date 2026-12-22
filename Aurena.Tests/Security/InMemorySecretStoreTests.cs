// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Security;

namespace Aurena.Tests.Security;

public sealed class InMemorySecretStoreTests
{
    [Fact]
    public void Get_returns_null_when_nothing_stored()
    {
        var store = new InMemorySecretStore();

        Assert.Null(store.Get("absent.key"));
    }

    [Fact]
    public void Set_then_Get_round_trips_the_value()
    {
        var store = new InMemorySecretStore();

        store.Set("some.key", "hunter2");

        Assert.Equal("hunter2", store.Get("some.key"));
    }

    [Fact]
    public void Set_overwrites_an_existing_value()
    {
        var store = new InMemorySecretStore();
        store.Set("some.key", "old");

        store.Set("some.key", "new");

        Assert.Equal("new", store.Get("some.key"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Set_with_blank_value_clears_any_existing_secret(string? blank)
    {
        var store = new InMemorySecretStore();
        store.Set("some.key", "present");

        store.Set("some.key", blank);

        Assert.Null(store.Get("some.key"));
    }

    [Fact]
    public void Delete_removes_the_secret_and_is_a_no_op_when_absent()
    {
        var store = new InMemorySecretStore();
        store.Set("some.key", "present");

        store.Delete("some.key");
        store.Delete("some.key"); // second call must not throw

        Assert.Null(store.Get("some.key"));
    }
}