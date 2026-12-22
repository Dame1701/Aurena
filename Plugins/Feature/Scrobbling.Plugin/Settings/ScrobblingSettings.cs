// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Scrobbling.Plugin.Settings;

/// <summary>
///     Persisted scrobbling configuration, bound from the <c>Scrobbling.Plugin</c> section of
///     appsettings.json. Each service is enabled independently; a listen goes to every enabled + connected
///     service. Credentials are stored in the clear, consistent with the existing precedent for
///     <c>RemoteWebSettings.CertificatePassword</c> — a LAN-local single-user config file is the trust
///     boundary, not the store.
/// </summary>
internal sealed class ScrobblingSettings
{
    public const string SectionName = "Scrobbling.Plugin";

    public const string DefaultApiRoot = "https://api.listenbrainz.org";

    // ── ListenBrainz ──
    public bool ListenBrainzEnabled { get; set; }

    /// <summary>ListenBrainz user token (from the user's listenbrainz.org profile settings page).</summary>
    public string? ListenBrainzToken { get; set; }

    /// <summary>API root, overridable for self-hosted ListenBrainz instances.</summary>
    public string ListenBrainzApiRoot { get; set; } = DefaultApiRoot;

    // ── Last.fm ──
    public bool LastFmEnabled { get; set; }

    /// <summary>Per-user Last.fm session key from the auth handshake (never a password).</summary>
    public string? LastFmSessionKey { get; set; }

    /// <summary>The connected Last.fm account name, for display.</summary>
    public string? LastFmUsername { get; set; }
}