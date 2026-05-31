// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace Audora.UI.Extensions;

public static class DataTemplatesExtensions
{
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