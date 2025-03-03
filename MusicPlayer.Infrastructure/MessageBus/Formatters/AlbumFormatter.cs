// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;
using MessagePack.Formatters;
using MusicPlayer.Core.Models;

namespace MusicPlayer.Infrastructure.MessageBus.Formatters;

public class AlbumFormatter : IMessagePackFormatter<Album?>
{
    public void Serialize(ref MessagePackWriter writer, Album? value, MessagePackSerializerOptions options)
    {
        writer.WriteArrayHeader(7); // Number of serialized fields

        writer.Write(value.Id.ToString());
        writer.Write(value.Name);
        writer.Write(value.Artist);
        writer.Write(value.Year);
        writer.Write(value.Disc);
        writer.Write(value.DirectoryPath);
        writer.Write(value.ArtworkPath);
        MessagePackSerializer.Serialize(ref writer, value.Tracks, options);
    }

    public Album Deserialize(ref MessagePackReader reader, MessagePackSerializerOptions options)
    {
        reader.ReadArrayHeader();

        var id = Guid.Parse(reader.ReadString()); 
        var name = reader.ReadString();
        var artist = reader.ReadString();
        var year = reader.ReadUInt32();
        var disc = reader.ReadUInt32();
        var directoryPath = reader.ReadString();
        var artworkPath = reader.ReadString();
        var tracks = MessagePackSerializer.Deserialize<List<Track>>(ref reader, options);

        var album = new Album(name, artist, disc, year, directoryPath)
        {
            Id = id,
            ArtworkPath = artworkPath
        };
        
        album.Tracks.AddRange(tracks);

        return album;
    }
}
