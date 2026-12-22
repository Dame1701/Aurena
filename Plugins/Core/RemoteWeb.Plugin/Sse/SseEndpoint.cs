// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text;
using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace RemoteWeb.Plugin.Sse;

internal static class SseEndpoint
{
    private static readonly TimeSpan KeepAliveInterval = TimeSpan.FromSeconds(15);

    public static void MapSse(this WebApplication app)
    {
        app.MapGet("/api/events", async (HttpContext context, SseConnectionManager manager, CancellationToken ct) =>
        {
            context.Response.Headers.ContentType = "text/event-stream";
            context.Response.Headers.CacheControl = "no-cache";
            context.Response.Headers.Connection = "keep-alive";
            // Stop reverse proxies (nginx) from buffering the stream.
            context.Response.Headers["X-Accel-Buffering"] = "no";
            context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();

            // Tell the browser to reconnect ~1s after a drop instead of its slow default (~3s).
            await context.Response.WriteAsync("retry: 1000\n\n", ct);

            var connection = manager.Register();
            try
            {
                await manager.SendSnapshotAsync(connection.Sink);
                await context.Response.Body.FlushAsync(ct);
                await StreamAsync(context, connection.Reader, ct);
            }
            catch (OperationCanceledException)
            {
                // Client disconnected — expected.
            }
            finally
            {
                manager.Unregister(connection.Id);
            }
        });
    }

    private static async Task StreamAsync(HttpContext context, ChannelReader<SseMessage> reader, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var readTask = reader.WaitToReadAsync(ct).AsTask();
            var completed = await Task.WhenAny(readTask, Task.Delay(KeepAliveInterval, ct));
            if (completed != readTask)
            {
                // Keep-alive comment so idle connections (and any proxy in between) stay open.
                await context.Response.WriteAsync(":\n\n", ct);
                await context.Response.Body.FlushAsync(ct);
                continue;
            }

            if (!await readTask)
            {
                break;
            }

            while (reader.TryRead(out var message))
            {
                await WriteEventAsync(context, message, ct);
            }

            await context.Response.Body.FlushAsync(ct);
        }
    }

    private static Task WriteEventAsync(HttpContext context, SseMessage message, CancellationToken ct)
    {
        var frame = new StringBuilder()
            .Append("event: ").Append(message.EventName).Append('\n')
            .Append("data: ").Append(message.Json).Append("\n\n")
            .ToString();
        return context.Response.WriteAsync(frame, ct);
    }
}