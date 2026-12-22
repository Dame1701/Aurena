// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Extensibility;

/// <summary>
///     The per-pool toggle a <see cref="IPostScanContributor" /> declares for its follow-on work, so the Scan
///     tab can offer it as a job the user turns on or off for each pool — without the host ever naming the
///     feature. The tab renders one toggle per registered contributor; a plugin's absence simply removes its
///     toggle (and its follow-on), never the scan.
/// </summary>
/// <param name="Id">
///     A stable identity for the step, used as the persistence key for each pool's on/off choice. Must not
///     change once shipped (a rename orphans the stored choices). E.g. <c>"artwork"</c>.
/// </param>
/// <param name="Label">The toggle's tooltip / accessible label, e.g. "Fetch cover art after scanning".</param>
/// <param name="IconName">
///     The Phosphor glyph name the toggle shows, resolved to an icon at the UI (the name crosses this
///     abstractions boundary as a string, exactly as <c>WorkflowNodeDisplay.IconName</c> does).
/// </param>
/// <param name="DefaultOn">
///     Whether the step is on by default for a pool the user has never chosen for — mirroring the file scan's
///     default-on. A pool's stored choice, once made, overrides this.
/// </param>
public sealed record PostScanStepDescriptor(string Id, string Label, string IconName, bool DefaultOn);