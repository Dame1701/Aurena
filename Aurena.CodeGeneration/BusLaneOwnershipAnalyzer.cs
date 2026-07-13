// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Aurena.CodeGeneration;

/// <summary>
///     Enforces the caller-side half of the message-bus serialization guard (see <c>docs/message-bus.md</c>,
///     "The rule for callers"). A class that subscribes to <c>IMemoryMessageBus</c> owns its mutable state
///     on its per-instance serial lane: only its handlers (and the private helpers they call) mutate that
///     state, so the writes never overlap. A <b>public</b> entry point reached from another thread — the UI,
///     the remote API, the assistant, another service — must not write that state directly; it runs off the
///     lane and can interleave with an in-flight handler (lost update) or leave the state half-written. The
///     fix is to <c>Publish</c> an event and let a handler apply the change on the lane (see
///     <c>SkipRequestedEvent</c> / <c>StopRequestedEvent</c> in <c>AudioPlayService</c>).
///     <para>
///         A member is treated as "lane-owned" only if a non-entry-point method (a handler or private
///         helper) also writes it — pure entry-point state is no one's lane concern. Writes made inside a
///         <c>lock</c> are ignored: that class opted into explicit locking instead of the lane (e.g.
///         <c>JukeboxService</c>), which is its own valid strategy. Scoped to services — ViewModels and
///         controls are the UI-threading analyzer's concern (AURUI001).
///     </para>
///     <para>
///         Limits (kept deliberately conservative to avoid false positives): only direct assignments to
///         instance fields / auto-properties are seen, not collection-mutating method calls
///         (<c>_queue.RemoveAt(...)</c>); only <c>public</c> writers are flagged, not <c>internal</c>; and
///         off-lane <i>reads</i> (a torn multi-field read) are not detected — keep such reads to a single
///         volatile field, as <c>PlayingTrackIndex</c> does.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BusLaneOwnershipAnalyzer : DiagnosticAnalyzer
{
    private const string OffLaneMutationId = "AURBUS002";

    private static readonly DiagnosticDescriptor OffLaneMutationRule = new(
        OffLaneMutationId,
        "Off-lane mutation of bus-subscriber state",
        "'{0}.{1}' is a public entry point that writes '{2}', state the subscriber's bus handlers also "
        + "write — so it runs off the serial lane and can interleave with an in-flight handler. Publish an "
        + "event and let a handler apply the change (see docs/message-bus.md).",
        "Concurrency",
        // Error, not Warning: our house analyzers gate check-in — a violation must fail the build. A write
        // that is genuinely safe (single-threaded caller) uses #pragma warning disable / [SuppressMessage].
        DiagnosticSeverity.Error,
        true,
        "A class that subscribes to IMemoryMessageBus owns its mutable state on its serial lane. A public "
        + "method reached from another thread must not mutate that state directly — it must publish an event "
        + "so a handler applies the change on the lane. See docs/message-bus.md and CLAUDE.md.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => [OffLaneMutationRule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var bus = start.Compilation.GetTypeByMetadataName("Aurena.Core.MessageBus.IMemoryMessageBus");
            if (bus is null)
            {
                // Assembly doesn't reference the bus — no subscribers to police here.
                return;
            }

            var viewModelBase = start.Compilation.GetTypeByMetadataName("Aurena.UI.ViewModelBase");
            var styledElement = start.Compilation.GetTypeByMetadataName("Avalonia.StyledElement");

            start.RegisterSymbolStartAction(
                symbolStart => AnalyzeType(symbolStart, bus, viewModelBase, styledElement),
                SymbolKind.NamedType);
        });
    }

    private static void AnalyzeType(SymbolStartAnalysisContext symbolStart, INamedTypeSymbol bus,
        INamedTypeSymbol? viewModelBase, INamedTypeSymbol? styledElement)
    {
        var type = (INamedTypeSymbol)symbolStart.Symbol;

        // Services only — a ViewModel's serialization domain is the UI thread (AURUI001), not a bus lane.
        if (DerivesFrom(type, viewModelBase) || DerivesFrom(type, styledElement))
        {
            return;
        }

        var subscribes = new SubscribeFlag();
        var handlers = new ConcurrentDictionary<ISymbol, byte>(SymbolEqualityComparer.Default);
        var writes = new ConcurrentBag<(ISymbol Member, IMethodSymbol Method, Location Location)>();

        // Detect the bus subscription and collect the method-group handlers it registers. The handler set
        // and the write set are both finished before the symbol-end action classifies them, so the (possibly
        // concurrent) fill order here doesn't matter.
        symbolStart.RegisterOperationAction(op =>
        {
            var invocation = (IInvocationOperation)op.Operation;
            if (!IsBusSubscribe(invocation.TargetMethod, bus))
            {
                return;
            }

            subscribes.Value = true;
            foreach (var arg in invocation.Arguments)
            {
                if (arg.Value is IDelegateCreationOperation { Target: IMethodReferenceOperation methodRef }
                    && SymbolEqualityComparer.Default.Equals(methodRef.Method.ContainingType, type))
                {
                    handlers[methodRef.Method] = 0;
                }
            }
        }, OperationKind.Invocation);

        symbolStart.RegisterOperationAction(
            op => RecordWrite(((ISimpleAssignmentOperation)op.Operation).Target, op, type, writes),
            OperationKind.SimpleAssignment);
        symbolStart.RegisterOperationAction(
            op => RecordWrite(((ICompoundAssignmentOperation)op.Operation).Target, op, type, writes),
            OperationKind.CompoundAssignment);
        symbolStart.RegisterOperationAction(
            op => RecordWrite(((IIncrementOrDecrementOperation)op.Operation).Target, op, type, writes),
            OperationKind.Increment, OperationKind.Decrement);

        symbolStart.RegisterSymbolEndAction(end =>
        {
            if (!subscribes.Value)
            {
                return;
            }

            // A member is lane-owned if any non-entry-point method (a handler or a private helper) writes it.
            var laneOwned = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
            foreach (var write in writes)
            {
                if (!IsEntryPoint(write.Method, handlers))
                {
                    laneOwned.Add(write.Member);
                }
            }

            foreach (var write in writes)
            {
                if (IsEntryPoint(write.Method, handlers) && laneOwned.Contains(write.Member))
                {
                    end.ReportDiagnostic(Diagnostic.Create(
                        OffLaneMutationRule, write.Location, type.Name, write.Method.Name, write.Member.Name));
                }
            }
        });
    }

    private static void RecordWrite(IOperation target, OperationAnalysisContext op, INamedTypeSymbol type,
        ConcurrentBag<(ISymbol Member, IMethodSymbol Method, Location Location)> writes)
    {
        if (LaneMember(target, type) is not { } member
            || op.ContainingSymbol is not IMethodSymbol method
            || IsInsideLock(target))
        {
            return;
        }

        writes.Add((member, method, target.Syntax.GetLocation()));
    }

    // The instance field / auto-property of `type` being assigned, or null. A backing field is remapped to
    // its property so the property is named in the diagnostic; a property with a hand-written setter is
    // skipped (its setter encapsulates whatever synchronisation it needs). Static members and writes through
    // another object are not this type's lane state.
    private static ISymbol? LaneMember(IOperation target, INamedTypeSymbol type)
    {
        switch (target)
        {
            case IFieldReferenceOperation { Field: { IsStatic: false } field, Instance: IInstanceReferenceOperation }
                when SymbolEqualityComparer.Default.Equals(field.ContainingType, type):
                return field.AssociatedSymbol as IPropertySymbol ?? (ISymbol)field;

            case IPropertyReferenceOperation { Property: { IsStatic: false } prop, Instance: IInstanceReferenceOperation }
                when SymbolEqualityComparer.Default.Equals(prop.ContainingType, type) && IsAutoProperty(prop):
                return prop;

            default:
                return null;
        }
    }

    // A public method reached from off the lane. Handlers, constructors/finalizers and lambdas/local
    // functions are lane surface; so is anything less visible than public (kept conservative — internal
    // writers are murkier, e.g. test-visibility seams, and not worth the false positives).
    private static bool IsEntryPoint(IMethodSymbol method, ConcurrentDictionary<ISymbol, byte> handlers)
    {
        if (handlers.ContainsKey(method))
        {
            return false;
        }

        return method.MethodKind switch
        {
            MethodKind.Constructor or MethodKind.StaticConstructor or MethodKind.Destructor => false,
            MethodKind.LambdaMethod or MethodKind.AnonymousFunction or MethodKind.LocalFunction => false,
            _ => method.DeclaredAccessibility == Accessibility.Public
        };
    }

    private static bool IsAutoProperty(IPropertySymbol property)
        => property.ContainingType.GetMembers()
            .OfType<IFieldSymbol>()
            .Any(f => SymbolEqualityComparer.Default.Equals(f.AssociatedSymbol, property));

    // A write lexically inside a lock is explicitly synchronised — the class opted into its own lock rather
    // than the bus lane, so it is not this rule's concern. Stop at a lambda/local-function boundary: a lock
    // in the enclosing method does not hold across deferred execution.
    private static bool IsInsideLock(IOperation operation)
    {
        for (var p = operation.Parent; p is not null; p = p.Parent)
        {
            switch (p)
            {
                case ILockOperation:
                    return true;
                case IAnonymousFunctionOperation or ILocalFunctionOperation:
                    return false;
            }
        }

        return false;
    }

    private static bool IsBusSubscribe(IMethodSymbol method, INamedTypeSymbol bus)
        => method.Name.StartsWith("Subscribe", System.StringComparison.Ordinal)
           && SymbolEqualityComparer.Default.Equals(method.ContainingType, bus);

    private static bool DerivesFrom(INamedTypeSymbol type, INamedTypeSymbol? baseType)
    {
        if (baseType is null)
        {
            return false;
        }

        for (var t = (INamedTypeSymbol?)type; t is not null; t = t.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(t, baseType))
            {
                return true;
            }
        }

        return false;
    }

    // Mutable box so the (possibly concurrent) invocation action can flip the flag and the symbol-end
    // action reads it after all operation actions have completed.
    private sealed class SubscribeFlag
    {
        public volatile bool Value;
    }
}
