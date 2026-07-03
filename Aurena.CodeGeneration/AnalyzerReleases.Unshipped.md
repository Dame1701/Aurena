; Unshipped analyzer release
; https://github.com/dotnet/roslyn-analyzers/blob/main/src/Microsoft.CodeAnalysis.Analyzers/ReleaseTrackingAnalyzers.Help.md

### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|-------
AURUI001 | Threading | Warning | ViewModel uses static Dispatcher.UIThread; marshal via ViewModelBase (docs/ui-threading.md)
