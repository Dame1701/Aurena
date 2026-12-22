// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Subsonic.Plugin;

// The ISecretStore keys under which the Subsonic server's password and API key are stored. Stable
// strings — changing one orphans the stored secret.
internal static class SubsonicSecretKeys
{
    public const string Password = "subsonic.password";
    public const string ApiKey = "subsonic.apikey";
}