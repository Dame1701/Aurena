// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.Remote;
using Aurena.Infrastructure.Data;
using Aurena.Remote;
using Aurena.Remote.Sse;
using Jukebox.Plugin.Data.Models;
using Jukebox.Plugin.Data.Repository;
using Jukebox.Plugin.Jukebox;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Jukebox.Plugin.Remote;

internal sealed class JukeboxRemotePlugin : IRemoteApiPlugin
{
    private IJukeboxService? _jukebox;

    public void ConfigureKestrelServices(IServiceCollection services, IServiceProvider parentServices)
    {
        _jukebox = parentServices.GetRequiredService<IJukeboxService>();
        services.AddSingleton(_jukebox);
        services.AddDbContext<JukeboxContext>();
        services.AddScoped<IJukeboxRepository, JukeboxRepository>();
        services.AddUnitOfWork<JukeboxContext>();
        // Broadcast queue changes to web clients from within the server, via the generic broadcaster.
        services.AddHostedService<JukeboxSseRelay>();
    }

    public Task OnClientConnectedAsync(IRemoteEventSink sink)
    {
        if (_jukebox is null)
        {
            return Task.CompletedTask;
        }

        return sink.SendAsync(JukeboxSseRelay.QueueChangedEventName,
            JsonSerializer.Serialize(_jukebox.GetState(), JukeboxSseJsonContext.Default.JukeboxState));
    }

    public void MapEndpoints(WebApplication app, IServiceProvider parentServices)
    {
        // The search-result types whose tracks can be queued, gathered from every provider that opts in
        // via IJukeboxTrackSource. Handed to the web client so it scopes the add-a-track search to
        // queueable tracks only, with no hard-coded knowledge of which plugins supply them.
        var trackTypes = parentServices.GetServices<IRemoteSearchProvider>()
            .OfType<IJukeboxTrackSource>()
            .SelectMany(source => source.JukeboxTrackTypes)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        app.MapGet("/api/jukebox/available", () => Results.Ok(new
        {
            available = true,
            trackTypes
        }));

        app.MapPost("/api/jukebox/auth",
            async (AuthRequest body, IJukeboxRepository repo, IUnitOfWork<JukeboxContext> unitOfWork) =>
            {
                if (string.IsNullOrWhiteSpace(body.Name))
                {
                    return Results.BadRequest("Name is required");
                }

                // Null email means anonymous — store as null so the unique index
                // doesn't collide between multiple no-email users.
                var email = string.IsNullOrWhiteSpace(body.Email)
                    ? null
                    : body.Email.Trim().ToLowerInvariant();

                JukeboxUser? user = null;
                if (email is not null)
                {
                    user = await repo.FindUserByEmailAsync(email);
                }

                if (user is null)
                {
                    user = new JukeboxUser
                    {
                        Name = body.Name.Trim(),
                        Email = email,
                        Token = Guid.NewGuid().ToString("N"),
                        CreatedAt = DateTime.UtcNow
                    };
                    repo.AddUser(user);
                    await unitOfWork.SaveChangesAsync();
                }

                return Results.Ok(new AuthResponse(user.Id, user.Token, user.Name));
            });

        app.MapGet("/api/jukebox/me", async (HttpContext ctx, IJukeboxRepository repo) =>
        {
            var user = await ResolveUserAsync(ctx, repo);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            return Results.Ok(new AuthResponse(user.Id, user.Token, user.Name));
        });

        app.MapGet("/api/jukebox/state", (IJukeboxService jukebox) =>
            Results.Ok(jukebox.GetState()));

        app.MapPost("/api/jukebox/add", async (AddTrackRequest body, HttpContext ctx, IJukeboxRepository repo,
            IJukeboxService jukebox, IEnumerable<ITrackStore> trackStores) =>
        {
            var user = await ResolveUserAsync(ctx, repo);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            if (!Guid.TryParse(body.CollectionId, out var collectionGuid))
            {
                return Results.BadRequest("Invalid collectionId");
            }

            TrackCollection? collection = null;
            foreach (var store in trackStores)
            {
                collection = await store.GetHydratedItemAsync(collectionGuid);
                if (collection is not null)
                {
                    break;
                }
            }

            if (collection is null)
            {
                return Results.NotFound("Collection not found");
            }

            var trackIndex = collection.OrderedTracks.FindIndex(t => t.Id.ToString() == body.TrackId);
            if (trackIndex < 0)
            {
                return Results.NotFound("Track not found");
            }

            var track = collection.OrderedTracks[trackIndex];

            var result = await jukebox.AddTrackAsync(
                user.Id, user.Name,
                collection.CollectionId, trackIndex,
                track.Name ?? string.Empty, (collection as IAttributedCollection)?.Artist ?? string.Empty,
                collection.Name,
                (collection as IArtworkCollection)?.ArtworkPath,
                track.Duration.TotalSeconds);

            if (!result.Success)
            {
                return Results.Ok(new
                {
                    success = false,
                    message = result.Message,
                    cooldownRemainingSeconds = result.CooldownRemainingSeconds
                });
            }

            return Results.Ok(new
            {
                success = true,
                entry = result.Entry,
                cooldownRemainingSeconds = result.CooldownRemainingSeconds
            });
        });

        app.MapDelete("/api/jukebox/entry/{entryId}", async (string entryId, HttpContext ctx, IJukeboxRepository repo,
            IJukeboxService jukebox) =>
        {
            var user = await ResolveUserAsync(ctx, repo);
            if (user is null)
            {
                return Results.Unauthorized();
            }

            if (!Guid.TryParse(entryId, out var guid))
            {
                return Results.BadRequest("Invalid entryId");
            }

            return jukebox.RemoveEntry(guid, user.Id)
                ? Results.Ok()
                : Results.NotFound();
        });

        app.MapGet("/api/jukebox/user/status",
            async (HttpContext ctx, IJukeboxRepository repo, IJukeboxService jukebox) =>
            {
                var user = await ResolveUserAsync(ctx, repo);
                if (user is null)
                {
                    return Results.Unauthorized();
                }

                var status = jukebox.GetUserStatus(user.Id);
                return Results.Ok(new UserStatusResponse(
                    status.QueuedCount,
                    status.InCooldown,
                    status.CooldownRemainingSeconds,
                    status.NextPosition));
            });

        app.MapPost("/api/jukebox/activate",
            async (HttpContext ctx, IJukeboxRepository repo, IJukeboxService jukebox) =>
            {
                var user = await ResolveUserAsync(ctx, repo);
                if (user is null)
                {
                    return Results.Unauthorized();
                }

                jukebox.Activate();
                return Results.Ok();
            });

        app.MapPost("/api/jukebox/deactivate",
            async (HttpContext ctx, IJukeboxRepository repo, IJukeboxService jukebox) =>
            {
                var user = await ResolveUserAsync(ctx, repo);
                if (user is null)
                {
                    return Results.Unauthorized();
                }

                jukebox.Deactivate();
                return Results.Ok();
            });

        app.MapPost("/api/jukebox/takeover",
            async (HttpContext ctx, IJukeboxRepository repo, IJukeboxService jukebox) =>
            {
                var user = await ResolveUserAsync(ctx, repo);
                if (user is null)
                {
                    return Results.Unauthorized();
                }

                jukebox.TakeOver();
                return Results.Ok();
            });
    }

    private static async Task<JukeboxUser?> ResolveUserAsync(HttpContext ctx, IJukeboxRepository repo)
    {
        var auth = ctx.Request.Headers.Authorization.ToString();
        if (!auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var token = auth["Bearer ".Length..].Trim();
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        return await repo.FindUserByTokenAsync(token);
    }
}