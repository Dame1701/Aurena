// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Shell;

/// <summary>
///     A capability descriptor that lets a plugin reshape the host shell (transport buttons, navigation)
///     without the kernel knowing which plugin it is. A <c>null</c> shell mode means the standard player
///     shell. Plugins derive a concrete record (e.g. a jukebox mode) and expose it from their media
///     plugin view-model; the kernel only ever reads these flags and the opaque <see cref="Id" />.
/// </summary>
public abstract record ShellMode
{
    /// <summary>Plugin-defined, opaque to the kernel; surfaced to remote clients as the mode name.</summary>
    public abstract string Id { get; }

    public virtual bool ShowBackButton => true;

    public virtual bool AllowSkipPrevious => true;

    public virtual bool AllowSkipNext => true;

    /// <summary>
    ///     When true, the transport's Next button raises a <see cref="Events.ShellActionRequestedEvent" />
    ///     for the owning plugin to handle, instead of performing an ordinary in-collection skip.
    /// </summary>
    public virtual bool DelegatesSkipNext => false;
}