// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Aurena.CodeGeneration;

/// <summary>
///     Enforces that an MCP tool's optional parameter carries a C# default value. The MCP SDK builds each
///     <c>[McpServerTool]</c> method's JSON schema and marks every parameter <b>without a default value</b>
///     as <c>required</c> — it keys off <c>ParameterInfo.HasDefaultValue</c>, not nullability. So a nullable,
///     model-facing parameter written <c>string? platform</c> with no default is advertised to the model as
///     required, while its nullability (and a description like "omit for ordinary music") tells the model it
///     may be left out. When the model duly omits it, argument binding fails and the SDK returns an opaque
///     <c>"An error occurred."</c> that masks the real call. Giving the parameter a default
///     (<c>string? platform = null</c>) makes it genuinely optional in the schema.
///     <para>
///         Scoped to scalar parameters (string, primitives, enums, and their nullable forms): a nullable
///         service or DTO parameter is bound from DI, not the model schema, so "required" never applies to it
///         and flagging it would be a false positive.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class McpToolOptionalParameterAnalyzer : DiagnosticAnalyzer
{
    private const string MissingDefaultId = "AURMCP001";

    private static readonly DiagnosticDescriptor MissingDefaultRule = new(
        MissingDefaultId,
        "Nullable MCP tool parameter must have a default value",
        "Parameter '{0}' of MCP tool '{1}' is nullable but has no default value — the SDK marks a parameter "
        + "with no default as required, so the model omitting it fails argument binding and surfaces as a "
        + "bare \"An error occurred\". Give it a default (e.g. '= null').",
        "Reliability",
        // Error, not Warning: our house analyzers gate check-in — a violation must fail the build, not
        // ride along in it. Justified exceptions use #pragma warning disable / [SuppressMessage].
        DiagnosticSeverity.Error,
        true,
        "The MCP SDK marks every tool parameter without a C# default value as required in the tool's JSON "
        + "schema. A nullable parameter signals the model may omit it, which then fails binding. Add a default "
        + "value so the parameter is optional in the schema.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => [MissingDefaultRule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var toolAttribute = start.Compilation.GetTypeByMetadataName(
                "ModelContextProtocol.Server.McpServerToolAttribute");
            if (toolAttribute is null)
            {
                // Assembly doesn't reference the MCP server SDK — no tools to police here.
                return;
            }

            start.RegisterSymbolAction(ctx => Analyze(ctx, toolAttribute), SymbolKind.Method);
        });
    }

    private static void Analyze(SymbolAnalysisContext ctx, INamedTypeSymbol toolAttribute)
    {
        var method = (IMethodSymbol)ctx.Symbol;
        if (!method.GetAttributes().Any(a =>
                SymbolEqualityComparer.Default.Equals(a.AttributeClass, toolAttribute)))
        {
            return;
        }

        foreach (var parameter in method.Parameters)
        {
            if (parameter.HasExplicitDefaultValue || !IsNullableScalar(parameter))
            {
                continue;
            }

            var location = parameter.Locations.FirstOrDefault(l => l.IsInSource) ?? parameter.Locations.FirstOrDefault();
            if (location is not null)
            {
                ctx.ReportDiagnostic(Diagnostic.Create(MissingDefaultRule, location, parameter.Name, method.Name));
            }
        }
    }

    // A model-facing scalar parameter that is nullable: `string?`, a `SomeEnum?`, or a `Nullable<primitive>`.
    // The scalar restriction keeps the rule off nullable service/framework parameters (interfaces, DTOs),
    // which the SDK binds from DI rather than the model schema, so "required" never applies to them.
    private static bool IsNullableScalar(IParameterSymbol parameter)
    {
        var type = parameter.Type;

        // Nullable<T> value type (int?, SomeEnum?): unwrap to the underlying and treat as nullable.
        if (type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullableValue)
        {
            return IsScalar(nullableValue.TypeArguments[0]);
        }

        // Nullable reference type (string?): an annotated reference type.
        return parameter.NullableAnnotation == NullableAnnotation.Annotated && IsScalar(type);
    }

    private static bool IsScalar(ITypeSymbol type)
        => type.TypeKind == TypeKind.Enum
           || type.SpecialType is SpecialType.System_String
               or SpecialType.System_Boolean or SpecialType.System_Char
               or SpecialType.System_SByte or SpecialType.System_Byte
               or SpecialType.System_Int16 or SpecialType.System_UInt16
               or SpecialType.System_Int32 or SpecialType.System_UInt32
               or SpecialType.System_Int64 or SpecialType.System_UInt64
               or SpecialType.System_Single or SpecialType.System_Double
               or SpecialType.System_Decimal or SpecialType.System_DateTime;
}
