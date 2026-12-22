// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Scrobbling.Plugin.Settings;

namespace Scrobbling.Plugin.Scrobbling;

/// <summary>
///     The live scrobbling configuration the running services read on every play/flush, one slice per
///     service. Seeded from the bound <see cref="ScrobblingSettings" /> at startup and updated in place when
///     the user applies settings changes (see the settings view-model), so the tracker, queue and flush loop
///     always see the current state without being rebuilt. Fields are simple reference/value reads (atomic
///     in the CLR), written from the settings lane and read from the play/flush lanes.
/// </summary>
internal sealed class ScrobbleConfigState
{
    public ScrobbleConfigState(ScrobblingSettings settings)
    {
        Apply(settings.ListenBrainzEnabled, settings.ListenBrainzToken, settings.ListenBrainzApiRoot,
            settings.LastFmEnabled, settings.LastFmSessionKey, settings.LastFmUsername);
    }

    // ── ListenBrainz ──
    public bool ListenBrainzEnabled { get; private set; }
    public string? ListenBrainzToken { get; private set; }
    public string ListenBrainzApiRoot { get; private set; } = ScrobblingSettings.DefaultApiRoot;

    /// <summary>On + has a token — the gate the tracker/flush check before touching ListenBrainz.</summary>
    public bool ListenBrainzActive => ListenBrainzEnabled && !string.IsNullOrWhiteSpace(ListenBrainzToken);

    // ── Last.fm ──
    public bool LastFmEnabled { get; private set; }
    public string? LastFmSessionKey { get; private set; }
    public string? LastFmUsername { get; private set; }

    /// <summary>On + connected (has a session key).</summary>
    public bool LastFmActive => LastFmEnabled && !string.IsNullOrWhiteSpace(LastFmSessionKey);

    /// <summary>Any destination is ready to receive — the gate for capturing/enqueuing a listen at all.</summary>
    public bool AnyActive => ListenBrainzActive || LastFmActive;

    public void Apply(bool listenBrainzEnabled, string? listenBrainzToken, string? listenBrainzApiRoot,
        bool lastFmEnabled, string? lastFmSessionKey, string? lastFmUsername)
    {
        ListenBrainzEnabled = listenBrainzEnabled;
        ListenBrainzToken = Trimmed(listenBrainzToken);
        ListenBrainzApiRoot = string.IsNullOrWhiteSpace(listenBrainzApiRoot)
            ? ScrobblingSettings.DefaultApiRoot
            : listenBrainzApiRoot.Trim();

        LastFmEnabled = lastFmEnabled;
        LastFmSessionKey = Trimmed(lastFmSessionKey);
        LastFmUsername = Trimmed(lastFmUsername);
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}