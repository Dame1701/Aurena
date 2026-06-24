// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Aurena.Plugins.Abstractions;
using Aurena.UI;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Plugins;

internal static class PluginManager
{
    public static async Task ScanAndRegister(
        string pluginsDirectoryPath,
        Func<string, Task> pluginStatus,
        ServiceCollection services,
        DataTemplates dataTemplates,
        ILogger logger)
    {
        DirectoryInfo[] pluginDirectories;
        try
        {
            pluginDirectories = new DirectoryInfo(pluginsDirectoryPath).GetDirectories();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Plugins directory '{Path}' could not be read — no plugins loaded",
                pluginsDirectoryPath);
            return;
        }

        logger.LogDebug("Found {Count} directories in plugins folder '{Path}'",
            pluginDirectories.Length, pluginsDirectoryPath);

        foreach (var pluginDirectory in pluginDirectories)
        {
            var pluginAssemblyFile = new FileInfo(
                Path.Combine(pluginDirectory.FullName, $"{pluginDirectory.Name}.dll"));

            if (!pluginAssemblyFile.Exists)
            {
                logger.LogDebug("Skipping '{Dir}' — no matching .dll found", pluginDirectory.Name);
                continue;
            }

            logger.LogDebug("Loading plugin assembly '{Path}'", pluginAssemblyFile.FullName);

            Assembly assembly;
            try
            {
                assembly = Assembly.LoadFrom(pluginAssemblyFile.FullName);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to load plugin assembly '{Plugin}' — skipping", pluginAssemblyFile.Name);
                continue;
            }

            Type? implementingType;
            try
            {
                implementingType = assembly.GetTypes().SingleOrDefault(t =>
                    typeof(IPluginRegistration).IsAssignableFrom(t) &&
                    t is { IsInterface: false, IsAbstract: false });
            }
            catch (ReflectionTypeLoadException ex)
            {
                // Some types failed to resolve (missing transitive dependency). Log each
                // loader exception so the cause is diagnosable, then skip the plugin.
                foreach (var loaderEx in ex.LoaderExceptions.Where(e => e != null))
                {
                    logger.LogError(loaderEx, "Type load failure in '{Plugin}'", pluginAssemblyFile.Name);
                }

                continue;
            }

            if (implementingType is null)
            {
                logger.LogWarning("No IPluginRegistration implementation found in '{Plugin}' — skipping",
                    pluginAssemblyFile.Name);
                continue;
            }

            try
            {
                await pluginStatus(pluginAssemblyFile.Name);

                if (Activator.CreateInstance(implementingType) is not IPluginRegistration registration)
                {
                    logger.LogWarning(
                        "'{Type}' in '{Plugin}' could not be instantiated as IPluginRegistration — skipping",
                        implementingType.FullName, pluginAssemblyFile.Name);
                    continue;
                }

                registration.RegisterServices(services);

                // The view half is optional: a service-only plugin (e.g. a future headless build)
                // skips Avalonia entirely and never implements IPluginViewRegistration.
                if (registration is IPluginViewRegistration viewRegistration)
                {
                    viewRegistration.RegisterDataTemplates(dataTemplates);
                }

                logger.LogInformation("Plugin registered: {Plugin}", pluginAssemblyFile.Name);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Plugin '{Plugin}' threw during registration — skipping", pluginAssemblyFile.Name);
            }
        }
    }
}