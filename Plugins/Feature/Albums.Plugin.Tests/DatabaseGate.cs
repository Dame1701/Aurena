// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Albums.Plugin.Tests;

// An EF interceptor that, once armed, parks the next database read until the test releases it. The in-memory
// SQLite connection completes every read synchronously, so without this a test cannot hold an async reload
// between "started reading" and "applies the result" and do something else in the gap.
internal sealed class DatabaseGate : DbCommandInterceptor
{
    private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _armed;

    public void Arm()
    {
        _armed = true;
    }

    // Completes once a read has arrived at the gate and is parked there.
    public Task Reached => _reached.Task;

    public void Release()
    {
        _armed = false;
        _released.TrySetResult();
    }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (_armed)
        {
            _reached.TrySetResult();
            await _released.Task;
        }

        return result;
    }
}
