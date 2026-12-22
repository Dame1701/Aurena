// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Testing;

/// <summary>
///     The secret-side counterpart to <see cref="SettingsPersistenceProbe" />. Exercises the real
///     secret-extraction a plugin (or the host) registers via <c>AddSecretPersistence</c>, without the
///     concrete <c>SecretPersistenceService</c>, the OS credential store or a full service provider — so a
///     test can assert exactly which <c>(key, value)</c> pairs an event yields, the layer a wrong-key typo
///     hides in.
///     <para>
///         Usage: register the plugin's services on a bare collection, build a probe from it, then apply the
///         event: <c>var secrets = SecretPersistenceProbe.From(services).Apply(evt);</c>.
///     </para>
/// </summary>
public sealed class SecretPersistenceProbe : ISecretPersistenceService
{
    private readonly Dictionary<Type, Delegate> _extractors = new();

    void ISecretPersistenceService.Register<TEvent>(
        Func<TEvent, IEnumerable<(string Key, string? Value)>> extract)
        => _extractors[typeof(TEvent)] = extract;

    /// <summary>
    ///     Builds a probe from every <see cref="ISecretPersistenceContributor" /> registered on
    ///     <paramref name="services" /> (as the concrete service does at startup), so the extractors captured
    ///     are the real ones the plugin wired up.
    /// </summary>
    public static SecretPersistenceProbe From(IServiceCollection services)
    {
        var probe = new SecretPersistenceProbe();
        foreach (var descriptor in services.Where(d => d.ServiceType == typeof(ISecretPersistenceContributor)))
        {
            if (descriptor.ImplementationInstance is not ISecretPersistenceContributor contributor)
            {
                throw new InvalidOperationException(
                    "Secret-persistence contributors are expected to be registered as instances.");
            }

            contributor.Configure(probe);
        }

        return probe;
    }

    /// <summary>
    ///     Runs the extractor registered for <typeparamref name="TEvent" /> and returns the secrets it
    ///     yields. Throws if none was registered — a section that forgot to wire up secret persistence is
    ///     itself a failure worth surfacing.
    /// </summary>
    public IReadOnlyList<(string Key, string? Value)> Apply<TEvent>(TEvent secretEvent) where TEvent : AppEvent
    {
        if (!_extractors.TryGetValue(typeof(TEvent), out var extractor))
        {
            throw new InvalidOperationException(
                $"No secret persistence was registered for {typeof(TEvent).Name}.");
        }

        return ((Func<TEvent, IEnumerable<(string Key, string? Value)>>)extractor)(secretEvent).ToList();
    }
}