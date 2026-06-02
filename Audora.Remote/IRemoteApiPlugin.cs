// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Remote.Sse;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Audora.Remote;

/// <summary>
///     Allows plugins to register their own Kestrel services and API endpoints
///     without coupling to RemoteApiService internals.
/// </summary>
public interface IRemoteApiPlugin
{
    void ConfigureKestrelServices(IServiceCollection services, IServiceProvider parentServices);

    void MapEndpoints(WebApplication app, IServiceProvider parentServices);

    /// <summary>
    ///     Called when a new client connects so the plugin can push its current state.
    /// </summary>
    Task OnClientConnectedAsync(IRemoteEventSink sink)
    {
        return Task.CompletedTask;
    }
}
