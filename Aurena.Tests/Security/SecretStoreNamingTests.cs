// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Security;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Security;

namespace Aurena.Tests.Security;

/// <summary>
///     The regression these pin: Git Credential Manager's Windows store derived its target name via
///     <c>new Uri(service, UriKind.Absolute)</c> — correct for GCM, whose service is a git remote
///     (<c>https://github.com</c>), and fatal for Aurena, whose keys are bare dotted strings. Every
///     <see cref="ISecretStore" /> call on Windows threw <see cref="UriFormatException" /> before it
///     reached the OS, including the probe that decides whether a store is usable at all — so Windows
///     silently fell back to in-memory secrets on every run, with or without git installed.
///     The naming policy must therefore take a key exactly as given, and these hold it to that against
///     the real key shapes the app persists.
/// </summary>
public sealed class SecretStoreNamingTests
{
    public static TheoryData<string> PersistedKeyShapes() =>
    [
        SecretKeys.Smtp.Password,
        PoolSecretKeys.Password(MediaPoolId.Generate()),
        "subsonic.password",
        "subsonic.apikey",
        "podcast.apisecret",
        "acoustid.apikey"
    ];

    // A bare dotted key is not a URI. Parsing one as an absolute URI is what broke Windows.
    [Theory]
    [MemberData(nameof(PersistedKeyShapes))]
    public void Names_a_target_for_every_key_shape_the_app_persists(string key)
        => Assert.Equal($"aurena:{key}", SecretStoreNaming.TargetFor(key));

    // The namespace is what keeps Aurena's entries out of git's own in the same OS store, so it is
    // part of the contract rather than decoration.
    [Fact]
    public void Namespaces_the_target_so_it_cannot_collide_with_another_apps_entry()
        => Assert.StartsWith("aurena:", SecretStoreNaming.TargetFor("smtp.password"), StringComparison.Ordinal);

    // Pinned because the stored identifier is persisted state: changing it orphans every saved secret
    // on machines that already have one, which is a silent data loss rather than a visible failure.
    [Fact]
    public void Keys_the_account_slot_to_a_fixed_marker()
        => Assert.Equal("aurena", SecretStoreNaming.Account);
}