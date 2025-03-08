// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Core.Serializers;

public interface IMessageSerializer<TIntermediaryType>
{
    public TIntermediaryType Serialize<T>(T obj);
    
    public T? Deserialize<T>(TIntermediaryType data);

    T Clone<T>(T obj);
}