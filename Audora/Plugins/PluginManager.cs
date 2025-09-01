// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.IO;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace Audora.Plugins;

public interface IPluginManager
{
}

internal class PluginManager : IPluginManager
{
    public void ScanAndRegister(string pluginsDirectoryPath, IServiceCollection services)
    {
        var pluginsDirectory = new DirectoryInfo(pluginsDirectoryPath);
        var pluginDirectories = pluginsDirectory.GetDirectories();

        foreach (var pluginDirectory in pluginDirectories)
        {
            var pluginAssemblyFile = new FileInfo(Path.Combine(pluginDirectory.FullName, $"{pluginDirectory.Name}.dll"));
            if (pluginAssemblyFile.Exists)
            {
                try
                {
                    var assembly = Assembly.LoadFrom(pluginAssemblyFile.FullName);
                    var startupType = assembly.GetType($"{pluginDirectory.Name}.Startup");
                    
                    var method = startupType?.GetMethod(
                        "RegisterPluginServices",
                        BindingFlags.Public | BindingFlags.Static,
                        binder: null,
                        types: [typeof(ServiceCollection)],
                        modifiers: null);

                    if (method != null)
                    {
                        method.Invoke(null, [services]);
                    }
                    else
                    {
                        Console.WriteLine($"Failed to find RegisterPluginServices method on plugin: '{pluginAssemblyFile}'");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Failed to load plugin: '{pluginAssemblyFile}': {ex.Message}");
                }
            }
        }
    }
}