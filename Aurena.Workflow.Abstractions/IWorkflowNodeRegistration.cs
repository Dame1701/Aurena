// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     A consumer's contribution of node factories to the engine's registry (§7). Each plugin (or the host)
///     registers an <see cref="IWorkflowNodeRegistration" /> in DI; the engine drains them into the registry at
///     boot, <b>before</b> launch recovery runs, so a recovered workflow's node resolves by its logical name.
///     Declarative and ordering-safe — a consumer never has to reach the registry through a post-build hook.
/// </summary>
public interface IWorkflowNodeRegistration
{
    void Register(IWorkflowNodeRegistry registry);
}
