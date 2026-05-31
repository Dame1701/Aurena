// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Audora.Core.Extensions;

public static class TypeExtensions
{
    public static MethodInfo? GetMethodFromRegistrationInfo(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)]
        this Type type,
        RegistrationMethodInfo registrationMethodInfo)
    {
        return type.GetMethod(
            registrationMethodInfo.Name,
            BindingFlags.Instance | BindingFlags.Public,
            registrationMethodInfo.Binder,
            registrationMethodInfo.Types,
            registrationMethodInfo.Modifiers);
    }

    public record RegistrationMethodInfo(
        string Name,
        Binder? Binder,
        Type[] Types,
        ParameterModifier[]? Modifiers);
}