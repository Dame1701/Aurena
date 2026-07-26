// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Aurena.CodeGeneration;

/// <summary>
///     Enforces §17.2 R1: a node's parameter type belongs in <c>Aurena.Workflow.Abstractions</c> (the engine's
///     shared surface) <b>only if</b> the node it configures lives in the engine (<c>Aurena.Workflow</c>). A
///     plugin's node keeps its parameters with the node, in the plugin.
///     <para>
///         This is the guard that would have caught the drift the Extensibility refactor closed. Four plugin
///         node-parameter types (<c>AlbumDbStoreNodeParameters</c>, <c>WriteTagsNodeParameters</c>,
///         <c>AlbumFinaliseNodeParameters</c>, <c>EncodeNodeParameters</c>) had been hoisted into the engine so
///         another plugin could construct them by reference — locally reasonable every time, globally corrosive,
///         because each one made the domain-agnostic engine name a domain concept. §6 already forbade the
///         outcome in prose; what was missing was a positional, mechanical check.
///     </para>
///     <para>
///         The check is single-compilation: a plugin references the abstractions, so the analyzer can see both
///         the node (local) and where its parameter type is declared. The engine assembly is exempt — its own
///         nodes' parameters (<c>file-copy</c>, <c>verify-sources</c>) are exactly the ones that legitimately
///         live in the abstractions. See <c>docs/workflow-engine-plan.md</c> §17.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class WorkflowNodeParameterLocationAnalyzer : DiagnosticAnalyzer
{
    private const string DiagnosticId = "AURWF001";
    private const string EngineAssembly = "Aurena.Workflow";
    private const string AbstractionsAssembly = "Aurena.Workflow.Abstractions";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "Plugin node's parameter type lives in the engine's shared surface",
        "'{0}' is a node outside the engine, but its parameter type '{1}' is declared in "
        + AbstractionsAssembly + "; a node's parameter type must live with its node — move '{1}' into this "
        + "plugin and make it internal (§17.2 R1)",
        "Design",
        // Error, not Warning: our house analyzers gate check-in (see AURBUS/AURUI/AUREVT). A genuinely
        // engine-owned parameter belongs in the engine, not suppressed here.
        DiagnosticSeverity.Error,
        true,
        "A node's parameter type belongs in Aurena.Workflow.Abstractions only if the node it configures lives "
        + "in the engine (Aurena.Workflow). A plugin node's parameters in the engine's shared surface make the "
        + "domain-agnostic engine name a domain concept, and let another plugin build them by reference instead "
        + "of asking for a contribution — the drift the Extensibility refactor closed. Keep the parameter type "
        + "internal, beside its node. See docs/workflow-engine-plan.md §17.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            // The engine owns the parameters that legitimately sit in the abstractions, so it is not policed.
            if (start.Compilation.AssemblyName == EngineAssembly)
            {
                return;
            }

            var nodeBase = start.Compilation.GetTypeByMetadataName(
                "Aurena.Workflow.Abstractions.WorkflowNode`1");
            if (nodeBase is null)
            {
                // This assembly doesn't reference the node contract — nothing here can be a node.
                return;
            }

            start.RegisterSymbolAction(ctx => AnalyzeNode(ctx, nodeBase), SymbolKind.NamedType);
        });
    }

    private static void AnalyzeNode(SymbolAnalysisContext ctx, INamedTypeSymbol nodeBase)
    {
        var type = (INamedTypeSymbol)ctx.Symbol;
        if (type.TypeKind != TypeKind.Class)
        {
            return;
        }

        // Walk the base chain to the constructed WorkflowNode<TParameters> (a node may derive through an
        // intermediate abstract base) and read its parameter type argument.
        for (var t = type.BaseType; t is not null; t = t.BaseType)
        {
            if (!SymbolEqualityComparer.Default.Equals(t.OriginalDefinition, nodeBase))
            {
                continue;
            }

            if (t.TypeArguments.Length == 1
                && t.TypeArguments[0] is INamedTypeSymbol parameters
                && parameters.ContainingAssembly?.Name == AbstractionsAssembly)
            {
                var location = type.Locations.FirstOrDefault() ?? Location.None;
                ctx.ReportDiagnostic(Diagnostic.Create(Rule, location, type.Name, parameters.Name));
            }

            return;
        }
    }
}
