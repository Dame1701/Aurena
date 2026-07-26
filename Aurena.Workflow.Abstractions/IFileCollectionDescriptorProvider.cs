// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.Workflow.Abstractions;

/// <summary>
///     Supplies an <see cref="IFileCollectionDescriptor" /> to the generic file-copy node, keyed by a logical
///     name (§6/§7). A plugin registers one per relocation kind (Album registers "album-relocate"); the engine
///     collects them (like <see cref="IWorkflowNodeRegistration" />) and the copy node — whose params carry a
///     descriptor key + an opaque JSON payload — finds the matching provider and asks it to build the
///     descriptor for that payload. This keeps the copy node domain-agnostic: it never references a plugin type.
/// </summary>
public interface IFileCollectionDescriptorProvider
{
    /// <summary>The logical key the copy node's parameters name this provider by (e.g. "album-relocate").</summary>
    string Key { get; }

    /// <summary>Build the descriptor for one copy job from its opaque, provider-defined JSON payload.</summary>
    IFileCollectionDescriptor Create(string payloadJson);
}
