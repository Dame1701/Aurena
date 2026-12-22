// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.Versioning;
using Aurena.Core.Security;
using Aurena.Infrastructure.Security;

namespace Aurena.Tests.Security;

/// <summary>
///     Exercises the real Windows Credential Manager, so most of this runs only on Windows and only with
///     <c>AURENA_SECRET_TESTS=1</c> set. The advapi32 layout and the CredRead/CredWrite/CredDelete
///     round-trip cannot be verified from any other host, so a green run here is the only evidence that
///     <see cref="WindowsCredentialStore" /> works.
/// </summary>
public sealed class WindowsCredentialStoreTests
{
    [WindowsSecretStoreFact]
    [SupportedOSPlatform("windows")]
    public void Round_trips_a_secret_through_windows_credential_manager()
    {
        ISecretStore store = new WindowsCredentialStore();
        var key = $"test.{Guid.NewGuid():N}";

        try
        {
            Assert.Null(store.Get(key));

            store.Set(key, "s3cr3t");
            Assert.Equal("s3cr3t", store.Get(key));

            // Replacing rather than duplicating is the property that matters: CredWrite overwrites by
            // target name, so a second Set must not leave the first secret readable.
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

    // Deleting something that was never stored is how ISecretStore clears a blanked field, so it has to be
    // a no-op rather than the ERROR_NOT_FOUND surfacing as a Win32Exception.
    [WindowsSecretStoreFact]
    [SupportedOSPlatform("windows")]
    public void Deleting_an_absent_secret_is_a_no_op()
        => new WindowsCredentialStore().Delete($"test.{Guid.NewGuid():N}");

    // Set(null/empty) means "clear", not "store an empty string" — the ISecretStore contract every caller
    // relies on when a settings field is blanked.
    [WindowsSecretStoreFact]
    [SupportedOSPlatform("windows")]
    public void Clearing_a_secret_removes_it_rather_than_storing_an_empty_value()
    {
        ISecretStore store = new WindowsCredentialStore();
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

    // A UTF-16 blob over CRED_MAX_CREDENTIAL_BLOB_SIZE is rejected by advapi32 with a bare Win32 error, so
    // the store names the limit itself rather than letting a 1,300-character paste fail cryptically.
    //
    // Runs everywhere, unlike its neighbours: the guard rejects the value before any P/Invoke, so it needs
    // no Credential Manager behind it. That matters because the Windows box runs the distribution package
    // rather than the solution — a test that can only run there is a test that runs nowhere.
    [Fact]
    [SupportedOSPlatform("windows")]
    public void Rejects_a_secret_over_the_stores_blob_limit()
    {
        ISecretStore store = new WindowsCredentialStore();

        var error = Assert.Throws<ArgumentException>(
            () => store.Set($"test.{Guid.NewGuid():N}", new string('x', 1500)));

        Assert.Contains("limit", error.Message, StringComparison.OrdinalIgnoreCase);
    }
}