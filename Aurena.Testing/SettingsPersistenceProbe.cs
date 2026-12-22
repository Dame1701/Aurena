// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Nodes;
using Aurena.Core.Events;
using Aurena.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Testing;

/// <summary>
///     Exercises the real settings-persistence mapping a plugin (or the host) registers, without the
///     concrete <c>SettingsPersistenceService</c>, its file I/O or a full service provider. A section's
///     mapping is a pure <c>(TEvent, JsonObject)</c> function registered via
///     <c>AddSettingsPersistence</c>; this captures those registrations and runs the one under test against
///     a fresh object, so a test can assert exactly which JSON keys an event writes — the layer a wrong-key
///     typo hides in, which a "the view-model published the event" test can't catch.
///     <para>
///         Usage: register the plugin's services on a bare collection, build a probe from it, then apply the
///         event: <c>var (section, json) = SettingsPersistenceProbe.From(services).Apply(evt);</c>.
///     </para>
/// </summary>
public sealed class SettingsPersistenceProbe : ISettingsPersistenceService
{
    private readonly Dictionary<Type, (string Section, Delegate Mutate)> _mappings = new();

    void ISettingsPersistenceService.Register<TEvent>(string section, Action<TEvent, JsonObject> mutate)
        => _mappings[typeof(TEvent)] = (section, mutate);

    /// <summary>
    ///     Builds a probe from every <see cref="ISettingsPersistenceContributor" /> registered on
    ///     <paramref name="services" /> (as the concrete service does at startup), so the mappings captured are
    ///     the real ones the plugin wired up. Only reads registered contributor instances — it does not build a
    ///     provider or construct any other service.
    /// </summary>
    public static SettingsPersistenceProbe From(IServiceCollection services)
    {
        var probe = new SettingsPersistenceProbe();
        foreach (var descriptor in services.Where(d => d.ServiceType == typeof(ISettingsPersistenceContributor)))
        {
            if (descriptor.ImplementationInstance is not ISettingsPersistenceContributor contributor)
            {
                throw new InvalidOperationException(
                    "Settings-persistence contributors are expected to be registered as instances.");
            }

            contributor.Configure(probe);
        }

        return probe;
    }

    /// <summary>
    ///     Runs the mapping registered for <typeparamref name="TEvent" /> against a fresh section object and
    ///     returns the target section name plus the JSON it produced. Throws if no mapping was registered — a
    ///     section that forgot to wire up persistence is itself a failure worth surfacing.
    /// </summary>
    public (string Section, JsonObject Json) Apply<TEvent>(TEvent settingsEvent) where TEvent : AppEvent
        => Apply(settingsEvent, new JsonObject());

    /// <summary>
    ///     As <see cref="Apply{TEvent}(TEvent)" />, but against a section that already holds
    ///     <paramref name="existing" /> — which is what the real service does: it loads the section from disk
    ///     and mutates it in place (see <c>SettingsPersistenceService.UpdateSettingAsync</c>), so a key the
    ///     mapping never writes is *kept*, not dropped.
    ///     <para>
    ///         That distinction is the whole point of the overload. Applying to a fresh object can only prove
    ///         a mapping doesn't *add* a key; it can never catch a stale one it fails to *remove* — which is
    ///         how a plaintext credential written by an older build outlives its migration into the OS
    ///         credential store.
    ///     </para>
    /// </summary>
    public (string Section, JsonObject Json) Apply<TEvent>(TEvent settingsEvent, JsonObject existing)
        where TEvent : AppEvent
    {
        if (!_mappings.TryGetValue(typeof(TEvent), out var mapping))
        {
            throw new InvalidOperationException(
                $"No settings persistence was registered for {typeof(TEvent).Name}.");
        }

        ((Action<TEvent, JsonObject>)mapping.Mutate)(settingsEvent, existing);
        return (mapping.Section, existing);
    }
}