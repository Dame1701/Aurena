// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Workflow.Abstractions;

/// <summary>
///     A node's stable, refactor-proof identity: the <b>logical name</b> persisted for it (never a CLR type
///     name — so a node can move namespace or assembly freely) together with how it presents on the Workflows
///     tab. Exactly one trivial, dependency-free subclass exists per node kind, living beside the node it names:
///     <code>internal sealed class ArtworkScanNodeIdentity() : NodeIdentity("artwork-scan", new("Fetch artwork", …));</code>
///     <para>
///         This is what makes the pattern <b>foolproof by construction</b>: the base has no parameterless
///         constructor, so a subclass <i>cannot</i> exist without supplying a name, and
///         <see cref="WorkflowNode{TIdentity,TParameters}" />
///         requires one, so a node cannot exist without an identity. There is nothing to keep in sync and nothing
///         to forget — the name is defined in exactly one place.
///     </para>
///     <para>
///         The engine discovers nodes by reflection and reads this off a freshly-constructed identity (never off
///         the node, which carries DI dependencies), so an identity is deliberately cheap and side-effect-free.
///     </para>
/// </summary>
public abstract class NodeIdentity
{
    protected NodeIdentity(string value, WorkflowNodeDisplay display)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        Value = value;
        Display = display;
    }

    /// <summary>The stable logical name persisted for the node and matched when a persisted workflow resolves it.</summary>
    public string Value { get; }

    /// <summary>How the node presents on the Workflows tab (label, description, icon).</summary>
    public WorkflowNodeDisplay Display { get; }
}