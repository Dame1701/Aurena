// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.UI.Editors;

/// <summary>
///     Marker for a view-model that contributes an expandable section to the host
///     <see cref="SettingsEditorViewModel" />. A plugin registers its section view-model
///     as an <c>ISettingsSection</c> (plus a global DataTemplate mapping it to a view) to
///     surface its settings inside the shared Settings editor without owning a top-level editor.
/// </summary>
public interface ISettingsSection;
