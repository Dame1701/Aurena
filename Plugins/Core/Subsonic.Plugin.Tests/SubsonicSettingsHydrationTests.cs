// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Subsonic.Plugin.Tests;

// Subsonic exposes its settings two ways: the snapshot singleton (for the settings view-model) and
// IOptions (for the hosted service, which binds straight from config). Both must be filled with the
// password/API key from the credential store, or the server would authenticate with a blank password
// after the secrets moved out of the JSON.
public sealed class SubsonicSettingsHydrationTests
{
    [Fact]
    public void Snapshot_singleton_is_hydrated_from_the_credential_store()
    {
        var provider = BuildProvider();

        var settings = provider.GetRequiredService<SubsonicSettings>();

        Assert.Equal("stored-pass", settings.Password);
        Assert.Equal("stored-api-key", settings.ApiKey);
    }

    [Fact]
    public void IOptions_value_is_hydrated_from_the_credential_store()
    {
        var provider = BuildProvider();

        var settings = provider.GetRequiredService<IOptions<SubsonicSettings>>().Value;

        Assert.Equal("stored-pass", settings.Password);
        Assert.Equal("stored-api-key", settings.ApiKey);
    }

    private static ServiceProvider BuildProvider()
    {
        var store = new FakeSecretStore();
        store.Set(SubsonicSecretKeys.Password, "stored-pass");
        store.Set(SubsonicSecretKeys.ApiKey, "stored-api-key");

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<ISecretStore>(store);
        services.AddSubsonicServer();
        return services.BuildServiceProvider();
    }

    private sealed class FakeSecretStore : ISecretStore
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

        public string? Get(string key) => _values.TryGetValue(key, out var value) ? value : null;

        public void Set(string key, string? value)
        {
            if (string.IsNullOrEmpty(value))
            {
                Delete(key);
                return;
            }

            _values[key] = value;
        }

        public void Delete(string key) => _values.Remove(key);
    }
}