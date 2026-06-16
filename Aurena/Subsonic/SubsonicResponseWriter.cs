// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Aurena.Subsonic;

// Owns the Subsonic response envelope: the protocol/server version stamps and the JSON serialization
// every handler funnels through. Kept separate so handlers depend only on "write this payload", not on
// how the envelope is shaped or versioned.
internal static class SubsonicResponseWriter
{
    private const string ApiVersion = "1.16.1";

    private static readonly string ServerVersion = ResolveServerVersion();

    public static SubsonicResponse Ok()
    {
        return new SubsonicResponse { Status = "ok", Version = ApiVersion, ServerVersion = ServerVersion };
    }

    public static Task WriteOkAsync(HttpContext ctx)
    {
        return WriteSubsonicAsync(ctx, Ok());
    }

    public static Task WriteErrorAsync(HttpContext ctx, int code, string message)
    {
        return WriteSubsonicAsync(ctx, new SubsonicResponse
        {
            Status = "failed",
            Version = ApiVersion,
            ServerVersion = ServerVersion,
            Error = new SubsonicError(code, message)
        });
    }

    public static async Task WriteSubsonicAsync(HttpContext ctx, SubsonicResponse response)
    {
        ctx.Response.ContentType = "application/json; charset=utf-8";
        var envelope = new SubsonicEnvelope(response);
        await ctx.Response.WriteAsync(
            JsonSerializer.Serialize(envelope, SubsonicJsonContext.Default.SubsonicEnvelope));
    }

    private static string ResolveServerVersion()
    {
        var informational = Assembly.GetEntryAssembly()?
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        // Strip the "+<git-sha>" build metadata suffix; Subsonic clients want a plain version.
        var plus = informational?.IndexOf('+') ?? -1;
        return plus > 0 ? informational![..plus] : informational ?? "1.0.0";
    }
}
