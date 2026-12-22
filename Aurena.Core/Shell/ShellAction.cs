// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Shell;

/// <summary>
///     A transport action a shell mode delegates to its owning plugin (see
///     <see cref="ShellMode.DelegatesSkipNext" />). Generic so the kernel issues it without naming a plugin.
/// </summary>
public enum ShellAction
{
    SkipNext
}