// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Scrobbling.Plugin.Scrobbling.LastFm;

/// <summary>
///     A one-shot loopback HTTP listener for the Last.fm web-auth redirect. Binds an ephemeral port on
///     localhost; after the user approves in the browser Last.fm redirects to
///     <c>http://localhost:{port}/?token=…</c>, which this captures — no manual "finish connecting" step.
///     Raw sockets (not HttpListener) keep it AOT-friendly and free of URL-ACL setup; it only ever needs to
///     read one GET request line and reply with a small confirmation page.
/// </summary>
internal sealed class LastFmAuthListener : IDisposable
{
    private readonly TcpListener _listener;

    public LastFmAuthListener()
    {
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
    }

    public int Port { get; }

    public string CallbackUrl => $"http://localhost:{Port}/";

    public void Dispose() => _listener.Stop();

    /// <summary>
    ///     Waits for the browser redirect and returns the <c>token</c> query value, or null if none arrives
    ///     before the token is cancelled (e.g. the user closed the browser / a timeout elapsed).
    /// </summary>
    public async Task<string?> WaitForTokenAsync(CancellationToken ct)
    {
        try
        {
            using var client = await _listener.AcceptTcpClientAsync(ct);
            await using var stream = client.GetStream();

            var requestLine = await ReadRequestLineAsync(stream, ct);
            var token = ExtractToken(requestLine);
            await WriteConfirmationAsync(stream, token is not null, ct);
            return token;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    // Reads up to the first CRLF — the HTTP request line ("GET /?token=… HTTP/1.1"), which carries the query.
    private static async Task<string> ReadRequestLineAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[2048];
        var read = await stream.ReadAsync(buffer, ct);
        var text = Encoding.ASCII.GetString(buffer, 0, read);
        var newline = text.IndexOf('\r');
        return newline >= 0 ? text[..newline] : text;
    }

    internal static string? ExtractToken(string requestLine)
    {
        // "GET /?token=abc123 HTTP/1.1" → the token query value.
        var parts = requestLine.Split(' ');
        if (parts.Length < 2)
        {
            return null;
        }

        var query = parts[1];
        var q = query.IndexOf('?');
        if (q < 0)
        {
            return null;
        }

        foreach (var pair in query[(q + 1)..].Split('&'))
        {
            var eq = pair.IndexOf('=');
            if (eq > 0 && pair[..eq] == "token")
            {
                return Uri.UnescapeDataString(pair[(eq + 1)..]);
            }
        }

        return null;
    }

    private static async Task WriteConfirmationAsync(NetworkStream stream, bool success, CancellationToken ct)
    {
        var message = success
            ? "Aurena is now connected to Last.fm. You can close this tab and return to the app."
            : "Something went wrong connecting Aurena to Last.fm. Return to the app and try again.";
        var html = $"<!doctype html><html><head><meta charset=\"utf-8\"><title>Aurena</title></head>" +
                   $"<body style=\"font-family:sans-serif;padding:2rem\"><h2>{message}</h2></body></html>";
        var response = "HTTP/1.1 200 OK\r\n" +
                       "Content-Type: text/html; charset=utf-8\r\n" +
                       $"Content-Length: {Encoding.UTF8.GetByteCount(html)}\r\n" +
                       "Connection: close\r\n\r\n" + html;
        var bytes = Encoding.UTF8.GetBytes(response);
        await stream.WriteAsync(bytes, ct);
        await stream.FlushAsync(ct);
    }
}