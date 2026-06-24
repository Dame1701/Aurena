// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.UI.Editors;

/// <summary>
///     A view-model that contributes an expandable section to the host
///     <see cref="SettingsEditorViewModel" />. A plugin registers its section view-model
///     as an <c>ISettingsSection</c> (plus a global DataTemplate mapping it to a view) to
///     surface its settings inside the shared Settings editor without owning a top-level editor.
/// </summary>
public interface ISettingsSection
{
    /// <summary>
    ///     Called by the Settings editor each time it opens, after construction. Sections that need to
    ///     refresh live state on open (e.g. request a server's current status) do it here; sections whose
    ///     state is fully established in their constructor can leave this empty.
    /// </summary>
    void Initialise();
}
