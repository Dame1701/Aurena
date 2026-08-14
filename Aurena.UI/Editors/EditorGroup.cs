// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.UI.Editors;

/// <summary>
///     A cluster of related settings editors at the bottom of the editor strip. The host renders a small gap
///     between clusters purely as a visual aid — the enum's declared order is the top-to-bottom cluster order.
///     An editor declares its own cluster (the host never names one), so a plugin editor slots in generically.
/// </summary>
public enum EditorGroup
{
    /// <summary>Your collection and where its files live: Library, Media Pools, Encoding Profiles.</summary>
    Collection,

    /// <summary>How audio plays and how the app looks: Audio Processing, Themes.</summary>
    Presentation,

    /// <summary>Servers, AI and app-level plumbing — the catch-all default, so it sorts last.</summary>
    Services
}
