// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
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
    public void ArtistInfo2_IsSerialisedAsAChildElement_EvenWhenEmpty()
    {
        // getArtistInfo2 must return a valid payload, not a 404: an empty <artistInfo2/> is enough to stop
        // DSub erroring when it requests artist metadata Aurena doesn't hold.
        var xml = Serialize(Ok() with
        {
            ArtistInfo2 = new SubsonicArtistInfo()
        });

        Assert.Contains("<artistInfo2", xml);
        // No metadata to emit, so no similar-artist children.
        Assert.DoesNotContain("<similarArtist", xml);
    }

    [Fact]
    public void ControlCharactersInData_AreStripped_NotThrown()
    {
        // Raw SID/HVSC metadata carries null-padded, PETSCII header fields, so a scanned title can hold a
        // control char XmlWriter rejects, which would fault the whole getAlbum/search response. The
        // serializer must sanitise the data rather than throw. A valid surrogate pair (astral char) survives.
        var nul = ((char)0x00).ToString();
        var bel = ((char)0x07).ToString();
        var treble = char.ConvertFromUtf32(0x1F3B5); // musical note, a valid surrogate pair

        var song = new SubsonicSongDto
        {
            Id = "tr-1",
            Title = "Speed" + nul + bel + "nik " + treble,
            Album = "Demo"
        };

        var xml = Serialize(Ok() with
        {
            Song = song
        });

        Assert.Contains("Speednik " + treble, xml); // control chars gone, text + surrogate pair intact
        // Ordinal char checks: a culture-sensitive DoesNotContain treats NUL as an ignorable character and
        // reports it "found" even when absent, which would mask the very thing under test.
        Assert.False(xml.Contains(nul[0]), "NUL survived into the XML");
        Assert.False(xml.Contains(bel[0]), "BEL survived into the XML");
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