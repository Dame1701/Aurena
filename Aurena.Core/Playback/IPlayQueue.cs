// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Playback;

/// <summary>
///     The user's editable "Up Next" queue: tracks explicitly asked to play <em>next</em> (jump the queue) or
///     to be <em>added</em> (appended), which drain before the active collection resumes where it would have
///     been. A permanent, transparent decorator over the everyday play-mode navigator — usually empty, and
///     while empty playback behaves exactly as if it were not there (the golden invariant).
///     <para>
///         Distinct from the Jukebox, which is a take-over mode that installs a navigator <em>override</em>.
///         The queue lives inside the mode-navigator resolution, so a Jukebox clear-override lands back on the
///         queue-aware path. It is host-level (Albums / Playlists / Retro all feed it), so it is a Core
///         contract with an <c>Aurena.Audio</c> implementation, not a plugin.
///     </para>
///     Public because the audio service (out of assembly) resolves it to install the queue decorator; the
///     ordered state and the frozen context-resume cursor live behind this contract.
/// </summary>
public interface IPlayQueue
{
    /// <summary>
    ///     Whether the queue currently holds entries to drain before the active collection resumes. When
    ///     <c>false</c> the queue decorator delegates every navigator call straight through to the inner
    ///     play-mode navigator — playback is byte-identical to having no queue at all.
    /// </summary>
    bool HasEntries { get; }

    /// <summary>
    ///     The current queued entries, head first, as an immutable display snapshot — so a UI panel can seed
    ///     itself on construction (it then tracks <see cref="Events.PlayQueueChangedEvent" /> for updates).
    ///     Published through a single volatile reference, so this cross-thread read is lock-free and coherent.
    /// </summary>
    IReadOnlyList<PlayQueueEntrySnapshot> CurrentEntries { get; }
}