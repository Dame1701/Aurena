// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.TypedIds;
using Avalonia.Threading;
using ReactiveUI;

namespace Aurena.UI.Common;

/// <summary>
///     The live readout for "this collection is being loudness-analysed right now", shared by every detail view
///     that offers the analysis (album tracks, retro subsongs) so the follow-the-run logic exists once rather
///     than per plugin. Owned by the detail view-model, which calls <see cref="Watch" /> with whichever
///     collection it has open; the properties then drive its footer.
///     <para>
///         <b>Why three events, not one.</b> The engine's status stream identifies workflows by id and knows
///         nothing of collections, while the loudness node's start/finish announcements name the collection but
///         carry no progress. So this latches the workflow id from a <see cref="ScopedLoudnessAnalysisStartedEvent" />
///         whose scope matches what it is watching, follows <b>that id</b> through the status stream for the
///         live message and fraction, and lets go on completion or any terminal status. That is what makes it
///         pick up a run the view did not start — launched from a grid tile before the collection was opened,
///         or recovered after a restart — while ignoring another collection's run entirely.
///     </para>
///     <para>
///         Domain-free: it compares a <see cref="SourceId" /> and an opaque scope key, both of which the
///         watching plugin supplies, so nothing here knows what an album or a retro collection is.
///     </para>
/// </summary>
public sealed class ScopedLoudnessStatusViewModel : ViewModelBase
{
    private string? _scopeKey;
    private SourceId _sourceId;
    private WorkflowId? _workflowId;

    public ScopedLoudnessStatusViewModel(IMemoryMessageBus messageBus, IDispatcher dispatcher)
        : base(dispatcher, messageBus)
    {
        SubscribeOnUi<ScopedLoudnessAnalysisStartedEvent>(OnStarted);
        SubscribeOnUi<ScopedLoudnessAnalysisCompletedEvent>(OnCompleted);
        SubscribeOnUi<WorkflowStatusChangedEvent>(e => OnWorkflowStatus(e.Status));
    }

    /// <summary>True while the watched collection has a loudness run in flight — the footer's swap signal.</summary>
    public bool IsActive
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>The run's live line — the track being measured, or a standing message before the first one.</summary>
    public string Message
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    /// <summary>The run's completion, 0..1, for the footer's bar.</summary>
    public double Progress
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>
    ///     Follow runs for this collection, forgetting whatever was being watched before — called when the
    ///     detail view opens a collection, and again when it swaps to another. A run already in flight for the
    ///     newly-watched collection is picked up on its next progress tick.
    /// </summary>
    public void Watch(SourceId sourceId, string scopeKey)
    {
        _sourceId = sourceId;
        _scopeKey = scopeKey;
        Clear();
    }

    /// <summary>Stop following anything — the detail view closed, so there is no collection on screen.</summary>
    public void Unwatch()
    {
        _scopeKey = null;
        Clear();
    }

    private void OnStarted(ScopedLoudnessAnalysisStartedEvent e)
    {
        if (!IsWatched(e.SourceId, e.ScopeKey))
        {
            return;
        }

        _workflowId = e.WorkflowId;
        IsActive = true;
        Progress = 0;
        // A standing line until the first track reports: the run is queued or spinning up, and an empty
        // readout under a hidden count would read as the footer having simply lost its caption.
        Message = "Analysing loudness…";
    }

    private void OnCompleted(ScopedLoudnessAnalysisCompletedEvent e)
    {
        if (IsWatched(e.SourceId, e.ScopeKey))
        {
            Clear();
        }
    }

    // The stream carries every workflow in the app, so this only ever acts on the latched id. A terminal
    // status is what releases a cancelled or faulted run, which never announces a completion.
    private void OnWorkflowStatus(WorkflowStatusSnapshot status)
    {
        if (_workflowId != status.Id)
        {
            return;
        }

        if (status.Status is WorkflowStatus.Completed or WorkflowStatus.Cancelled or WorkflowStatus.Faulted)
        {
            Clear();
            return;
        }

        IsActive = true;
        Progress = status.CurrentNodeFraction;
        if (!string.IsNullOrEmpty(status.Message))
        {
            Message = status.Message;
        }
    }

    private bool IsWatched(SourceId sourceId, string scopeKey) =>
        _scopeKey is not null && sourceId == _sourceId && scopeKey == _scopeKey;

    private void Clear()
    {
        _workflowId = null;
        IsActive = false;
        Progress = 0;
        Message = string.Empty;
    }
}