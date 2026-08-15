// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Infrastructure.Security;
using GitCredentialManager;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Security;

/// <summary>
///     Opt-in: only runs with <c>AURENA_SECRET_TESTS=1</c> set, because it writes to (and deletes from) the
///     real OS credential store — the macOS Keychain / Windows Credential Manager / libsecret. Skipping
///     (rather than an early return) keeps CI honest: a test that cannot run is never reported as passing.
///     Uses a random key so it can never clobber a real Aurena secret, and cleans up after itself.
/// </summary>
public sealed class CredentialManagerSecretStoreTests
{
    // The Flatpak crash: GCM needs a `git` on the path before it will build anything, so inside the
    // sandbox (and on any Linux box without git installed) construction threw straight out of the DI
    // factory and startup died at "starting services". No credential store is a reason to run without
    // persisted secrets — the user re-enters a NAS password — never a reason to refuse to start.
    [Fact]
    public void Falls_back_to_an_in_memory_store_when_the_credential_manager_cannot_be_built()
    {
        var store = CredentialManagerSecretStore.Create(
            NullLogger<CredentialManagerSecretStore>.Instance,
            _ => throw new("Failed to locate 'git' executable on the path."));

        Assert.IsType<InMemorySecretStore>(store);

        store.Set("test.key", "s3cr3t");
        Assert.Equal("s3cr3t", store.Get("test.key"));
    }

    [SecretStoreFact]
    public void Round_trips_a_value_through_the_real_os_store()
    {
        var store = CredentialManagerSecretStore.Create(NullLogger<CredentialManagerSecretStore>.Instance);
        var key = $"test.{Guid.NewGuid():N}";

        try
        {
            store.Set(key, "s3cr3t");
            Assert.Equal("s3cr3t", store.Get(key));

            store.Delete(key);
            Assert.Null(store.Get(key));
        }
        finally
        {
            store.Delete(key);
        }
    }
}

/// <summary>
///     A <see cref="FactAttribute" /> that reports the test as <em>skipped</em> unless
///     <c>AURENA_SECRET_TESTS=1</c> is set — for tests that touch the real OS credential store.
/// </summary>
public sealed class SecretStoreFactAttribute : FactAttribute
{
    public SecretStoreFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("AURENA_SECRET_TESTS") != "1")
        {
            Skip = "touches the real OS credential store — set AURENA_SECRET_TESTS=1 to run";
        }
    }
}
