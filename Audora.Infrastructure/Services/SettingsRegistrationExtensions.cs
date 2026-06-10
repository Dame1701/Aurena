// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json.Nodes;
using Audora.Core.Events;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Audora.Infrastructure.Services;

/// <summary>
///     Helpers that collapse the per-plugin settings ceremony into fluent one-liners:
///     a singleton load bound from appsettings.json, and persistence wiring that no
///     longer needs a dedicated <see cref="ISettingsPersistenceContributor" /> class.
/// </summary>
public static class SettingsRegistrationExtensions
{
    /// <summary>
    ///     Registers <typeparamref name="TSettings" /> as a singleton bound from its
    ///     appsettings.json <paramref name="section" />, falling back to a default
    ///     instance when the section is absent.
    /// </summary>
    public static IServiceCollection AddPluginSettings<TSettings>(
        this IServiceCollection services, string section)
        where TSettings : class, new()
    {
        return services.AddSingleton(sp =>
            sp.GetRequiredService<IConfiguration>().GetSection(section).Get<TSettings>() ?? new TSettings());
    }

    /// <summary>
    ///     Persists <typeparamref name="TEvent" /> into <paramref name="section" /> whenever it
    ///     is published — the common case where a plugin maps a single settings-changed event.
    /// </summary>
    public static IServiceCollection AddSettingsPersistence<TEvent>(
        this IServiceCollection services, string section, Action<TEvent, JsonObject> persist)
        where TEvent : AppEvent
    {
        return services.AddSettingsPersistence(p => p.Register(section, persist));
    }

    /// <summary>
    ///     Registers an arbitrary settings-persistence configuration (e.g. a plugin that persists
    ///     more than one event, or to more than one section) without a contributor class.
    /// </summary>
    public static IServiceCollection AddSettingsPersistence(
        this IServiceCollection services, Action<ISettingsPersistenceService> configure)
    {
        return services.AddSingleton<ISettingsPersistenceContributor>(new DelegateSettingsContributor(configure));
    }
}

internal sealed class DelegateSettingsContributor(Action<ISettingsPersistenceService> configure)
    : ISettingsPersistenceContributor
{
    public void Configure(ISettingsPersistenceService persistence)
    {
        configure(persistence);
    }
}