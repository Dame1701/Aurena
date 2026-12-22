// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net;
using System.Net.Sockets;
using System.Text;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Playlists.Plugin.AudioMuse;

namespace Playlists.Plugin.Tests;

// AudioMuseClient POSTs a chat prompt to an AudioMuse server and returns the songs it suggests.
// It owns its HttpClient (no factory seam), so these tests stand up a real loopback HTTP server and
// point the client's configured Url at it — exercising the genuine request/response path, auth header,
// payload and JSON parsing. The settings-change subscription is driven through a SyncBus.
public sealed class AudioMuseClientTests : IDisposable
{
    private readonly LoopbackServer _server = new();

    public void Dispose()
    {
        _server.Dispose();
    }

    private static AudioMuseClient CreateClient(AudioMuseSettings settings, SyncBus bus)
        => new(settings, bus, NullLogger<AudioMuseClient>.Instance);

    [Fact]
    public void IsConfigured_requiresEnabledAndUrl()
    {
        // Arrange
        var configured = CreateClient(new AudioMuseSettings
        {
            Enabled = true,
            Url = "http://host"
        }, new SyncBus());
        var disabled = CreateClient(new AudioMuseSettings
        {
            Enabled = false,
            Url = "http://host"
        }, new SyncBus());
        var noUrl = CreateClient(new AudioMuseSettings
        {
            Enabled = true,
            Url = "  "
        }, new SyncBus());

        // Act / Assert — both the master switch and a URL are required.
        Assert.True(configured.IsConfigured);
        Assert.False(disabled.IsConfigured);
        Assert.False(noUrl.IsConfigured);
    }

    [Fact]
    public async Task GeneratePlaylistAsync_success_returnsParsedSongs()
    {
        // Arrange
        _server.RespondWith(HttpStatusCode.OK, """
                                               {
                                                 "response": {
                                                   "query_results": [
                                                     { "item_id": "11", "title": "First",  "artist": "Alpha" },
                                                     { "item_id": "22", "title": "Second", "artist": "Beta" }
                                                   ]
                                                 }
                                               }
                                               """);
        var client = CreateClient(new AudioMuseSettings
        {
            Url = _server.BaseUrl
        }, new SyncBus());

        // Act
        var songs = await client.GeneratePlaylistAsync("happy songs");

        // Assert
        Assert.Collection(songs,
            s => Assert.Equal(("11", "First", "Alpha"), (s.ItemId, s.Title, s.Artist)),
            s => Assert.Equal(("22", "Second", "Beta"), (s.ItemId, s.Title, s.Artist)));
    }

    [Fact]
    public async Task GeneratePlaylistAsync_sendsBearerTokenAndUserInputToChatEndpoint()
    {
        // Arrange
        _server.RespondWith(HttpStatusCode.OK, """{ "response": { "query_results": [] } }""");
        var settings = new AudioMuseSettings
        {
            Url = _server.BaseUrl,
            ApiToken = "secret-token"
        };
        var client = CreateClient(settings, new SyncBus());

        // Act
        await client.GeneratePlaylistAsync("road trip");

        // Assert — the request hits the chat endpoint with the bearer token and the prompt in the body.
        Assert.EndsWith("/chat/api/chatPlaylist", _server.LastPath);
        Assert.Equal("Bearer secret-token", _server.LastAuthorization);
        Assert.Contains("\"userInput\":\"road trip\"", _server.LastBody);
    }

    [Fact]
    public async Task GeneratePlaylistAsync_serverError_throws()
    {
        // Arrange
        _server.RespondWith(HttpStatusCode.InternalServerError, "boom");
        var client = CreateClient(new AudioMuseSettings
        {
            Url = _server.BaseUrl
        }, new SyncBus());

        // Act / Assert
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GeneratePlaylistAsync("anything"));
    }

    [Fact]
    public void SettingsChangedEvent_appliesEnabledAndUrl()
    {
        // Arrange
        var bus = new SyncBus();
        var client = CreateClient(new AudioMuseSettings
        {
            Url = "  "
        }, bus);
        Assert.False(client.IsConfigured);

        // Act
        bus.Publish(new AudioMuseSettingsChangedEvent(
            true, "http://new-host", "tok", "OLLAMA", "llama3", "http://ollama"));

        // Assert
        Assert.True(client.IsConfigured);
    }

    // Minimal loopback HTTP server: binds a free 127.0.0.1 port, serves one fixed response, and records
    // the path / authorization header / body of the last request so tests can assert the outgoing call.
    private sealed class LoopbackServer : IDisposable
    {
        private readonly HttpListener _listener = new();
        private string _body = "{}";
        private HttpStatusCode _status = HttpStatusCode.OK;

        public LoopbackServer()
        {
            var port = FreeLoopbackPort();
            BaseUrl = $"http://127.0.0.1:{port}";
            _listener.Prefixes.Add($"{BaseUrl}/");
            _listener.Start();
            _ = Task.Run(LoopAsync);
        }

        public string BaseUrl { get; }
        public string LastPath { get; private set; } = "";
        public string? LastAuthorization { get; private set; }
        public string LastBody { get; private set; } = "";

        public void Dispose()
        {
            _listener.Close();
        }

        public void RespondWith(HttpStatusCode status, string body)
        {
            _status = status;
            _body = body;
        }

        private async Task LoopAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch
                {
                    return;
                }

                LastPath = context.Request.Url?.AbsolutePath ?? "";
                LastAuthorization = context.Request.Headers["Authorization"];
                using (var reader = new StreamReader(context.Request.InputStream))
                {
                    LastBody = await reader.ReadToEndAsync();
                }

                var bytes = Encoding.UTF8.GetBytes(_body);
                context.Response.StatusCode = (int)_status;
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        }

        private static int FreeLoopbackPort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }
    }
}