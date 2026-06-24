// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Core.Shell;

/// <summary>
///     A transport action a shell mode delegates to its owning plugin (see
///     <see cref="ShellMode.DelegatesSkipNext" />). Generic so the kernel issues it without naming a plugin.
/// </summary>
public enum ShellAction
{
    SkipNext
}
