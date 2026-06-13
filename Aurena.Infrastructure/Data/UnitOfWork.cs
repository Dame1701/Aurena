// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.Data;

// Commit seam for a single DbContext. Repositories stage changes (no SaveChanges of their own); the
// caller that owns the scope decides the transaction boundary by calling SaveChangesAsync once for the
// whole unit of work. Generic over the context so every plugin shares one implementation with no
// ambiguity in the single host container — each closed IUnitOfWork<TContext> is a distinct registration.
public interface IUnitOfWork<TContext> where TContext : DbContext
{
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

internal sealed class UnitOfWork<TContext>(TContext context) : IUnitOfWork<TContext>
    where TContext : DbContext
{
    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return context.SaveChangesAsync(cancellationToken);
    }
}

public static class UnitOfWorkServiceCollectionExtensions
{
    // Resolves the same scoped DbContext instance the matching repository uses, so staged changes and
    // the commit share one change tracker. Register alongside the context and its repositories.
    public static IServiceCollection AddUnitOfWork<TContext>(this IServiceCollection services)
        where TContext : DbContext
    {
        return services.AddScoped<IUnitOfWork<TContext>, UnitOfWork<TContext>>();
    }
}
