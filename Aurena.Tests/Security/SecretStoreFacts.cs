// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Tests.Security;

// The secret stores are per-platform native interop, so most of their tests can only run on one OS — and
// the ones that touch a real credential store are opt-in on top of that, because they write to (and delete
// from) the machine the suite is running on.
//
// These skip rather than silently pass. A store's interop is only ever proven by a green run on its own
// platform, so a run that could not cover something has to say so: a suite that reports 'passed' on Linux
// for the Windows store would be claiming evidence nobody has.

/// <summary>
///     Requires <c>AURENA_SECRET_TESTS=1</c>. For anything that writes to the machine's real store.
/// </summary>
internal static class RealSecretStore
{
    internal const string OptIn = "AURENA_SECRET_TESTS";

    internal static string? SkipUnlessOptedIn()
        => Environment.GetEnvironmentVariable(OptIn) == "1"
            ? null
            : $"touches the real OS credential store — set {OptIn}=1 to run";
}

/// <summary>
///     Windows Credential Manager through advapi32, against the machine's real store.
/// </summary>
public sealed class WindowsSecretStoreFactAttribute : FactAttribute
{
    public WindowsSecretStoreFactAttribute()
    {
        Skip = OperatingSystem.IsWindows()
            ? RealSecretStore.SkipUnlessOptedIn()
            : "exercises Windows Credential Manager through advapi32";
    }
}

/// <summary>
///     The freedesktop Secret Service through libsecret, against the session's real keyring.
/// </summary>
public sealed class SecretServiceFactAttribute : FactAttribute
{
    public SecretServiceFactAttribute()
    {
        Skip = OperatingSystem.IsLinux()
            ? RealSecretStore.SkipUnlessOptedIn()
            : "exercises the freedesktop Secret Service through libsecret";
    }
}

/// <summary>
///     The macOS keychain through Security.framework, against the machine's real login keychain.
/// </summary>
public sealed class MacKeychainFactAttribute : FactAttribute
{
    public MacKeychainFactAttribute()
    {
        Skip = OperatingSystem.IsMacOS()
            ? RealSecretStore.SkipUnlessOptedIn()
            : "exercises the macOS keychain through Security.framework";
    }
}

/// <summary>
///     Linux-only behaviour that needs no credential store — the plaintext fallback and its Unix file
///     modes, which have no meaning elsewhere.
/// </summary>
public sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip = "the plaintext fallback and its Unix file modes are Linux-only";
        }
    }
}

/// <inheritdoc cref="LinuxFactAttribute" />
public sealed class LinuxTheoryAttribute : TheoryAttribute
{
    public LinuxTheoryAttribute()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip = "the plaintext fallback and its Unix file modes are Linux-only";
        }
    }
}