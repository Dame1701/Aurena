// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Audora.Core.Extensions;
using Avalonia.Controls.Templates;
using TypeExtensions = Audora.Core.Extensions.TypeExtensions;

namespace Audora.Plugins;

internal static class PluginManager
{
    private static readonly List<TypeExtensions.RegistrationMethodInfo> RegistrationMethods =
    [
        new(
            Name: "RegisterPluginServices",
            Binder: null,
            Types: [typeof(ServiceCollection)],
            Modifiers: null),
        new(
            Name: "RegisterDataTemplates",
            Binder: null,
            Types: [typeof(DataTemplates)],
            Modifiers: null)
    ];

    public static void ScanAndRegister(string pluginsDirectoryPath, IServiceCollection services, DataTemplates dataTemplates)
    {
        var pluginDirectories =  new DirectoryInfo(pluginsDirectoryPath).GetDirectories();
        foreach (var pluginDirectory in pluginDirectories)
        {
            var pluginAssemblyFile = new FileInfo(
                Path.Combine(pluginDirectory.FullName, $"{pluginDirectory.Name}.dll"));

            if (pluginAssemblyFile.Exists)
            {
                try
                {
                    var assembly = Assembly.LoadFrom(pluginAssemblyFile.FullName);
                    var startupType = assembly.GetType($"{pluginDirectory.Name}.Startup");

                    if (startupType is null)
                    {
                        Console.WriteLine($"Failed to find Plugin startup class on plugin: '{pluginAssemblyFile}'");
                        continue;
                    }
                    
                    var startupInstance = Activator.CreateInstance(startupType);
                    foreach (var registrationMethod in RegistrationMethods)
                    {
                        var method = startupType?.GetMethodFromRegistrationInfo(registrationMethod);
                        if (method != null)
                        {
                            method.Invoke(startupInstance, MapTypesToInstances(registrationMethod, [services, dataTemplates]));
                        }
                        else
                        {
                            Console.WriteLine(
                                $"Failed to find RegisterPluginServices method on plugin: '{pluginAssemblyFile}'");
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Failed to load plugin: '{pluginAssemblyFile}': {ex.Message}");
                }
            }
        }
    }

    private static object[] MapTypesToInstances(TypeExtensions.RegistrationMethodInfo registrationMethod, object[] instances)
    {
        var inputPropertyTypes = registrationMethod.Types;
        var mappedInstances = new List<object>();
        
        foreach (var inputPropertyType in inputPropertyTypes)
        {
            var matchingInstance = instances.Single(x => x.GetType() == inputPropertyType);
            mappedInstances.Add(matchingInstance);
        }
        
        return mappedInstances.ToArray();
    }
}