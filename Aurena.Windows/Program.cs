// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Avalonia;

namespace Aurena;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => AurenaHost.Run(args, WindowsPlatform.Integration);

    // The Avalonia designer previewer looks for this on the entry assembly's Program type.
    public static AppBuilder BuildAvaloniaApp() => AurenaHost.BuildAvaloniaApp();
}
