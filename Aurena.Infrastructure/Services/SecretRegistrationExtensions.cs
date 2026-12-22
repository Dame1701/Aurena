// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Infrastructure.Services;

/// <summary>
///     The secret-side counterpart to <see cref="SettingsRegistrationExtensions" />: fluent wiring that
///     routes a settings-changed event's secret field(s) into the OS credential store, without a
///     dedicated <see cref="ISecretPersistenceContributor" /> class.
/// </summary>
public static class SecretRegistrationExtensions
{
    /// <summary>
    ///     Persists the secret(s) carried by <typeparamref name="TEvent" /> into the credential store
    ///     whenever it is published. The extractor yields one <c>(key, value)</c> per secret field; a
    ///     null-or-empty value clears that key.
    /// </summary>
    public static IServiceCollection AddSecretPersistence<TEvent>(
        this IServiceCollection services,
        Func<TEvent, IEnumerable<(string Key, string? Value)>> extract)
        where TEvent : AppEvent
        => services.AddSingleton<ISecretPersistenceContributor>(
            new DelegateSecretContributor(p => p.Register(extract)));
}

internal sealed class DelegateSecretContributor(Action<ISecretPersistenceService> configure)
    : ISecretPersistenceContributor
{
    public void Configure(ISecretPersistenceService persistence)
    {
        configure(persistence);
    }
}