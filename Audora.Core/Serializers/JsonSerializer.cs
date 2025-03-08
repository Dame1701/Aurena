// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Serializers;

public class JsonSerializer : IMessageSerializer<string>
{
    public string Serialize<T>(T obj)
    {
        return System.Text.Json.JsonSerializer.Serialize(obj);
    }

    public T? Deserialize<T>(string data)
    {
        return System.Text.Json.JsonSerializer.Deserialize<T>(data);
    }

    public T? Clone<T>(T obj)
    {
        var bytes = Serialize(obj);
        return Deserialize<T>(bytes);
    }
}