// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Events;
using Aurena.Infrastructure.Services;
using Aurena.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AudioTransformation.Plugin.Export;

internal static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Collection export (§12.6), owned by this plugin end to end (§17.4): the submitter, the dialog, and
    ///     the context-menu entry that is the only way to reach them. Nothing here crosses an assembly
    ///     boundary except <see cref="ICollectionContextAction" />, which is the point.
    /// </summary>
    public static void AddCollectionExport(this IServiceCollection services) =>
        services
            .AddPluginSettings<ExportSettings>(ExportSettings.SectionName)
            .AddSettingsPersistence<ExportSettingsChangedEvent>(ExportSettings.SectionName, (e, s) =>
                s["LastDestinationFolder"] = e.LastDestinationFolder)
            .AddSingleton<ICollectionExportService, CollectionExportService>()
            .AddSingleton<ICollectionContextAction, ExportCollectionAction>();
}