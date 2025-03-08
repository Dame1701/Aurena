// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using MessagePack;

namespace Audora.Core.Serializers;

public class MessagePackSerializer : IMessageSerializer<byte[]>
{
    private static readonly MessagePackSerializerOptions Options = MessagePackSerializerOptions.Standard
        .WithResolver(MessagePack.Resolvers.CompositeResolver.Create(
            MessagePack.Resolvers.StandardResolverAllowPrivate.Instance,
            GeneratedMessagePackResolver.Instance
        ));

    public byte[] Serialize<T>(T obj)
    {
        return global::MessagePack.MessagePackSerializer.Serialize(obj, Options);
    }

    public T Deserialize<T>(byte[] data)
    {
        return global::MessagePack.MessagePackSerializer.Deserialize<T>(data, Options);
    }

    public T Clone<T>(T obj)
    {
        var bytes = Serialize(obj);
        return Deserialize<T>(bytes);
    }
}