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
///     The Linux fallback used when the session has no keyring. Runs against a temporary directory rather
///     than <c>AurenaPaths.SecretsDirectory</c>, so a test run never touches the user's own secrets.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class PlaintextSecretStoreTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), $"aurena-secrets-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    [LinuxFact]
    public void Round_trips_a_secret()
    {
        ISecretStore store = new PlaintextSecretStore(_directory);

        Assert.Null(store.Get("smtp.password"));

        store.Set("smtp.password", "s3cr3t");
        Assert.Equal("s3cr3t", store.Get("smtp.password"));

        store.Set("smtp.password", "r0tated");
        Assert.Equal("r0tated", store.Get("smtp.password"));

        store.Delete("smtp.password");
        Assert.Null(store.Get("smtp.password"));
    }

    [LinuxFact]
    public void Clearing_a_secret_removes_it_rather_than_storing_an_empty_value()
    {
        ISecretStore store = new PlaintextSecretStore(_directory);

        store.Set("smtp.password", "s3cr3t");
        store.Set("smtp.password", null);

        Assert.Null(store.Get("smtp.password"));
        Assert.Empty(Directory.GetFiles(_directory));
    }

    // The directory only exists after a first write, and File.Delete throws on a missing directory rather
    // than tolerating it — so blanking a settings field on a fresh install takes exactly this path.
    [LinuxFact]
    public void Deleting_an_absent_secret_is_a_no_op()
        => new PlaintextSecretStore(_directory).Delete("never.stored");

    // The file mode is the only thing protecting an unencrypted secret, so it is the security boundary
    // rather than a detail — and it must hold from the moment the file exists, not once writing finishes.
    [LinuxFact]
    public void Writes_the_secret_owner_only()
    {
        new PlaintextSecretStore(_directory).Set("smtp.password", "s3cr3t");

        var file = Assert.Single(Directory.GetFiles(_directory));

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
            File.GetUnixFileMode(_directory));
    }

    // A key is an ordinary string by contract. One carrying a separator must not be able to write outside
    // the secrets directory — the reason the key is escaped rather than pasted into the path.
    [LinuxTheory]
    [InlineData("../../escaped")]
    [InlineData("nested/key")]
    [InlineData("/absolute/key")]
    public void Keeps_a_key_containing_a_separator_inside_the_secrets_directory(string key)
    {
        ISecretStore store = new PlaintextSecretStore(_directory);

        store.Set(key, "s3cr3t");

        var file = Assert.Single(Directory.GetFiles(_directory));
        Assert.Equal(_directory, Path.GetDirectoryName(file));
        Assert.Equal("s3cr3t", store.Get(key));
    }
}