// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace Audora.Interfaces;

public interface IPluginRegistration
{
    void RegisterServices(ServiceCollection services);
    
    void RegisterDataTemplates(DataTemplates globalDataTemplates);
}