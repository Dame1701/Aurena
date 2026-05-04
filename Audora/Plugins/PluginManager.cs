// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Audora.Core.Extensions;
using Audora.UI;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TypeExtensions = Audora.Core.Extensions.TypeExtensions;

namespace Audora.Plugins;

internal static class PluginManager
{
    private static readonly List<TypeExtensions.RegistrationMethodInfo> RegistrationMethods =
    [
        new(
            nameof(IPluginRegistration.RegisterServices),
            null,
            [typeof(ServiceCollection)],
            null),
        new(
            nameof(IPluginRegistration.RegisterDataTemplates),
            null,
            [typeof(DataTemplates)],
            null)
    ];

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

                var pluginRegistrationInstance = Activator.CreateInstance(implementingType);
                foreach (var registrationMethod in RegistrationMethods)
                {
                    var method = implementingType.GetMethodFromRegistrationInfo(registrationMethod);
                    if (method != null)
                    {
                        logger.LogDebug("Invoking '{Method}' on '{Plugin}'",
                            registrationMethod.Name, pluginAssemblyFile.Name);
                        method.Invoke(pluginRegistrationInstance,
                            MapTypesToInstances(registrationMethod, [services, dataTemplates]));
                    }
                    else
                    {
                        logger.LogWarning("Registration method '{Method}' not found on '{Plugin}'",
                            registrationMethod.Name, pluginAssemblyFile.Name);
                    }
                }

                logger.LogInformation("Plugin registered: {Plugin}", pluginAssemblyFile.Name);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Plugin '{Plugin}' threw during registration — skipping", pluginAssemblyFile.Name);
            }
        }
    }

    private static object[] MapTypesToInstances(
        TypeExtensions.RegistrationMethodInfo registrationMethod, object[] instances)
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