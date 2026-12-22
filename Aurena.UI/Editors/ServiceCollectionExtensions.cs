// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Equaliser;
using Aurena.Core.MediaLibrary;
using Aurena.Core.MessageBus;
using Aurena.Core.Security;
using Aurena.Core.Services;
using Aurena.Extensibility;
using Aurena.UI.Common;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.UI.Editors;

public static class ServiceCollectionExtensions
{
    public static void AddEditors(this IServiceCollection services)
    {
        services.AddSingleton<AudioProcessingEditorViewModel>(sp =>
            new AudioProcessingEditorViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<CrossfadeSettings>(),
                sp.GetRequiredService<VuMeterSettings>(),
                sp.GetRequiredService<EqualiserSettings>(),
                sp.GetRequiredService<LoudnessSettings>(),
                sp.GetRequiredService<AudioOutputSettings>(),
                sp.GetRequiredService<IOutputDeviceRate>(),
                sp.GetRequiredService<IEqualiserPresetCatalog>(),
                sp.GetRequiredService<VuMeterViewModel>(),
                sp.GetRequiredService<SignalChainViewModel>(),
                sp.GetRequiredService<IDispatcher>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<AudioProcessingEditorViewModel>());

        services.AddSingleton<MediaPoolsEditorViewModel>(sp =>
            new MediaPoolsEditorViewModel(
                sp.GetRequiredService<IMediaPoolService>(),
                sp.GetRequiredService<IShareMounter>(),
                sp.GetRequiredService<ISecretStore>(),
                sp.GetRequiredService<IEnumerable<IPoolContentContributor>>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<MediaPoolsEditorViewModel>());

        services.AddSingleton<OllamaModelCatalog>();
        services.AddSingleton<AudioMuseSettingsViewModel>(sp =>
            new AudioMuseSettingsViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<AudioMuseSettings>(),
                sp.GetRequiredService<OllamaModelCatalog>(),
                sp.GetRequiredService<IDispatcher>()));
        services.AddSingleton<SmtpSettingsViewModel>(sp =>
            new SmtpSettingsViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<SmtpSettings>(),
                sp.GetRequiredService<IEmailService>()));
        // AudioMuse and SMTP contribute themselves to the shared, category-sorted section list (like the
        // plugin sections do) rather than being placed by hand in the editor.
        services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<AudioMuseSettingsViewModel>());
        services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<SmtpSettingsViewModel>());
        services.AddSingleton<IndexingSettingsViewModel>(sp =>
            new IndexingSettingsViewModel(
                sp.GetServices<ISearchIndexRebuilder>(),
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<IDispatcher>()));
        services.AddSingleton<MediaScanSettingsViewModel>(sp =>
            new MediaScanSettingsViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<MediaScanSettings>()));
        services.AddSingleton<BackupSettingsViewModel>(sp =>
            new BackupSettingsViewModel(
                sp.GetRequiredService<IDatabaseBackupService>(),
                sp.GetRequiredService<IAppRestartService>(),
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<BackupSettings>(),
                sp.GetRequiredService<IDispatcher>()));
        services.AddSingleton<DeletionSettingsViewModel>(sp =>
            new DeletionSettingsViewModel(
                sp.GetRequiredService<DeletionSettings>(),
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<IDispatcher>()));
        services.AddSingleton<LogsSettingsViewModel>(sp =>
            new LogsSettingsViewModel(sp.GetRequiredService<IDispatcher>()));
        // The old one-editor "General Settings" is split into four category-mapped editors. Each pulls only its
        // own sections from the single ISettingsSection collection, so plugins still contribute blindly and the
        // host never names one. Library additionally carries the pinned scan/index/backup panel.
        services.AddSingleton<LibraryEditorViewModel>(sp =>
            new LibraryEditorViewModel(
                sp.GetRequiredService<IndexingSettingsViewModel>(),
                sp.GetRequiredService<MediaScanSettingsViewModel>(),
                sp.GetRequiredService<BackupSettingsViewModel>(),
                sp.GetRequiredService<DeletionSettingsViewModel>(),
                sp.GetRequiredService<LogsSettingsViewModel>(),
                sp.GetServices<ISettingsSection>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<LibraryEditorViewModel>());

        services.AddSingleton<ConnectivityEditorViewModel>(sp =>
            new ConnectivityEditorViewModel(sp.GetServices<ISettingsSection>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<ConnectivityEditorViewModel>());

        services.AddSingleton<AiEditorViewModel>(sp =>
            new AiEditorViewModel(sp.GetServices<ISettingsSection>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<AiEditorViewModel>());

        services.AddSingleton<GeneralEditorViewModel>(sp =>
            new GeneralEditorViewModel(sp.GetServices<ISettingsSection>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<GeneralEditorViewModel>());

        services.AddSingleton<IThemeTransitionService>(_ => ThemeTransitionService.ForDesktop());
        services.AddSingleton<ThemesEditorViewModel>();
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<ThemesEditorViewModel>());
    }
}