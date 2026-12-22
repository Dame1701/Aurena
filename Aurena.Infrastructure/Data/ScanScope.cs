// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.Data;

// A DI scope that lives for one long-running operation (e.g. a media scan) together with the unit of
// work bound to that scope's DbContext. Owning both behind one IAsyncDisposable lets the caller free
// the scope structurally — via a using / finally — instead of relying on a completion method being
// reached, so a begun-but-unfinished operation can never leak its scope.
public sealed class ScanScope<TContext> : IAsyncDisposable where TContext : DbContext
{
    private readonly IServiceScope _scope;
    private bool _disposed;

    private ScanScope(IServiceScope scope)
    {
        _scope = scope;
        UnitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork<TContext>>();
    }

    // The scope's provider — resolve the repository and context that share this scope's change tracker.
    public IServiceProvider Services => _scope.ServiceProvider;

    // The unit of work bound to this scope's context: the single commit seam for the operation.
    public IUnitOfWork<TContext> UnitOfWork { get; }

    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        _disposed = true;
        _scope.Dispose();
        return ValueTask.CompletedTask;
    }

    // Opens a fresh scope and resolves its unit of work, disposing the scope if that resolution throws
    // so a half-built scope can never leak.
    public static ScanScope<TContext> Open(IServiceScopeFactory scopeFactory)
    {
        var scope = scopeFactory.CreateScope();
        try
        {
            return new ScanScope<TContext>(scope);
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }
}