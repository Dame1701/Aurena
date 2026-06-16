// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Aurena.UI.Editors;

internal sealed class VerificationCheck
{
    public VerificationCheck(string label, bool passed, string detail)
    {
        Label = label;
        Passed = passed;
        Detail = detail;
    }

    public string Label { get; }
    public bool Passed { get; }
    public string Detail { get; }
}