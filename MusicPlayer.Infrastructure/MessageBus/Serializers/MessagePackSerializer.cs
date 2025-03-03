// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;
using MessagePack.Resolvers;
using MusicPlayer.Infrastructure.MessageBus.Resolvers;

namespace MusicPlayer.Infrastructure.MessageBus.Serializers;

internal class MessagePackSerializer : IMessageBusSerializer<byte[]>
{
    private static readonly MessagePackSerializerOptions Options = MessagePackSerializerOptions.Standard
        .WithResolver(CompositeResolver.Create(
            MusicFlippaResolver.Instance,
            ContractlessStandardResolver.Instance
        ));

    public byte[] Serialize<T>(T obj)
    {
        return global::MessagePack.MessagePackSerializer.Serialize(obj, Options);
    }

    public T Deserialize<T>(byte[] data)
    {
        return global::MessagePack.MessagePackSerializer.Deserialize<T>(data, Options);
    }
}