// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Diagnostics;
using System.Text.Json;
using Aurena.Core.Services.RateLimiting;
using Microsoft.Extensions.Logging;

namespace Scrobbling.Plugin.Scrobbling.LastFm;

/// <summary>
///     Drives the Last.fm web-auth handshake: open the browser to the approval page with a loopback callback,
///     capture the redirected token, and exchange it (via <c>auth.getSession</c>) for the permanent per-user
///     session key + name. The user never types a password and never has to click "finish" — the loopback
///     listener completes the flow as soon as they approve.
/// </summary>
internal sealed class LastFmConnector(
    IHttpClientFactory httpClientFactory,
    IRateLimiterRegistry rateLimiters,
    ILogger<LastFmConnector> logger)
{
    private static readonly TimeSpan ApprovalTimeout = TimeSpan.FromMinutes(3);

    public async Task<LastFmSession?> ConnectAsync(CancellationToken ct)
    {
        using var listener = new LastFmAuthListener();
        var authUrl = $"{LastFmCredentials.AuthUrl}?api_key={LastFmCredentials.ApiKey}" +
                      $"&cb={Uri.EscapeDataString(listener.CallbackUrl)}";

        if (!TryOpenBrowser(authUrl))
        {
            logger.LogWarning("Could not open a browser to authorise Last.fm.");
            return null;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ApprovalTimeout);

        var token = await listener.WaitForTokenAsync(timeout.Token);
        return string.IsNullOrEmpty(token) ? null : await GetSessionAsync(token, ct);
    }

    private async Task<LastFmSession?> GetSessionAsync(string token, CancellationToken ct)
    {
        var parameters = new Dictionary<string, string>
        {
            ["method"] = "auth.getSession",
            ["token"] = token
        };

        try
        {
            var response = await LastFmApi.PostSignedAsync(httpClientFactory, rateLimiters, parameters, ct);
            using var doc = JsonDocument.Parse(response.Body);
            if (doc.RootElement.TryGetProperty("session", out var session)
                && session.TryGetProperty("key", out var key)
                && session.TryGetProperty("name", out var name)
                && key.GetString() is { Length: > 0 } sessionKey
                && name.GetString() is { Length: > 0 } username)
            {
                return new LastFmSession(sessionKey, username);
            }

            logger.LogWarning("Last.fm getSession returned no session: {Body}", response.Body);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Last.fm getSession failed.");
            return null;
        }
    }

    private static bool TryOpenBrowser(string url)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                Process.Start(new ProcessStartInfo(url)
                {
                    UseShellExecute = true
                });
            }
            else if (OperatingSystem.IsMacOS())
            {
                Process.Start("open", url);
            }
            else
            {
                Process.Start("xdg-open", url);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }
}

internal readonly record struct LastFmSession(string Key, string Username);