// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Media;

namespace Aurena.UI.Editors;

/// <summary>
///     Loads user skin packs and applies their appearance (palette colours, bundled fonts, transport
///     position) live, mirroring <see cref="IAccentColourService" />. "Default" (or null) means the
///     built-in appearance with no skin layered on top.
/// </summary>
public interface ISkinService
{
    /// <summary>Skin display names for the picker, always led by "Default".</summary>
    IReadOnlyList<string> AvailableSkins { get; }

    /// <summary>The applied skin's name, or null when the built-in default is active.</summary>
    string? ActiveSkinName { get; }

    /// <summary>True when the active skin docks the transport to the top instead of the bottom.</summary>
    bool TransportAtTop { get; }

    /// <summary>True when the active skin places the editor panel on the right instead of the left.</summary>
    bool EditorOnRight { get; }

    /// <summary>The active skin's collapsed editor-rail width in px, or null when it specifies none.</summary>
    double? CollapsedEditorWidth { get; }

    /// <summary>The active skin's suggested UI zoom multiplier (1.0 when it specifies none).</summary>
    double SkinUiScale { get; }

    /// <summary>The active skin's accent colour, or null when it supplies none — the source for "Skin" accent mode.</summary>
    Color? SkinAccent { get; }

    /// <summary>True when the active skin is designed for the light theme variant (always true when it lists no modes).</summary>
    bool SkinSupportsLight { get; }

    /// <summary>True when the active skin is designed for the dark theme variant (always true when it lists no modes).</summary>
    bool SkinSupportsDark { get; }

    /// <summary>The last skin-load failure (malformed or missing manifest), or null when the active skin loaded cleanly.</summary>
    SkinLoadError? LastError { get; }

    /// <summary>Raised after a skin is applied, so layout-dependent consumers can refresh.</summary>
    event EventHandler? SkinChanged;

    /// <summary>Raised when the skins folder gains or loses a skin (e.g. a folder was dropped in while running).</summary>
    event EventHandler? AvailableSkinsChanged;

    /// <summary>Applies the named skin live; null or "Default" restores the built-in appearance.</summary>
    void Apply(string? skinName);

    /// <summary>
    ///     Re-applies the active skin's colour overrides on top of a freshly-set accent, so overrides
    ///     written as the literal "accent" track the live accent colour. Called after every accent change.
    /// </summary>
    void ReapplyOverlay(Color accent);

    /// <summary>Re-scans the skins folder so newly added files appear in <see cref="AvailableSkins" />.</summary>
    void RefreshAvailableSkins();

    /// <summary>
    ///     Re-scans the skins folder and re-applies the active skin from disk, so added, removed and edited skins
    ///     show without a restart. Raises <see cref="AvailableSkinsChanged" />. Call on the UI thread.
    /// </summary>
    void Rescan();

    /// <summary>
    ///     Restores the built-in skins to their shipped state — repairing edited or broken bundled skins —
    ///     leaving user-authored skins untouched, then refreshes the picker and re-applies the active skin if
    ///     it was one of those restored. Returns the number of built-in skins restored.
    /// </summary>
    int ResetBundledSkins();

    /// <summary>
    ///     Turns live reload on or off for this session (an authoring aid, off by default and not persisted).
    ///     While on, the skins folder is watched and edits re-apply the active skin automatically.
    /// </summary>
    void SetLiveReloadEnabled(bool enabled);
}