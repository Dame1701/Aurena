// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.Concurrent;
using System.Collections.Immutable;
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
///         AURBUS001 is scoped to services: types deriving from <c>ViewModelBase</c> or an Avalonia
///         <c>StyledElement</c> are excluded — their fire-and-forget is dispatcher-confined and policed by
///         the UI-threading analyzer (AURUI001) instead.
///     </para>
///     <para>
///         AURBUS002 (<c>BusLaneOwnershipAnalyzer</c>) is the caller-side complement. AURBUS003, below, is
///         the <b>handler-shape</b> rule, and unlike AURBUS001 it applies to ViewModels too: that exemption
///         holds because AURUI001 polices which <i>thread</i> a ViewModel writes on, but nothing polices
///         whether two of its handlers <i>overlap</i>. Two correctly marshalled reloads still interleave on
///         the same <c>ObservableCollection</c>, and the serial queue was what prevented it.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BusSerializationGuardAnalyzer : DiagnosticAnalyzer
{
    private const string FireAndForgetInSubscriberId = "AURBUS001";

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
        true,
        "A class that subscribes to IMemoryMessageBus relies on the bus to serialize its handlers so it "
        + "can mutate state without a lock. Fire-and-forget async and async void run off that serial "
        + "queue and defeat the guard. See docs/message-bus.md and the message-bus-serialization-guard skill.");

    private const string SyncSubscribeStartsAsyncWorkId = "AURBUS003";

    private static readonly DiagnosticDescriptor SyncSubscribeRule = new(
        SyncSubscribeStartsAsyncWorkId,
        "A synchronous bus handler starts async work the bus cannot await",
        "'{0}' handles a bus event through the synchronous Subscribe overload, but the handler starts "
        + "async work in {1} that nothing awaits — Subscribe has no Task to wait on, so the next event "
        + "is delivered while this work is still running. Use SubscribeAsync and return the Task.",
        "Concurrency",
        DiagnosticSeverity.Error,
        true,
        "The bus holds a subscriber's next event until the current handler's Task completes, which is a "
        + "guarantee the handler only gets if the bus can see that Task. The synchronous Subscribe overload "
        + "returns void, so async work started beneath it escapes the serial queue no matter how the work "
        + "is written. SubscribeAsync is the fix. See docs/message-bus.md.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => [FireAndForgetRule, SyncSubscribeRule];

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

        // AURBUS001 is services-only: a ViewModel's or a control's fire-and-forget is dispatcher-confined
        // and the UI-threading analyzer's concern. AURBUS003 below is collected either way — a ViewModel
        // that hands the bus a sync handler escapes the serial queue exactly as a service does.
        var policeFireAndForget = !DerivesFrom(type, viewModelBase) && !DerivesFrom(type, styledElement);

        var subscribes = new SubscribeFlag();
        var candidates = new ConcurrentBag<(Location Location, string What)>();

        // AURBUS003's three inputs: where each sync Subscribe hands off, which methods of this type start
        // work nothing awaits, and who calls whom — the handler that discards a Task is usually a helper or
        // two away from the Subscribe that named it.
        var syncHandlerEntries = new ConcurrentBag<(Location Location, IMethodSymbol Handler)>();
        var startsUnawaitedWork = new ConcurrentDictionary<IMethodSymbol, byte>(SymbolEqualityComparer.Default);
        var calls = new ConcurrentDictionary<IMethodSymbol, ConcurrentDictionary<IMethodSymbol, byte>>(
            SymbolEqualityComparer.Default);

        symbolStart.RegisterOperationAction(op =>
        {
            var invocation = (IInvocationOperation)op.Operation;
            if (IsBusSubscribe(invocation.TargetMethod, bus))
            {
                subscribes.Value = true;

                if (IsSynchronousSubscribe(invocation.TargetMethod)
                    && ResolveHandler(invocation) is { } handler)
                {
                    syncHandlerEntries.Add((invocation.Syntax.GetLocation(), handler));
                }
            }
            else if (OwnerOf(op) is { } caller
                     && SymbolEqualityComparer.Default.Equals(
                         invocation.TargetMethod.ContainingType?.OriginalDefinition, type))
            {
                calls.GetOrAdd(caller, _ => new ConcurrentDictionary<IMethodSymbol, byte>(
                        SymbolEqualityComparer.Default))
                    .TryAdd(invocation.TargetMethod.OriginalDefinition, 0);
            }
        }, OperationKind.Invocation);

        // `_ = XxxAsync();` / `_ = Task.Run(...);` — a discarded awaitable. `_ = await X` is awaited (the
        // discarded value is the await *result*), so exclude it.
        symbolStart.RegisterOperationAction(op =>
        {
            var assignment = (ISimpleAssignmentOperation)op.Operation;
            if (assignment is { Target: IDiscardOperation, Value: not IAwaitOperation }
                && IsAwaitable(assignment.Value.Type, awaitableTypes))
            {
                candidates.Add((assignment.Syntax.GetLocation(), "fire-and-forget async work (a discarded Task)"));
                Taint(startsUnawaitedWork, op, assignment.Value, viewModelBase);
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
                Taint(startsUnawaitedWork, op, statement.Operation, viewModelBase);
            }
        }, OperationKind.ExpressionStatement);

        // async void — a fourth, rarer form of fire-and-forget; its continuation runs off the queue.
        foreach (var method in type.GetMembers().OfType<IMethodSymbol>())
        {
            if (method is { IsAsync: true, ReturnsVoid: true, MethodKind: MethodKind.Ordinary, IsImplicitlyDeclared: false }
                && method.Locations.FirstOrDefault() is { } location)
            {
                candidates.Add((location, "an async void method"));
                startsUnawaitedWork.TryAdd(method, 0);
            }
        }

        symbolStart.RegisterSymbolEndAction(end =>
        {
            if (!subscribes.Value)
            {
                return;
            }

            if (policeFireAndForget)
            {
                foreach (var (location, what) in candidates)
                {
                    end.ReportDiagnostic(Diagnostic.Create(FireAndForgetRule, location, type.Name, what));
                }
            }

            foreach (var (location, handler) in syncHandlerEntries)
            {
                if (FindUnawaitedWork(handler, startsUnawaitedWork, calls) is { } offender)
                {
                    end.ReportDiagnostic(Diagnostic.Create(
                        SyncSubscribeRule, location, type.Name, DescribeHandler(offender)));
                }
            }
        });
    }

    // Only the void-returning overloads: SubscribeAsync hands the bus a Task, which is the whole fix.
    private static bool IsSynchronousSubscribe(IMethodSymbol method)
        => method.Name == "Subscribe";

    // The method a Subscribe call will actually run: a lambda's anonymous-function symbol, or the target of
    // a method group. A handler held in a variable or field can't be followed, and is left alone.
    private static IMethodSymbol? ResolveHandler(IInvocationOperation subscribe)
    {
        if (subscribe.Arguments.Length == 0)
        {
            return null;
        }

        var handler = subscribe.Arguments[0].Value;
        while (handler is IConversionOperation conversion)
        {
            handler = conversion.Operand;
        }

        return handler switch
        {
            IDelegateCreationOperation { Target: IAnonymousFunctionOperation lambda } => lambda.Symbol,
            IDelegateCreationOperation { Target: IMethodReferenceOperation reference } =>
                reference.Method.OriginalDefinition,
            IAnonymousFunctionOperation lambda => lambda.Symbol,
            IMethodReferenceOperation reference => reference.Method.OriginalDefinition,
            _ => null
        };
    }

    // Walks out from the handler through this type's own calls until it meets a method that starts work
    // nothing awaits, and names it. Breadth-first so the offender reported is the nearest one.
    private static IMethodSymbol? FindUnawaitedWork(
        IMethodSymbol handler,
        ConcurrentDictionary<IMethodSymbol, byte> startsUnawaitedWork,
        ConcurrentDictionary<IMethodSymbol, ConcurrentDictionary<IMethodSymbol, byte>> calls)
    {
        var seen = new HashSet<IMethodSymbol>(SymbolEqualityComparer.Default);
        var queue = new Queue<IMethodSymbol>();
        queue.Enqueue(handler);
        seen.Add(handler);

        while (queue.Count > 0)
        {
            var method = queue.Dequeue();
            if (startsUnawaitedWork.ContainsKey(method))
            {
                return method;
            }

            if (!calls.TryGetValue(method, out var callees))
            {
                continue;
            }

            foreach (var callee in callees.Keys)
            {
                if (seen.Add(callee))
                {
                    queue.Enqueue(callee);
                }
            }
        }

        return null;
    }

    // A lambda has no name worth printing, so say where it is instead.
    private static string DescribeHandler(IMethodSymbol method)
        => method.MethodKind == MethodKind.AnonymousFunction ? "the handler itself" : $"'{method.Name}'";

    private static void Taint(ConcurrentDictionary<IMethodSymbol, byte> startsUnawaitedWork,
        OperationAnalysisContext op, IOperation started, INamedTypeSymbol? viewModelBase)
    {
        // An unawaited RunOnUi is a thread hop, not an escape: the dispatcher has its own ordered queue, so
        // two handoffs still reach the UI thread in the order they were made. Holding the bus lane open for
        // one would couple it to UI-thread availability for no ordering gained — which for a progress event
        // is a cost, not a fix. AURBUS001 is unaffected: RunOnUi is a ViewModelBase member, and that rule
        // does not look at ViewModels.
        if (IsUiMarshalling(started, viewModelBase))
        {
            return;
        }

        if (OwnerOf(op) is { } owner)
        {
            startsUnawaitedWork.TryAdd(owner, 0);
        }
    }

    private static bool IsUiMarshalling(IOperation started, INamedTypeSymbol? viewModelBase)
        => viewModelBase is not null
           && started is IInvocationOperation { TargetMethod.Name: "RunOnUi" } invocation
           && SymbolEqualityComparer.Default.Equals(
               invocation.TargetMethod.ContainingType?.OriginalDefinition, viewModelBase);

    // Which method body an operation sits in. A lambda or local function is its own body — attributing its
    // contents to the enclosing member would taint every other handler that member registers.
    private static IMethodSymbol? OwnerOf(OperationAnalysisContext op)
    {
        for (var node = op.Operation; node is not null; node = node.Parent)
        {
            switch (node)
            {
                case IAnonymousFunctionOperation lambda:
                    return lambda.Symbol;
                case ILocalFunctionOperation local:
                    return local.Symbol;
            }
        }

        return op.ContainingSymbol as IMethodSymbol;
    }

    private static bool IsBusSubscribe(IMethodSymbol method, INamedTypeSymbol bus)
        => method.Name.StartsWith("Subscribe", StringComparison.Ordinal)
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