// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.UI.Common;

/// <summary>
///     The colour treatment of a <see cref="Badge" />.  All are outlined so they read in light and dark;
///     <see cref="Subtle" /> recedes, <see cref="Accent" /> draws the eye, <see cref="Warning" /> flags a
///     non-fatal caution in amber, and <see cref="Danger" /> flags a failure in red.
/// </summary>
public enum BadgeVariant
{
    Subtle,
    Accent,
    Warning,
    Danger
}