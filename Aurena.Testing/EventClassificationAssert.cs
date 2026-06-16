// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reflection;
using Aurena.Core.Events;

namespace Aurena.Testing;

/// <summary>
///     Shared completeness check: every concrete <see cref="AppEvent" /> in the given assemblies must
///     implement <b>exactly one</b> of <see cref="IDomainEvent" /> / <see cref="IIntegrationEvent" />.
///     Throws (failing the calling test) listing any offender. Lives here — not in a single test
///     project — so each focused test project can police its own (often <c>internal</c>) event types by
///     passing its own assembly, without duplicating the reflection logic or widening visibility.
/// </summary>
public static class EventClassificationAssert
{
    public static void AllClassified(params Assembly[] assemblies)
    {
        var unclassified = new List<string>();
        var both = new List<string>();

        foreach (var assembly in assemblies)
        foreach (var type in GetLoadableTypes(assembly))
        {
            if (type.IsAbstract || !typeof(AppEvent).IsAssignableFrom(type))
            {
                continue;
            }

            var isDomain = typeof(IDomainEvent).IsAssignableFrom(type);
            var isIntegration = typeof(IIntegrationEvent).IsAssignableFrom(type);

            if (isDomain && isIntegration)
            {
                both.Add(type.FullName!);
            }
            else if (!isDomain && !isIntegration)
            {
                unclassified.Add(type.FullName!);
            }
        }

        if (unclassified.Count == 0 && both.Count == 0)
        {
            return;
        }

        var message = "Every AppEvent must implement exactly one of IDomainEvent / IIntegrationEvent.";
        if (unclassified.Count > 0)
        {
            message += $"\n  Unclassified (no marker): {string.Join(", ", unclassified)}";
        }

        if (both.Count > 0)
        {
            message += $"\n  Both markers: {string.Join(", ", both)}";
        }

        throw new InvalidOperationException(message);
    }

    // Some assemblies (e.g. plugins that bind native deps like gstreamer-sharp) can't fully load every
    // referenced type in the test host. AppEvent types don't depend on those, so fall back to the types
    // that did load rather than letting ReflectionTypeLoadException mask a genuine classification gap.
    private static IEnumerable<Type> GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t is not null)!;
        }
    }
}
