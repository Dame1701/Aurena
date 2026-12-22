// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.UI.Editors;

/// <summary>
///     One row in a networked settings section's connection-check list: a labelled pass/fail result with a
///     short detail string. Public so plugin-hosted sections (Remote Web, Subsonic, Assistant) can report
///     their own checks through the shared <see cref="NetworkedSettingsSectionViewModel" /> and
///     <c>ConnectionChecksPanel</c>.
/// </summary>
public sealed class VerificationCheck(string label, bool passed, string detail)
{
    public string Label { get; } = label;
    public bool Passed { get; } = passed;
    public string Detail { get; } = detail;
}