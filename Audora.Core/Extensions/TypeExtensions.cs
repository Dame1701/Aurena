// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reflection;

namespace Audora.Core.Extensions;

public static class TypeExtensions
{
    public static MethodInfo? GetMethodFromRegistrationInfo(this Type type, RegistrationMethodInfo registrationMethodInfo)
    {
        return type.GetMethod(
            registrationMethodInfo.Name,
            registrationMethodInfo.Flags,
            registrationMethodInfo.Binder,
            registrationMethodInfo.Types,
            registrationMethodInfo.Modifiers);
    }
    
    public record RegistrationMethodInfo(
        string Name,
        BindingFlags Flags,
        Binder? Binder,
        Type[] Types,
        ParameterModifier[]? Modifiers);
}

