// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reflection;
using Aurena.Core.Events;

namespace Aurena.Testing;

/// <summary>
///     Shared completeness check: every concrete <see cref="AppEvent" /> in the given assemblies must
///     implement <b>exactly one</b> of <see cref="IDomainEvent" /> / <see cref="IIntegrationEvent" />,
///     and every domain event must be <c>internal</c> to its module (a domain event reachable
///     cross-assembly is a boundary leak — it should have been an integration event).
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
        var publicDomain = new List<string>();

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

            // A domain event is consumed only within its own assembly, so it must not be reachable from
            // outside it. IsVisible (not IsPublic) is the right test: it's false for a type that can't be
            // named cross-assembly, including a public type nested in an internal one.
            if (isDomain && !isIntegration && type.IsVisible)
            {
                publicDomain.Add(type.FullName!);
            }
        }

        if (unclassified.Count == 0 && both.Count == 0 && publicDomain.Count == 0)
        {
            return;
        }

        var message = "Every AppEvent must implement exactly one of IDomainEvent / IIntegrationEvent, "
                      + "and domain events must be internal to their module.";
        if (unclassified.Count > 0)
        {
            message += $"\n  Unclassified (no marker): {string.Join(", ", unclassified)}";
        }

        if (both.Count > 0)
        {
            message += $"\n  Both markers: {string.Join(", ", both)}";
        }

        if (publicDomain.Count > 0)
        {
            message += $"\n  Public domain events (must be internal): {string.Join(", ", publicDomain)}";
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