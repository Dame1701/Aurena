// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Subsonic.Plugin.Tests;

// Pins the on-the-wire XML shape that XML-only clients (e.g. DSub) parse. XML is the protocol default, so
// these requests carry no `f` parameter. The structural rules: JSON scalars become attributes, JSON
// arrays/objects become child elements, every element sits in the Subsonic namespace, and the classic
// <genre> element carries its name as text content rather than an attribute.
public sealed class SubsonicXmlSerializationTests
{
    private static string Serialize(SubsonicResponse response)
        => SubsonicXml.Serialize(new SubsonicEnvelope(response));

    private static SubsonicResponse Ok()
        => new()
        {
            Status = "ok",
            Version = "1.16.1",
            ServerVersion = "1.0.0"
        };

    [Fact]
    public void Root_CarriesNamespaceAndScalarMarkersAsAttributes()
    {
        var xml = Serialize(Ok());

        Assert.Contains("<subsonic-response ", xml);
        Assert.Contains("xmlns=\"http://subsonic.org/restapi\"", xml);
        Assert.Contains("status=\"ok\"", xml);
        Assert.Contains("version=\"1.16.1\"", xml);
        Assert.Contains("serverVersion=\"1.0.0\"", xml);
        // Booleans are lowercase, never .NET's "True".
        Assert.Contains("openSubsonic=\"true\"", xml);
        Assert.DoesNotContain("True", xml);
    }

    [Fact]
    public void Album_ScalarsAreAttributes_AndNestedListsAreChildElements()
    {
        var album = new SubsonicAlbumDto
        {
            Id = "al-1",
            Name = "Album",
            Created = "2024-01-01T00:00:00.000Z",
            Genres = [new SubsonicItemGenre("Rock"), new SubsonicItemGenre("Pop")]
        };

        var xml = Serialize(Ok() with
        {
            AlbumList2 = new SubsonicAlbumList2([album])
        });

        Assert.Contains("<albumList2>", xml);
        Assert.Contains("<album id=\"al-1\" name=\"Album\"", xml);
        // OpenSubsonic item genres keep the name as an attribute.
        Assert.Contains("<genres><genre name=\"Rock\" /><genre name=\"Pop\" /></genres>", xml);
    }

    [Fact]
    public void NullScalarsAndCollections_AreOmitted()
    {
        var album = new SubsonicAlbumDto
        {
            Id = "al-1",
            Name = "Album",
            Created = null,
            Genres = null
        };

        var xml = Serialize(Ok() with
        {
            AlbumList2 = new SubsonicAlbumList2([album])
        });

        Assert.DoesNotContain("created=", xml);
        Assert.DoesNotContain("<genres>", xml);
        // Error is omitted on a successful response.
        Assert.DoesNotContain("<error", xml);
    }

    [Fact]
    public void Genre_NameIsTextContent_NotAttribute()
    {
        var response = Ok() with
        {
            Genres = new SubsonicGenres([
                new SubsonicGenreDto
                {
                    Value = "Rock",
                    SongCount = 10,
                    AlbumCount = 2
                }
            ])
        };

        var xml = Serialize(response);

        // Classic shape: <genre songCount="10" albumCount="2">Rock</genre>.
        Assert.Contains("<genre songCount=\"10\" albumCount=\"2\">Rock</genre>", xml);
        Assert.DoesNotContain("value=\"Rock\"", xml);
    }

    [Fact]
    public void Error_IsSerialisedAsChildElementWithAttributes()
    {
        var response = Ok() with
        {
            Status = "failed",
            Error = new SubsonicError(70, "Album not found")
        };

        var xml = Serialize(response);

        Assert.Contains("status=\"failed\"", xml);
        Assert.Contains("<error code=\"70\" message=\"Album not found\" />", xml);
    }
}