// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls;
using Avalonia.Controls.Templates;

namespace Audora.Views;

public static class TemplateRegistration
{
    public static void RegisterTemplate(this DataTemplates dataTemplates, Type viewModelType, Type viewType)
    {
        var template = new FuncDataTemplate(viewModelType, (vm, scope) =>
        {
            if (Activator.CreateInstance(viewType) is not Control view)
            {
                throw new Exception($"View: {viewType.FullName} should not be null");
            }
            
            view.DataContext = vm;
            return view;
        });
    
        dataTemplates.Add(template);
    }
}