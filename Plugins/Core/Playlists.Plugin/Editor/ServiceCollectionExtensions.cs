// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Concurrency;
using Aurena.UI.Editors;
using Microsoft.Extensions.DependencyInjection;
using ReactiveUI.Avalonia;

namespace Playlists.Plugin.Editor;

internal static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPlaylistEditor(this IServiceCollection services)
    {
        return services
            // The UI scheduler the editor's track-load pipeline marshals onto. Registered explicitly so
            // the editor takes it as a required dependency rather than reaching for a static singleton.
            .AddSingleton<IScheduler>(AvaloniaScheduler.Instance)
            .AddSingleton<PlaylistsEditorViewModel>()
            .AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<PlaylistsEditorViewModel>());
    }
}