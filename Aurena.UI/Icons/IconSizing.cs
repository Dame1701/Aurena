// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.UI.Icons;

// Named icon sizes used app-wide. AppIcon.Size selects one; the pixel dimension AND the default
// Phosphor weight for each size are defined ONCE in the `common|AppIcon[Size=…]` styles in
// Aurena.UI/Themes/Controls/AppIcon.axaml. The ~18 ad-hoc pixel sizes the views used to carry are snapped
// onto this scale.
public enum IconSize
{
    ExtraSmall,
    Small,
    Medium,
    Large,
    ExtraLarge,
    Huge
}

// Phosphor stroke weight. Thin is the default; the per-size styles set it per IconSize and an
// explicit AppIcon.Weight overrides for a single instance. Duotone is intentionally omitted
// (not present for every glyph).
public enum PhosphorWeight
{
    Thin,
    Light,
    Regular,
    Bold,
    Fill
}