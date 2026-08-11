// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.UI.Editors;

internal sealed class VerificationCheck(string label, bool passed, string detail)
{

    public string Label { get; } = label;
    public bool Passed { get; } = passed;
    public string Detail { get; } = detail;
}