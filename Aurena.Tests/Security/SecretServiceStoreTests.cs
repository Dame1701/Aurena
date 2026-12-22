// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.Versioning;
using Aurena.Core.Security;
using Aurena.Infrastructure.Security;
using Aurena.Infrastructure.Security.Native;

namespace Aurena.Tests.Security;

/// <summary>
///     Exercises the real freedesktop Secret Service through libsecret, so most of this runs only on Linux
///     with a keyring behind <c>org.freedesktop.secrets</c> and only with <c>AURENA_SECRET_TESTS=1</c> set.
/// </summary>
public sealed class SecretServiceStoreTests
{
    [SecretServiceFact]
    [SupportedOSPlatform("linux")]
    public void Round_trips_a_secret_through_the_secret_service()
    {
        ISecretStore store = new SecretServiceStore();
        var key = $"test.{Guid.NewGuid():N}";

        try
        {
            Assert.Null(store.Get(key));

            store.Set(key, "s3cr3t");
            Assert.Equal("s3cr3t", store.Get(key));

            // Storing again must replace, not add a second item the lookup could return either of.
            store.Set(key, "r0tated");
            Assert.Equal("r0tated", store.Get(key));

            store.Delete(key);
            Assert.Null(store.Get(key));
        }
        finally
        {
            store.Delete(key);
        }
    }

    [SecretServiceFact]
    [SupportedOSPlatform("linux")]
    public void Deleting_an_absent_secret_is_a_no_op()
        => new SecretServiceStore().Delete($"test.{Guid.NewGuid():N}");

    [SecretServiceFact]
    [SupportedOSPlatform("linux")]
    public void Clearing_a_secret_removes_it_rather_than_storing_an_empty_value()
    {
        ISecretStore store = new SecretServiceStore();
        var key = $"test.{Guid.NewGuid():N}";

        try
        {
            store.Set(key, "s3cr3t");
            store.Set(key, null);

            Assert.Null(store.Get(key));
        }
        finally
        {
            store.Delete(key);
        }
    }

    // The value crosses the boundary as UTF-8 bytes, so a non-ASCII secret is where a byte-vs-character
    // confusion would surface — the same class of bug the macOS store guards against explicitly.
    [SecretServiceFact]
    [SupportedOSPlatform("linux")]
    public void Round_trips_a_secret_whose_value_is_not_ascii()
    {
        ISecretStore store = new SecretServiceStore();
        var key = $"test.{Guid.NewGuid():N}";

        try
        {
            store.Set(key, "pässwörd–✓");
            Assert.Equal("pässwörd–✓", store.Get(key));
        }
        finally
        {
            store.Delete(key);
        }
    }

    /// <summary>
    ///     Secrets are filed under Aurena's own <c>xdg:schema</c>, not the
    ///     <c>com.microsoft.GitCredentialManager</c> the GCM-backed builds used. Pinned because the schema
    ///     name is persisted state: it was free to choose only while 1.1.0 was unreleased, and changing it
    ///     after a release orphans every stored secret. See <see cref="Libsecret.SchemaName" />.
    /// </summary>
    [Fact]
    public void Files_secrets_under_aurenas_own_schema_rather_than_the_credential_managers()
    {
        Assert.Equal("io.github.damiencgreen.Aurena", Libsecret.SchemaName);
        Assert.DoesNotContain("microsoft", Libsecret.SchemaName, StringComparison.OrdinalIgnoreCase);
    }
}