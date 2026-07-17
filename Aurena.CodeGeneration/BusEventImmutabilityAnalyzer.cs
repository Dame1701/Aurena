// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Aurena.CodeGeneration;

/// <summary>
///     Enforces the deep-immutability contract for bus events (see CLAUDE.md, "Events", and
///     <c>docs/message-bus-deep-dive.md</c>). Every <c>AppEvent</c> — domain or integration — must carry
///     only ids / value DTOs / immutable snapshots, never a live, mutable <c>TrackCollection</c> aggregate
///     (<c>Album</c> / <c>RetroTrackCollection</c> / <c>Playlist</c> / a bare <c>TrackCollection</c>). The
///     moment such an aggregate escapes its owning lane as an event payload, the bus's serial-queue
///     guarantee no longer protects it — a subscriber on another lane can read it while its owner mutates
///     it (torn read / lost update). This is exactly the race the playlist snapshot-boundary refactor
///     removed; this guard is the type-level check that stops it recurring.
///     <para>
///         The fix is always to freeze at the publish boundary: carry a <c>TrackCollectionSnapshot</c>
///         (built once via <c>TrackCollectionSnapshot.From</c>, or a richer subtype such as
///         <c>PlaylistSnapshot</c>) — which the rule allows because it derives from but is distinct from the
///         live <c>TrackCollection</c> — or carry the <c>CollectionId</c> and re-hydrate at the consumer.
///     </para>
///     <para>
///         Scoped to the <c>TrackCollection</c> family. The immutability target applies to every bus
///         payload, but this analyzer only manufactures the boundary for live <c>TrackCollection</c>
///         aggregates — the one family with a clean marker (a shared immutable <c>TrackCollectionSnapshot</c>
///         subtype). Other mutable payloads (e.g. a live <c>RetroTrack</c>) have no such marker and get
///         their own per-family snapshot + guard when that plugin's slice lands. The rule looks through
///         arrays and generic collection wrappers (<c>List&lt;Album&gt;</c>,
///         <c>ImmutableArray&lt;Album&gt;</c>, …) at their element types.
///     </para>
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BusEventImmutabilityAnalyzer : DiagnosticAnalyzer
{
    private const string LiveCollectionId = "AUREVT001";

    private static readonly DiagnosticDescriptor LiveCollectionRule = new(
        LiveCollectionId,
        "Bus event carries a live TrackCollection",
        "'{0}' is a bus event whose payload '{1}' carries the live mutable '{2}'; every bus payload "
        + "must be deeply immutable — freeze it to a TrackCollectionSnapshot or carry the CollectionId instead",
        "Immutability",
        // Error, not Warning: our house analyzers gate check-in (see AURBUS/AURUI). A payload that is genuinely
        // safe uses #pragma warning disable / [SuppressMessage] at the site with a justification.
        DiagnosticSeverity.Error,
        true,
        "An AppEvent crosses lanes/threads (integration) or must never be mutated by a handler (domain), so "
        + "every bus payload must be deeply immutable (CLAUDE.md): it may never carry a live mutable aggregate "
        + "such as TrackCollection/Album/RetroTrackCollection/Playlist. Freeze to a TrackCollectionSnapshot at "
        + "the publish boundary, or carry the CollectionId. See CLAUDE.md and docs/message-bus-deep-dive.md.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [LiveCollectionRule];

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var appEvent = start.Compilation.GetTypeByMetadataName("Aurena.Core.Events.AppEvent");
            var trackCollection = start.Compilation.GetTypeByMetadataName("Aurena.Core.Models.TrackCollection");
            var snapshot = start.Compilation.GetTypeByMetadataName("Aurena.Core.Models.TrackCollectionSnapshot");
            if (appEvent is null || trackCollection is null || snapshot is null)
            {
                // This assembly doesn't reference the event/collection contracts — nothing to police.
                return;
            }

            start.RegisterSymbolAction(
                ctx => AnalyzeEvent(ctx, appEvent, trackCollection, snapshot),
                SymbolKind.NamedType);
        });
    }

    private static void AnalyzeEvent(SymbolAnalysisContext ctx, INamedTypeSymbol appEvent, INamedTypeSymbol trackCollection, INamedTypeSymbol snapshot)
    {
        var type = (INamedTypeSymbol)ctx.Symbol;
        if (type.TypeKind != TypeKind.Class || type.IsAbstract || !InheritsOrEquals(type, appEvent))
        {
            return;
        }

        // Positional-record parameters surface as this type's own properties (with a location on the record
        // header), and init/get payload properties surface the same way — so scanning declared properties
        // covers every payload shape our events use. Inherited AppEvent members carry no payload.
        foreach (var property in type.GetMembers().OfType<IPropertySymbol>())
        {
            if (property.IsStatic || LiveCollectionIn(property.Type, trackCollection, snapshot) is not { } offender)
            {
                continue;
            }

            var location = property.Locations.FirstOrDefault() ?? type.Locations[0];
            ctx.ReportDiagnostic(Diagnostic.Create(
                LiveCollectionRule, location, type.Name, property.Name, offender.Name));
        }
    }

    // The innermost live TrackCollection reachable through the payload type — the type itself, an array
    // element, or a generic type argument (List<Album>, ImmutableArray<Album>, IReadOnlyList<Album>, …).
    // A TrackCollectionSnapshot (or a subtype like PlaylistSnapshot) is immutable and explicitly allowed.
    private static INamedTypeSymbol? LiveCollectionIn(ITypeSymbol type, INamedTypeSymbol trackCollection, INamedTypeSymbol snapshot)
    {
        switch (type)
        {
            case IArrayTypeSymbol array:
            {
                return LiveCollectionIn(array.ElementType, trackCollection, snapshot);
            }

            case INamedTypeSymbol named:
            {
                if (InheritsOrEquals(named, trackCollection) && !InheritsOrEquals(named, snapshot))
                {
                    return named;
                }

                foreach (var arg in named.TypeArguments)
                {
                    if (LiveCollectionIn(arg, trackCollection, snapshot) is { } inner)
                    {
                        return inner;
                    }
                }

                return null;
            }

            default:
            {
                return null;
            }
        }
    }

    private static bool InheritsOrEquals(INamedTypeSymbol type, INamedTypeSymbol baseType)
    {
        for (var t = type; t is not null; t = t.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(t, baseType))
            {
                return true;
            }
        }

        return false;
    }
}
