// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Aurena.CodeGeneration;

/// <summary>
///     Enforces the UI-threading convention (see <c>docs/ui-threading.md</c>): a ViewModel must marshal
///     UI writes through <c>ViewModelBase</c> (<c>OnUi</c>/<c>RunOnUi</c>/<c>SubscribeOnUi</c>), never
///     via static <c>Dispatcher.UIThread</c> — which bypasses the injected dispatcher seam and hides the
///     race from tests that substitute <c>ImmediateDispatcher</c>. Design-time constructor initializers
///     (<c>: this(…, Dispatcher.UIThread)</c>) are allowed, as are Views/controls/dialogs (not ViewModels).
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UiThreadMarshallingAnalyzer : DiagnosticAnalyzer
{
    public const string StaticDispatcherInViewModelId = "AURUI001";

    private static readonly DiagnosticDescriptor StaticDispatcherRule = new(
        StaticDispatcherInViewModelId,
        "ViewModel uses static Dispatcher.UIThread",
        "'{0}' is a ViewModel but uses static Dispatcher.UIThread — marshal via OnUi/RunOnUi so the "
        + "injected dispatcher seam is used and tests can substitute it",
        "Threading",
        // Error, not Warning: our house analyzers gate check-in — a violation must fail the build, not
        // ride along in it. Justified exceptions use #pragma warning disable / [SuppressMessage].
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        "ViewModels marshal UI writes through ViewModelBase (OnUi/RunOnUi/SubscribeOnUi), not static "
        + "Dispatcher.UIThread. See docs/ui-threading.md.");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics
        => ImmutableArray.Create(StaticDispatcherRule);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var viewModelBase = start.Compilation.GetTypeByMetadataName("Aurena.UI.ViewModelBase");
            var dispatcher = start.Compilation.GetTypeByMetadataName("Avalonia.Threading.Dispatcher");
            if (viewModelBase is null || dispatcher is null)
            {
                // Assembly doesn't reference Aurena.UI / Avalonia — no ViewModels to police here.
                return;
            }

            start.RegisterSyntaxNodeAction(
                ctx => Analyze(ctx, viewModelBase, dispatcher),
                SyntaxKind.SimpleMemberAccessExpression);
        });
    }

    private static void Analyze(SyntaxNodeAnalysisContext ctx, INamedTypeSymbol viewModelBase,
        INamedTypeSymbol dispatcher)
    {
        var access = (MemberAccessExpressionSyntax)ctx.Node;
        if (access.Name.Identifier.ValueText != "UIThread")
        {
            return;
        }

        // Must be Avalonia.Threading.Dispatcher.UIThread (the static property), not some other UIThread.
        if (ctx.SemanticModel.GetSymbolInfo(access).Symbol is not IPropertySymbol prop
            || !SymbolEqualityComparer.Default.Equals(prop.ContainingType, dispatcher))
        {
            return;
        }

        // Allowed in a constructor initializer (`: this(...)` / `: base(...)`) — design-time ctor defaults.
        if (access.FirstAncestorOrSelf<ConstructorInitializerSyntax>() is not null)
        {
            return;
        }

        // Only flag inside a ViewModel: a type deriving from ViewModelBase, excluding the base itself.
        if (access.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } typeDecl
            || ctx.SemanticModel.GetDeclaredSymbol(typeDecl) is not { } type
            || SymbolEqualityComparer.Default.Equals(type, viewModelBase)
            || !DerivesFrom(type, viewModelBase))
        {
            return;
        }

        ctx.ReportDiagnostic(Diagnostic.Create(StaticDispatcherRule, access.GetLocation(), type.Name));
    }

    private static bool DerivesFrom(INamedTypeSymbol type, INamedTypeSymbol baseType)
    {
        for (var t = type.BaseType; t is not null; t = t.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(t, baseType))
            {
                return true;
            }
        }

        return false;
    }
}
