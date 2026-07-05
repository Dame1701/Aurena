// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Aurena.CodeGeneration;

/// <summary>
///     Enforces that every Guid-backed typed id uses the <c>[PrefixedGuidId]</c> source generator rather
///     than being hand-rolled. All entity ids (<c>TrackId</c>, <c>AlbumId</c>, …) and <c>SourceId</c> are
///     <c>[PrefixedGuidId("xx-")] readonly partial struct</c>s; the generator provides the Guid backing,
///     value equality, explicit conversions, <c>Parse</c>/<c>TryParse</c>, a prefixed <c>ToString</c> and a
///     JSON converter. A struct named <c>*Id</c> that carries its own <c>Guid</c> field but lacks the
///     attribute has drifted off that paved path (no prefix / Parse / JSON, duplicated boilerplate, and an
///     EF value-conversion foot-gun), so it fails the build.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class PrefixedGuidIdAnalyzer : DiagnosticAnalyzer
{
    private const string HandRolledTypedIdId = "AURID001";

    private static readonly DiagnosticDescriptor HandRolledTypedIdRule = new(
        HandRolledTypedIdId,
        "Guid-backed id struct must use [PrefixedGuidId]",
        "'{0}' is a hand-rolled Guid-backed id struct — annotate it with [PrefixedGuidId(\"xx-\")] and let "
        + "the source generator provide the backing (equality, conversions, Parse, JSON) instead",
        "Design",
        // Error, not Warning: our house analyzers gate check-in — a violation must fail the build, not
        // ride along in it. Justified exceptions use #pragma warning disable / [SuppressMessage].
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        "Every Guid-backed typed id is a [PrefixedGuidId] partial struct emitted by "
        + "PrefixedGuidIdSourceGenerator; hand-rolling one drifts from that convention. See the "
        + "prefixed-guid-typed-ids skill.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => [HandRolledTypedIdRule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var prefixedGuidId = start.Compilation.GetTypeByMetadataName(
                "Aurena.Core.TypedIds.PrefixedGuidIdAttribute");
            var guid = start.Compilation.GetTypeByMetadataName("System.Guid");
            if (prefixedGuidId is null || guid is null)
            {
                // Assembly can't see the attribute (or somehow not System.Guid) — nothing to police here.
                return;
            }

            start.RegisterSymbolAction(ctx => Analyze(ctx, prefixedGuidId, guid), SymbolKind.NamedType);
        });
    }

    private static void Analyze(SymbolAnalysisContext ctx, INamedTypeSymbol prefixedGuidId, INamedTypeSymbol guid)
    {
        var type = (INamedTypeSymbol)ctx.Symbol;

        // Only Guid-backed *Id value structs: a struct whose name ends in "Id" that stores a Guid field.
        // (An id that already uses the generator carries the Guid field in its generated partial, so the
        // merged symbol still sees it — the attribute check below is what clears the compliant ones.)
        if (type.TypeKind != TypeKind.Struct
            || !type.Name.EndsWith("Id", System.StringComparison.Ordinal)
            || !type.GetMembers().OfType<IFieldSymbol>().Any(f =>
                SymbolEqualityComparer.Default.Equals(f.Type, guid)))
        {
            return;
        }

        // Compliant: the [PrefixedGuidId] attribute (on any partial) means the generator owns the backing.
        if (type.GetAttributes().Any(a =>
                SymbolEqualityComparer.Default.Equals(a.AttributeClass, prefixedGuidId)))
        {
            return;
        }

        var location = type.Locations.FirstOrDefault(l => l.IsInSource) ?? type.Locations[0];
        ctx.ReportDiagnostic(Diagnostic.Create(HandRolledTypedIdRule, location, type.Name));
    }
}
