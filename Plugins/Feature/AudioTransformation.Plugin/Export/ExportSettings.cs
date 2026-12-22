// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Export;

/// <summary>
///     Remembered choices for the export dialog, persisted across restarts (loaded from its appsettings
///     section, written back via <c>ExportSettingsChangedEvent</c>). Only the destination today: re-exporting
///     to the same drive is the common case, so the dialog opens where it last landed rather than empty.
/// </summary>
internal sealed class ExportSettings
{
    public const string SectionName = "AudioTransformation.Plugin:Export";

    /// <summary>The folder the last export was sent to, or null before the first ever export.</summary>
    public string? LastDestinationFolder { get; set; }
}