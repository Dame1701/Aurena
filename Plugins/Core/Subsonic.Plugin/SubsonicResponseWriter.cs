// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace Subsonic.Plugin;

// Owns the Subsonic response envelope: the protocol/server version stamps and the serialization every
// handler funnels through. Kept separate so handlers depend only on "write this payload", not on how the
// envelope is shaped, versioned, or negotiated. The wire format follows the request's `f` parameter —
// XML by default (the spec default that older clients such as DSub require), JSON for f=json, JSONP for
// f=jsonp.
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

    public static Task WriteSubsonicAsync(HttpContext ctx, SubsonicResponse response)
    {
        var envelope = new SubsonicEnvelope(response);
        var format = ctx.Request.Query["f"].ToString();

        if (string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
        {
            return WriteJsonAsync(ctx, envelope, callback: null);
        }

        if (string.Equals(format, "jsonp", StringComparison.OrdinalIgnoreCase))
        {
            return WriteJsonAsync(ctx, envelope, ctx.Request.Query["callback"].ToString());
        }

        return WriteXmlAsync(ctx, envelope);
    }

    private static Task WriteXmlAsync(HttpContext ctx, SubsonicEnvelope envelope)
    {
        ctx.Response.ContentType = "application/xml; charset=utf-8";
        return ctx.Response.WriteAsync(SubsonicXml.Serialize(envelope));
    }

    private static Task WriteJsonAsync(HttpContext ctx, SubsonicEnvelope envelope, string? callback)
    {
        // There's no SubsonicJson counterpart to SubsonicXml because there's no logic to house: the
        // source-generated SubsonicJsonContext (in SubsonicResponse.cs) is the JSON serializer. Only the
        // JSONP wrap below is format-specific dispatch, which belongs here rather than in a serializer.
        var json = JsonSerializer.Serialize(envelope, SubsonicJsonContext.Default.SubsonicEnvelope);

        // JSONP only when a callback is named; otherwise fall back to plain JSON rather than emit an
        // unwrapped payload under the JS content type.
        if (string.IsNullOrEmpty(callback))
        {
            ctx.Response.ContentType = "application/json; charset=utf-8";
            return ctx.Response.WriteAsync(json);
        }

        ctx.Response.ContentType = "application/javascript; charset=utf-8";
        return ctx.Response.WriteAsync($"{callback}({json});");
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
