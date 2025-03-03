// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace MusicPlayer.Infrastructure.MessageBus.Serializers;

public class JsonSerializer : IMessageBusSerializer<string>
{
    public string Serialize<T>(T obj)
    {
        return System.Text.Json.JsonSerializer.Serialize(obj);
    }

    public T? Deserialize<T>(string data)
    {
        return System.Text.Json.JsonSerializer.Deserialize<T>(data);
    }
}