// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;

namespace Subsonic.Plugin.Tests;

// Pins the on-the-wire JSON shape that strict OpenSubsonic clients (e.g. Symfonium) parse. Two fields
// previously broke album/song deserialization: genres emitted as bare strings instead of {name} objects,
// and a default DateAdded emitted as a year-0001 "created". Both made the client reject the entry — the
// classic "synced N artists but 1 album, 0 tracks" symptom.
public sealed class SubsonicSerializationTests
{
    private static string Serialize(SubsonicResponse response)
        => JsonSerializer.Serialize(
            new SubsonicEnvelope(response), SubsonicJsonContext.Default.SubsonicEnvelope);

    private static SubsonicResponse Ok(SubsonicAlbumDto album)
        => new()
        {
            Status = "ok",
            Version = "1.16.1",
            ServerVersion = "1.0.0",
            AlbumList2 = new SubsonicAlbumList2([album])
        };

    [Fact]
    public void Genres_AreSerialisedAsObjects_NotBareStrings()
    {
        var album = new SubsonicAlbumDto
        {
            Id = "al-1",
            Name = "Album",
            Created = "2024-01-01T00:00:00.000Z",
            Genres = [new SubsonicItemGenre("Rock"), new SubsonicItemGenre("Pop")]
        };

        var json = Serialize(Ok(album));

        // OpenSubsonic shape: "genres":[{"name":"Rock"},{"name":"Pop"}] — not ["Rock","Pop"].
        Assert.Contains("\"genres\":[{\"name\":\"Rock\"},{\"name\":\"Pop\"}]", json);
        Assert.DoesNotContain("\"genres\":[\"Rock\"", json);
    }

    [Fact]
    public void NullCreatedAndGenres_AreOmitted()
    {
        var album = new SubsonicAlbumDto
        {
            Id = "al-1",
            Name = "Album",
            Created = null,
            Genres = null
        };

        var json = Serialize(Ok(album));

        // An album with no DateAdded / no genres must omit both fields rather than emit empty or year-0001.
        Assert.DoesNotContain("\"created\"", json);
        Assert.DoesNotContain("\"genres\"", json);
    }

    [Fact]
    public void Response_CarriesOpenSubsonicMarkers()
    {
        var json = Serialize(Ok(new SubsonicAlbumDto
        {
            Id = "al-1",
            Name = "Album"
        }));

        Assert.Contains("\"openSubsonic\":true", json);
        Assert.Contains("\"serverVersion\":\"1.0.0\"", json);
        Assert.Contains("\"type\":\"aurena\"", json);
    }
}