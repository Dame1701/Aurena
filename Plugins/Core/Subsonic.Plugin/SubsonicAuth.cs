// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Subsonic.Plugin;

// The request pipeline that fronts every /rest call: structured logging of what a client asks for, then
// Subsonic / OpenSubsonic credential checking. The crypto helpers live here because nothing else needs
// them.
internal static class SubsonicAuth
{
    // Logs every /rest call through Aurena's own logger (passed in from the main container, so it survives
    // the web app's ClearProviders). This is the window into what a client actually asks for — invaluable
    // when a client reports "synced, 0 results" but you can't tell which endpoints it hit. Secrets in the
    // query string are redacted.
    public static void UseSubsonicLogging(this WebApplication app, ILogger logger)
    {
        app.Use(async (ctx, next) =>
        {
            var path = ctx.Request.Path.Value ?? string.Empty;
            if (!path.StartsWith("/rest/", StringComparison.OrdinalIgnoreCase))
            {
                await next(ctx);
                return;
            }

            logger.LogInformation("Subsonic <- {Method} {Path} {Query}",
                ctx.Request.Method, path, RedactSecrets(ctx.Request.QueryString.Value));
            try
            {
                await next(ctx);
            }
            catch (Exception ex)
            {
                // The web app cleared its log providers, so without this an unhandled handler exception is an
                // invisible 500 — the client just retries. Log it against Aurena's own logger and hand back a
                // proper Subsonic error envelope (when nothing was written yet) so the client fails cleanly
                // instead of hammering the endpoint.
                logger.LogError(ex, "Subsonic !! {Method} {Path} failed", ctx.Request.Method, path);
                if (!ctx.Response.HasStarted)
                {
                    ctx.Response.Clear();
                    await SubsonicResponseWriter.WriteErrorAsync(ctx, 0, "Server error");
                }
            }

            logger.LogInformation("Subsonic -> {Status} {Path}", ctx.Response.StatusCode, path);
        });
    }

    public static void UseSubsonicAuth(this WebApplication app)
    {
        app.Use(async (ctx, next) =>
        {
            // getOpenSubsonicExtensions is explicitly unauthenticated per the OpenSubsonic spec so a
            // client can discover capabilities before logging in.
            if (ctx.Request.Path.Value?.Contains("getOpenSubsonicExtensions", StringComparison.OrdinalIgnoreCase)
                == true)
            {
                await next(ctx);
                return;
            }

            var (ok, code, message) = Authenticate(ctx.Settings(), ctx.Request.Query);
            if (!ok)
            {
                await SubsonicResponseWriter.WriteErrorAsync(ctx, code, message);
                return;
            }

            await next(ctx);
        });
    }

    // Subsonic / OpenSubsonic auth, in priority order:
    //   apiKey=<key>                  (OpenSubsonic apiKeyAuthentication extension)
    //   u=..., t=md5(pwd+salt), s=salt (token auth — the universal client default, incl. Symfonium)
    //   u=..., p=<plaintext|enc:hex>   (legacy clear)
    // A blank configured password means open access for u/p/token (useful for local dev); apiKey still
    // requires an exact match when one is configured.
    private static (bool Ok, int Code, string Message) Authenticate(SubsonicSettings settings, IQueryCollection q)
    {
        var apiKey = q["apiKey"].FirstOrDefault();
        if (!string.IsNullOrEmpty(apiKey))
        {
            if (!string.IsNullOrEmpty(settings.ApiKey) && apiKey == settings.ApiKey)
            {
                return (true, 0, string.Empty);
            }

            return (false, 44, "Invalid API key");
        }

        if (q["u"].FirstOrDefault() != settings.Username)
        {
            return (false, 40, "Wrong username or password");
        }

        if (string.IsNullOrEmpty(settings.Password))
        {
            return (true, 0, string.Empty);
        }

        var token = q["t"].FirstOrDefault();
        var salt = q["s"].FirstOrDefault();
        if (token is not null && salt is not null)
        {
            var expected = Md5Hex(settings.Password + salt);
            return string.Equals(token, expected, StringComparison.OrdinalIgnoreCase)
                ? (true, 0, string.Empty)
                : (false, 40, "Wrong username or password");
        }

        var p = q["p"].FirstOrDefault();
        var provided = p is not null && p.StartsWith("enc:", StringComparison.OrdinalIgnoreCase)
            ? DecodeHex(p[4..])
            : p;

        return provided == settings.Password
            ? (true, 0, string.Empty)
            : (false, 40, "Wrong username or password");
    }

    private static string RedactSecrets(string? queryString)
    {
        if (string.IsNullOrEmpty(queryString))
        {
            return string.Empty;
        }

        // Strip the values of credential params so the log is safe to share.
        foreach (var key in (string[])["p", "t", "s", "apiKey"])
        {
            var pattern = $"(?i)([?&]{key}=)[^&]*";
            queryString = Regex.Replace(queryString, pattern, "$1***");
        }

        return queryString;
    }

    private static string Md5Hex(string input)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexStringLower(hash);
    }

    private static string DecodeHex(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
        }

        return Encoding.UTF8.GetString(bytes);
    }
}