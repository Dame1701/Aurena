// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Media;

namespace Jukebox.Plugin.Jukebox;

/// <summary>
///     Parsed path geometry from jukebox-icon.svg (viewBox 0 0 512 512).
///     Lazily initialised once and shared across all usages.
/// </summary>
internal static class JukeboxIconGeometry
{
    // Combined path data from all elements in jukebox-icon.svg.
    // Rect elements are expressed as equivalent M/h/v/Z path commands.
    private const string PathData =
        // Musical note arm + circle
        "M71.442,0v132.016c-3.782-0.677-7.766-1.039-11.907-1.039c-27.153,0-47.628,15.356-47.628,35.721" +
        "s20.475,35.721,47.628,35.721c27.153,0,47.628-15.356,47.628-35.721V35.721h29.767V0H71.442z " +
        // Main jukebox body (outer shell + base)
        "M464.372,407.909v-175.73c0-88.634-72.11-160.744-160.744-160.744s-160.744,72.11-160.744,160.744v175.73" +
        "c-20.788,7.373-35.721,27.225-35.721,50.509V512h392.93v-53.581C500.093,435.135,485.161,415.282,464.372,407.909z " +
        // Grille arch
        "M303.628,107.156c62.877,0,115.052,46.659,123.743,107.17h-36.237c-8.294-40.716-44.377-71.449-87.507-71.449" +
        "s-79.212,30.733-87.507,71.449h-36.237C188.576,153.814,240.751,107.156,303.628,107.156z " +
        // Right speaker column
        "M428.651,250.047v154.791H392.93V250.047H428.651z " +
        // Left speaker column
        "M178.605,250.047h35.721v154.791h-35.721V250.047z " +
        // Left foot
        "M250.047,476.279H142.884v-17.86c0-9.848,8.012-17.86,17.86-17.86h71.442c9.848,0,17.86,8.012,17.86,17.86V476.279z " +
        // Centre body with speaker cone
        "M321.488,458.419v17.86h-35.721v-17.86c0-23.284-14.933-43.137-35.721-50.509v-175.73" +
        "c0-29.545,24.037-53.581,53.581-53.581c29.545,0,53.581,24.037,53.581,53.589v175.723" +
        "C336.421,415.282,321.488,435.135,321.488,458.419z " +
        // Right foot
        "M464.372,476.279H357.209v-17.86c0-9.848,8.012-17.86,17.86-17.86h71.442c9.848,0,17.86,8.012,17.86,17.86V476.279z " +
        // Small rect (display/button)
        "M285.767,214.326h35.721v35.721h-35.721z " +
        // Tall rect (display/button)
        "M285.767,291.721h35.721v95.256h-35.721z";

    public static Geometry Instance { get; } = Geometry.Parse(PathData);
}