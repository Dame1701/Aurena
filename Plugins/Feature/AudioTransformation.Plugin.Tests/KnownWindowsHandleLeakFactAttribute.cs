// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Tests;

/// <summary>
///     A <see cref="FactAttribute" /> that reports a pipeline-leak test as <em>skipped</em> on Windows, where the
///     GstSharpBundle binding leaks exactly one handle per analysis or encode pipeline (measured in CI: 20 over 20,
///     12 over 12). The leak lives in the binding's wrapper machinery, which docs/gstreamer-binding-plan.md replaces;
///     phase 1 of that plan has these tests passing on Windows as a done-condition, and removes this attribute.
///     macOS and Linux still run the test.
/// </summary>
internal sealed class KnownWindowsHandleLeakFactAttribute : FactAttribute
{
    public KnownWindowsHandleLeakFactAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "known one-handle-per-pipeline leak in the Windows binding; fixed by phase 1 of docs/gstreamer-binding-plan.md";
        }
    }
}
