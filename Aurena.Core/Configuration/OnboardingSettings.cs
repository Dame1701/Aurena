// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Configuration;

// Tracks whether first-run onboarding has run its course. The wizard shows only on a genuine first run —
// zero media pools AND this flag still false — so once it is set (the user finished or skipped the tour, or
// a media pool exists by any route) the wizard never reappears, even if every pool is later removed.
// Persisted in appsettings.json (not the SQLite datastore) so it is independent of a library backup/restore
// and a user can clear the "Onboarding" section to replay the tour. Kept current by
// OnboardingCompletionCoordinator; broadcast as OnboardingSettingsChangedEvent.
public class OnboardingSettings
{
    public const string SectionName = "Onboarding";

    /// <summary>
    ///     True once onboarding is done — set when the user finishes or skips the tour, or the first time a
    ///     media pool exists. The first-run trigger only offers the wizard while this is false.
    /// </summary>
    public bool Completed { get; set; }
}