// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Diagnostics;
using System.Runtime.Versioning;
using Aurena.Core.Security;
using Aurena.Infrastructure.Security;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aurena.Tests.Security;

/// <summary>
///     Exercises the real macOS login keychain through Security.framework, so it runs only on macOS and
///     only with <c>AURENA_SECRET_TESTS=1</c> set. The P/Invoke signatures cannot be verified from any
///     other host, so a green run here is the only evidence <see cref="MacKeychainStore" /> works.
///     Expect an access prompt the first time a given build runs these — the keychain grants silent
///     access per code signature, and an ad-hoc signature changes every build.
/// </summary>
public sealed class MacKeychainStoreTests
{
    [MacKeychainFact]
    [SupportedOSPlatform("macos")]
    public void Round_trips_a_secret_through_the_keychain()
    {
        ISecretStore store = new MacKeychainStore(NullLogger.Instance);
        var key = $"test.{Guid.NewGuid():N}";

        try
        {
            Assert.Null(store.Get(key));

            store.Set(key, "s3cr3t");
            Assert.Equal("s3cr3t", store.Get(key));

            // Set on an existing item modifies it in place rather than deleting and re-adding, so the
            // access-control list the user already granted survives. A second Set must therefore replace
            // the value without duplicating the item.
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

    [MacKeychainFact]
    [SupportedOSPlatform("macos")]
    public void Deleting_an_absent_secret_is_a_no_op()
        => new MacKeychainStore(NullLogger.Instance).Delete($"test.{Guid.NewGuid():N}");

    [MacKeychainFact]
    [SupportedOSPlatform("macos")]
    public void Clearing_a_secret_removes_it_rather_than_storing_an_empty_value()
    {
        ISecretStore store = new MacKeychainStore(NullLogger.Instance);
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

    // Security.framework takes byte lengths for its string arguments, not character counts. Every key the
    // app ships is ASCII, where the two agree — this pins the one case that would silently truncate the
    // service name and file the secret under the wrong identity.
    [MacKeychainFact]
    [SupportedOSPlatform("macos")]
    public void Round_trips_a_secret_whose_value_is_not_ascii()
    {
        ISecretStore store = new MacKeychainStore(NullLogger.Instance);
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

    [MacKeychainFact]
    [SupportedOSPlatform("macos")]
    public void Grants_access_to_an_application_that_did_not_create_the_item()
    {
        ISecretStore store = new MacKeychainStore(NullLogger.Instance);
        var key = $"test.{Guid.NewGuid():N}";

        try
        {
            store.Set(key, "s3cr3t");

            // /usr/bin/security is a different binary from the test host, so an item left with its default
            // access control would put a dialog in front of it — this call would block rather than answer.
            // A prompt-free read by a process that could never have been granted access is the only real
            // evidence the ACL was relaxed, and the only thing standing between the user and a prompt per
            // rebuild.
            using var reader = Process.Start(new ProcessStartInfo("/usr/bin/security",
                [
                    "find-generic-password",
                    "-s", SecretStoreNaming.TargetFor(key),
                    "-a", SecretStoreNaming.Account,
                    "-w"
                ])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true
            })!;

            if (!reader.WaitForExit(10_000))
            {
                reader.Kill(entireProcessTree: true);
                Assert.Fail("`security` never returned, so the keychain is prompting for access to the item.");
            }

            Assert.Equal(0, reader.ExitCode);
            Assert.Equal("s3cr3t", reader.StandardOutput.ReadToEnd().Trim());
        }
        finally
        {
            store.Delete(key);
        }
    }
}
