// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Remote.Sse;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Remote;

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
        => Task.CompletedTask;
}