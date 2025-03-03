// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;
using MessagePack.Formatters;
using MessagePack.Resolvers;
using MusicPlayer.Core.Models;
using MusicPlayer.Infrastructure.MessageBus.Formatters;

namespace MusicPlayer.Infrastructure.MessageBus.Resolvers;

public class MusicFlippaResolver : IFormatterResolver
{
    public static readonly IFormatterResolver Instance = new MusicFlippaResolver();

    public IMessagePackFormatter<T>? GetFormatter<T>()
    {
        if (typeof(T) == typeof(Album))
        {
            return (IMessagePackFormatter<T>)new AlbumFormatter();
        }
        return StandardResolver.Instance.GetFormatter<T>();
    }
}
