// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace Aurena.UI.Extensions;

public static class DataTemplatesExtensions
{
    // NOTE: ViewCache reuses ONE Control instance per registered VIEW-MODEL type, swapping its DataContext.
    // That reuse is correct for top-level plugin/detail/settings views shown one-at-a-time: it preserves
    // scroll state and avoids rebuilding heavy views on tab switch, and it keeps a view's children (e.g. the
    // settings sections inside an editor) attached to a stable parent across close/reopen. Keying by
    // view-model type (not view type) matters when one view type is registered for several view-models — the
    // shared settings-list view used by more than one category editor — so each editor still gets its own
    // stable instance instead of them all fighting over a single per-type control (two presenters claiming it
    // during a cross-fade, or an orphaned parent on reopen).
    private static readonly ConcurrentDictionary<Type, Control> ViewCache = new();

    public static DataTemplates RegisterTemplate(this DataTemplates dataTemplates, Type viewModelType,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
        Type viewType)
    {
        var template = new FuncDataTemplate(viewModelType, (vm, scope) =>
        {
            var view = ViewCache.GetOrAdd(viewModelType, _ => CreateView(viewType));
            view.DataContext = vm;
            return view;
        });

        dataTemplates.Add(template);
        return dataTemplates;
    }

    private static Control CreateView(
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)]
        Type viewType)
    {
        if (Activator.CreateInstance(viewType) is not Control control)
        {
            throw new Exception($"View: {viewType.FullName} should not be null");
        }

        return control;
    }
}