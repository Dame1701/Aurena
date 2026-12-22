// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Shell;

namespace Jukebox.Plugin.Jukebox;

// The shell mode the Jukebox imposes while its tab is active: a forward-only queue, so no back button or
// previous, and Next is delegated to the jukebox (advance the queue) and only offered when a next item
// exists. The kernel reshapes the transport purely from these flags + the opaque ModeId.
internal sealed record JukeboxShellMode(bool HasQueueNext) : ShellMode
{
    public const string ModeId = "jukebox";

    public override string Id => ModeId;

    public override bool ShowBackButton => false;

    public override bool AllowSkipPrevious => false;

    public override bool AllowSkipNext => HasQueueNext;

    public override bool DelegatesSkipNext => true;
}