// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reflection;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Workflow.Execution;

/// <summary>
///     Populates the node registry at boot by <b>reflection</b> — the single, unified way nodes reach the engine
///     (there is no per-node registration to write or forget). It scans the supplied assemblies for concrete
///     <see cref="WorkflowNode{TIdentity,TParameters}" /> types, reads each one's stable name and display off a
///     freshly-built <see cref="NodeIdentity" /> (trivial and dependency-free — the node itself, with its DI
///     collaborators, is never constructed here), and registers <c>name → factory</c>, where the factory builds
///     the node from the executor's per-workflow scope via <see cref="ActivatorUtilities" />.
///     <para>
///         Only the identity's string is ever persisted or matched, so a node moving namespace or assembly, or a
///         class being renamed, changes nothing. A duplicate name across two nodes is a boot-time fault (the
///         registry throws), which is the intended fail-fast.
///     </para>
/// </summary>
internal sealed class WorkflowNodeDiscovery(
    Func<IEnumerable<Assembly>> assemblies,
    ILogger<WorkflowNodeDiscovery> logger)
{
    private static readonly string AbstractionsName = typeof(NodeIdentity).Assembly.GetName().Name!;

    public void PopulateInto(WorkflowNodeRegistry registry)
    {
        var count = 0;
        foreach (var nodeType in DiscoverNodeTypes())
        {
            var identity = IdentityOf(nodeType);
            registry.Register(
                identity.Value,
                identity.Display,
                // Read off the type, never an instance — a node that must not resume must not be built (§19.3).
                resumesAfterRestart: !typeof(INonResumableAfterRestart).IsAssignableFrom(nodeType),
                sp => (IWorkflowNode)ActivatorUtilities.CreateInstance(sp, nodeType));
            logger.LogDebug("Discovered workflow node '{Name}' ({Type})", identity.Value, nodeType.FullName);
            count++;
        }

        logger.LogInformation("Discovered {Count} workflow node(s)", count);
    }

    private IEnumerable<Type> DiscoverNodeTypes()
    {
        // Only assemblies that reference the abstractions (or the abstractions itself) can define a node — this
        // keeps the scan off the framework/vendored assemblies and their load quirks.
        foreach (var assembly in assemblies().Distinct().Where(References))
        {
            foreach (var type in SafeGetTypes(assembly))
            {
                if (type is { IsAbstract: false, IsClass: true }
                    && typeof(IWorkflowNode).IsAssignableFrom(type)
                    && NodeBase(type) is not null)
                {
                    yield return type;
                }
            }
        }
    }

    private static bool References(Assembly assembly) =>
        assembly.GetName().Name == AbstractionsName
        || assembly.GetReferencedAssemblies().Any(r => r.Name == AbstractionsName);

    private IEnumerable<Type> SafeGetTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            // A missing transitive dependency in one assembly must not abort discovery of the rest.
            logger.LogWarning(ex, "Could not fully load types from {Assembly}; skipping the unloadable ones", assembly.GetName().Name);
            return ex.Types.Where(t => t is not null)!;
        }
    }

    private static NodeIdentity IdentityOf(Type nodeType)
    {
        var identityType = NodeBase(nodeType)!.GetGenericArguments()[0];
        // nonPublic: an identity may be internal to its plugin; it is a trivial value object, so building it is free.
        return (NodeIdentity)Activator.CreateInstance(identityType, nonPublic: true)!;
    }

    // The WorkflowNode<TIdentity,TParameters> in a type's hierarchy — its first generic argument is the identity.
    private static Type? NodeBase(Type type)
    {
        for (var t = type.BaseType; t is not null; t = t.BaseType)
        {
            if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(WorkflowNode<,>))
            {
                return t;
            }
        }

        return null;
    }
}
