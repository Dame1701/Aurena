// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.MessageBus.Serializers;

public interface IMessageBusSerializer<TIntermediaryType>
{
    public TIntermediaryType Serialize<T>(T obj);
    
    public T? Deserialize<T>(TIntermediaryType data);
}