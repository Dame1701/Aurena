// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Aurena.CodeGeneration;

/// <summary>
///     Enforces the message-bus serialization guard (see <c>docs/message-bus.md</c>). A class that
///     subscribes to <c>IMemoryMessageBus</c> gets a per-instance serial queue: its handlers observe
///     events one at a time and never overlap, which lets a stateful subscriber run a read-modify-write
///     <b>without its own lock</b>. That guard only covers work that runs inline inside an awaited
///     handler. Fire-and-forget async (<c>_ = XxxAsync()</c>, a bare unawaited <c>Task</c>-returning
///     statement, <c>_ = Task.Run(...)</c>) or an <c>async void</c> method escapes the queue and can run
///     concurrently with the handlers that mutate the same state — reintroducing the exact race the bus
///     was trusting to prevent. The fix is almost always to <c>Publish</c> an event so the work rides the
///     lane (see <c>PreloadNextRequestedEvent</c> in <c>AudioPlayService</c>).
///     <para>
///         Scoped to services: types deriving from <c>ViewModelBase</c> or an Avalonia
///         <c>StyledElement</c> are excluded — their fire-and-forget is dispatcher-confined and policed by
///         the UI-threading analyzer (AURUI001) instead.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BusSerializationGuardAnalyzer : DiagnosticAnalyzer
{
    public const string FireAndForgetInSubscriberId = "AURBUS001";

    private static readonly DiagnosticDescriptor FireAndForgetRule = new(
        FireAndForgetInSubscriberId,
        "Fire-and-forget work in a bus subscriber escapes its serial queue",
        "'{0}' subscribes to IMemoryMessageBus but starts {1} — this escapes the subscriber's serial "
        + "queue and can race the bus handlers that mutate the same state. Publish an event so the work "
        + "rides the lane (see docs/message-bus.md).",
        "Concurrency",
        // Error, not Warning: our house analyzers gate check-in — a violation must fail the build, not
        // ride along in it. Justified exceptions use #pragma warning disable / [SuppressMessage].
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        "A class that subscribes to IMemoryMessageBus relies on the bus to serialize its handlers so it "
        + "can mutate state without a lock. Fire-and-forget async and async void run off that serial "
        + "queue and defeat the guard. See docs/message-bus.md and the message-bus-serialization-guard skill.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(FireAndForgetRule);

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

            // Optional: absent in non-UI assemblies (e.g. Aurena.Audio), which have no ViewModels anyway.
            var viewModelBase = start.Compilation.GetTypeByMetadataName("Aurena.UI.ViewModelBase");
            var styledElement = start.Compilation.GetTypeByMetadataName("Avalonia.StyledElement");

            var awaitableTypes = new[]
                {
                    start.Compilation.GetTypeByMetadataName("System.Threading.Tasks.Task"),
                    start.Compilation.GetTypeByMetadataName("System.Threading.Tasks.Task`1"),
                    start.Compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask"),
                    start.Compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask`1")
                }
                .Where(t => t is not null)
                .ToImmutableArray();

            start.RegisterSymbolStartAction(
                symbolStart => AnalyzeType(symbolStart, bus, viewModelBase, styledElement, awaitableTypes),
                SymbolKind.NamedType);
        });
    }

    private static void AnalyzeType(SymbolStartAnalysisContext symbolStart, INamedTypeSymbol bus,
        INamedTypeSymbol? viewModelBase, INamedTypeSymbol? styledElement,
        ImmutableArray<INamedTypeSymbol?> awaitableTypes)
    {
        var type = (INamedTypeSymbol)symbolStart.Symbol;

        // Services only: a ViewModel's or a control's fire-and-forget is dispatcher-confined and the
        // UI-threading analyzer's concern, not this guard's.
        if (DerivesFrom(type, viewModelBase) || DerivesFrom(type, styledElement))
        {
            return;
        }

        var subscribes = new SubscribeFlag();
        var candidates = new ConcurrentBag<(Location Location, string What)>();

        symbolStart.RegisterOperationAction(op =>
        {
            var invocation = (IInvocationOperation)op.Operation;
            if (IsBusSubscribe(invocation.TargetMethod, bus))
            {
                subscribes.Value = true;
            }
        }, OperationKind.Invocation);

        // `_ = XxxAsync();` / `_ = Task.Run(...);` — a discarded awaitable. `_ = await X` is awaited (the
        // discarded value is the await *result*), so exclude it.
        symbolStart.RegisterOperationAction(op =>
        {
            var assignment = (ISimpleAssignmentOperation)op.Operation;
            if (assignment.Target is IDiscardOperation
                && assignment.Value is not IAwaitOperation
                && IsAwaitable(assignment.Value.Type, awaitableTypes))
            {
                candidates.Add((assignment.Syntax.GetLocation(), "fire-and-forget async work (a discarded Task)"));
            }
        }, OperationKind.SimpleAssignment);

        // `XxxAsync();` as a bare statement — an unawaited awaitable. Exclude discard assignments (handled
        // above) and awaited expressions: `await WhenAny(...)` yields a Task but is properly awaited.
        symbolStart.RegisterOperationAction(op =>
        {
            var statement = (IExpressionStatementOperation)op.Operation;
            if (statement.Operation is not ISimpleAssignmentOperation and not IAwaitOperation
                && IsAwaitable(statement.Operation.Type, awaitableTypes))
            {
                candidates.Add((statement.Syntax.GetLocation(), "fire-and-forget async work (an unawaited Task)"));
            }
        }, OperationKind.ExpressionStatement);

        // async void — a fourth, rarer form of fire-and-forget; its continuation runs off the queue.
        foreach (var method in type.GetMembers().OfType<IMethodSymbol>())
        {
            if (method is { IsAsync: true, ReturnsVoid: true, MethodKind: MethodKind.Ordinary, IsImplicitlyDeclared: false }
                && method.Locations.FirstOrDefault() is { } location)
            {
                candidates.Add((location, "an async void method"));
            }
        }

        symbolStart.RegisterSymbolEndAction(end =>
        {
            if (!subscribes.Value)
            {
                return;
            }

            foreach (var (location, what) in candidates)
            {
                end.ReportDiagnostic(Diagnostic.Create(FireAndForgetRule, location, type.Name, what));
            }
        });
    }

    private static bool IsBusSubscribe(IMethodSymbol method, INamedTypeSymbol bus)
        => method.Name.StartsWith("Subscribe", System.StringComparison.Ordinal)
           && SymbolEqualityComparer.Default.Equals(method.ContainingType, bus);

    private static bool IsAwaitable(ITypeSymbol? type, ImmutableArray<INamedTypeSymbol?> awaitableTypes)
    {
        if (type is null)
        {
            return false;
        }

        var definition = type.OriginalDefinition;
        foreach (var awaitable in awaitableTypes)
        {
            if (SymbolEqualityComparer.Default.Equals(definition, awaitable))
            {
                return true;
            }
        }

        return false;
    }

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
