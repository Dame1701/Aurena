// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace Aurena.UI.Extensions;

public static class DataTemplatesExtensions
{
    // NOTE: ViewCache caches ONE Control instance per view type and reuses it, swapping its
    // DataContext. That makes every registered template an implicit per-type singleton — correct for
    // today's callers (top-level plugin/detail views shown one-at-a-time, where reuse preserves scroll
    // state and avoids rebuilding heavy views on tab switch), but wrong for a per-item or list-cell
    // view, which would silently share one instance fighting over DataContext. "Register a VM→View
    // map" and "make it a cached singleton" are two decisions fused here; if a non-singleton view ever
    // needs registering, split them into an explicit choice (e.g. RegisterSingletonTemplate vs a
    // fresh-instance overload) rather than relying on this global default.
    private static readonly ConcurrentDictionary<Type, Control> ViewCache = new();

    public static DataTemplates RegisterTemplate(this DataTemplates dataTemplates, Type viewModelType,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
        Type viewType)
    {
        var template = new FuncDataTemplate(viewModelType, (vm, scope) =>
        {
            var view = ViewCache.GetOrAdd(viewType, _ =>
            {
                if (Activator.CreateInstance(viewType) is not Control control)
                {
                    throw new Exception($"View: {viewType.FullName} should not be null");
                }

                return control;
            });

            view.DataContext = vm;
            return view;
        });

        dataTemplates.Add(template);
        return dataTemplates;
    }
}