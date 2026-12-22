// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Nodes;
using Aurena.Core.Events;
using Aurena.Core.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.Services;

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
        // The binder source generator cannot see through `Get<TSettings>()` on an open generic, so
        // this falls back to the reflection binder. That is the whole point of the helper - a plugin names its
        // settings type once, with no per-type registration - and reflection binding is fine on the ReadyToRun
        // builds we ship. It is one of the things Native AOT would have to answer for; see
        // docs/native-aot-assessment.md. The SYSLIB1104 this earns is silenced in the .csproj - a source
        // generator's diagnostics ignore #pragma, so there is nowhere narrower to put it.
        return services.AddSingleton(sp =>
            sp.GetRequiredService<IConfiguration>().GetSection(section).Get<TSettings>() ?? new TSettings());
    }

    /// <summary>
    ///     As <see cref="AddPluginSettings{TSettings}(IServiceCollection,string)" />, but for a settings type
    ///     that carries a secret: after binding from config, <paramref name="hydrateSecrets" /> fills the
    ///     secret field(s) from the OS credential store. Fall back to the bound value (<c>?? settings.Field</c>)
    ///     so a value still in config — e.g. before the one-time migration runs — is not wiped out.
    /// </summary>
    public static IServiceCollection AddPluginSettings<TSettings>(
        this IServiceCollection services, string section, Action<TSettings, ISecretStore> hydrateSecrets)
        where TSettings : class, new()
    {
        return services.AddSingleton(sp =>
        {
            var settings = sp.GetRequiredService<IConfiguration>().GetSection(section).Get<TSettings>() ?? new TSettings();
            hydrateSecrets(settings, sp.GetRequiredService<ISecretStore>());
            return settings;
        });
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
        => services.AddSingleton<ISettingsPersistenceContributor>(new DelegateSettingsContributor(configure));
}

internal sealed class DelegateSettingsContributor(Action<ISettingsPersistenceService> configure)
    : ISettingsPersistenceContributor
{
    public void Configure(ISettingsPersistenceService persistence)
    {
        configure(persistence);
    }
}