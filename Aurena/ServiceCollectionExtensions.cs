// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.Remote;
using Aurena.Core.Services;
using Aurena.Extensibility;
using Aurena.Hosts.Backup;
using Aurena.Hosts.Library;
using Aurena.Hosts.Scan;
using Aurena.Hosts.Workflows;
using Aurena.Infrastructure.Services;
using Aurena.Onboarding;
using Aurena.OsIntegration;
using Aurena.Skins;
using Aurena.Themes;
using Aurena.UI;
using Aurena.UI.Common;
using Aurena.UI.Editors;
using Aurena.UI.TrackList;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena;

public static class ServiceCollectionExtensions
{
    public static void AddUiServices(this IServiceCollection services)
    {
        services.AddTrackContextActions();
        services.AddSingleton<IDispatcher>(Dispatcher.UIThread);
        services.AddSingleton<IAccentColourService, AppAccentColourService>();
        services.AddSingleton<IAccentColourResolver, AppAccentColourResolver>();
        services.AddSingleton<ISkinService, SkinService>();
        services.AddSingleton<ISkinImporter>(sp => new SkinImporter(
            AurenaPaths.SkinsDirectory,
            Path.Combine(AurenaPaths.DataDirectory, "skins-import-tmp"),
            sp.GetRequiredService<ILogger<SkinImporter>>()));
        services.AddSingleton<IThemeTransitionService, ThemeTransitionService>();
        // The one badge store: aggregates every plugin's IBadgeCatalogContributor so a file type reads
        // identically wherever it appears, and a badge filter can enumerate the whole vocabulary.
        services.AddSingleton<IBadgeRegistry, BadgeRegistry>();
    }

    public static void AddViewModels(this IServiceCollection services)
    {
        // The one answer to "may anything alter the samples?", shared by every control that works by
        // altering them — the fader, and the strip's account of the stages. Registered ahead of them
        // because they take it; see IAudioProcessingAvailability for why it is named for the capability
        // rather than for the mode that withdraws it.
        services.AddSingleton<AudioProcessingAvailability>();
        services.AddSingleton<IAudioProcessingAvailability>(
            sp => sp.GetRequiredService<AudioProcessingAvailability>());

        services.AddSingleton<MainWindowViewModel>();
        services.AddSingleton<PlayQueueViewModel>();
        services.AddSingleton<PlayerTransportViewModel>();
        // The mini player. Its IAssistantAgent dependency is optional (default null) — resolved only when
        // the Assistant plugin registered one, otherwise the mini player is transport-only.
        services.AddSingleton<MiniPlayerViewModel>();
        services.AddSingleton<PlaybackWarningViewModel>();
        services.AddSingleton<SignalChainViewModel>();
        services.AddSingleton<VuMeterViewModel>();
        services.AddSingleton<EditorsHostViewModel>();
        services.AddSingleton<GlobalSearchViewModel>();
        services.AddSingleton<MediaPluginsHostViewModel>();

        // The unified Scan tab: a host-owned MediaPluginViewModel (so it appears as a top-level tab)
        // that drives every plugin's scan through one shared directory walk.
        services.AddSingleton<MediaScanCoordinator>();
        // The scan-pool node drives the walk through this seam (so the scan gains recovery + Workflows-tab
        // visibility); the node itself is discovered by the engine at boot by reflection.
        services.AddSingleton<IMediaScanCoordinator>(sp => sp.GetRequiredService<MediaScanCoordinator>());
        // Runs the deferred scan when a network pool comes back online (mounter → reachability event).
        services.AddHostedService<DeferredPoolScanTrigger>();
        services.AddSingleton<IPoolAudioProbe, FileSystemPoolAudioProbe>();
        services.AddSingleton<ScanHubViewModel>();
        services.AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<ScanHubViewModel>());

        // The Workflows tab: another host-owned MediaPluginViewModel that observes the workflow engine's
        // status stream and reads its finished history back from the engine (docs/workflow-engine-plan.md §12.5).
        services.AddPluginSettings<WorkflowsSettings>(WorkflowsSettings.SectionName);
        services.AddSettingsPersistence<WorkflowsSettingsChangedEvent>(
            WorkflowsSettings.SectionName, (e, s) => s["MaxRecent"] = e.MaxRecent);
        services.AddSettingsPersistence<WorkflowsDisplaySettingsChangedEvent>(
            WorkflowsSettings.SectionName, (e, s) => s["NodesFillRow"] = e.NodesFillRow);
        services.AddSingleton<WorkflowsHubViewModel>();
        services.AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<WorkflowsHubViewModel>());
        services.AddSingleton<WorkflowsSettingsViewModel>();
        services.AddSingleton<ISettingsSection>(sp => sp.GetRequiredService<WorkflowsSettingsViewModel>());

        // Media Scan concurrency: the live singleton the workflow engine's LoudnessGroupMeasurer reads, kept
        // current by MediaScanSettingsCoordinator (eagerly activated at startup) and persisted on edit.
        services.AddPluginSettings<MediaScanSettings>(MediaScanSettings.SectionName);
        services.AddSettingsPersistence<MediaScanSettingsChangedEvent>(
            MediaScanSettings.SectionName,
            (e, s) =>
            {
                s["ConcurrencyMode"] = e.ConcurrencyMode.ToString();
                s["ManualConcurrency"] = e.ManualConcurrency;
            });
        services.AddSingleton<MediaScanSettingsCoordinator>();

        // Automatic database backups: the live settings singleton (kept current by BackupSettingsCoordinator,
        // eagerly activated at startup) drives AutomaticBackupService's cadence. Restore relaunches the app
        // through IAppRestartService so the swap runs in a clean process.
        services.AddPluginSettings<BackupSettings>(BackupSettings.SectionName);
        services.AddSettingsPersistence<BackupSettingsChangedEvent>(
            BackupSettings.SectionName,
            (e, s) =>
            {
                s["AutomaticBackupsEnabled"] = e.AutomaticBackupsEnabled;
                s["FrequencyDays"] = e.FrequencyDays;
                s["RetentionCount"] = e.RetentionCount;
            });
        services.AddSingleton<BackupSettingsCoordinator>();
        services.AddHostedService<AutomaticBackupService>();
        services.AddSingleton<IAppRestartService, AppRestartService>();

        // First-run onboarding: the live one-shot flag the wizard's trigger reads, kept current by
        // OnboardingCompletionCoordinator (eagerly activated at startup) and persisted whenever it flips.
        services.AddPluginSettings<OnboardingSettings>(OnboardingSettings.SectionName);
        services.AddSettingsPersistence<OnboardingSettingsChangedEvent>(
            OnboardingSettings.SectionName,
            (e, s) => s["Completed"] = e.Completed);
        services.AddSingleton<OnboardingCompletionCoordinator>();
        // The first-run trigger the shell calls once the main window is shown; it offers the tour only on a
        // genuine first run (no pools, not kiosk/test/disabled) and publishes StartOnboardingRequestedEvent.
        services.AddSingleton<OnboardingCoordinator>();
        // The tour overlay, contributed as a shell overlay (like the kiosk controls) now that its view +
        // DataTemplate exist. It stays inert until the trigger fires; plugins contribute IOnboardingStep
        // entries for their own tabs.
        services.AddSingleton<OnboardingOverlayViewModel>();
        services.AddSingleton<IShellOverlay>(sp => sp.GetRequiredService<OnboardingOverlayViewModel>());

        // "Move deleted files to the Trash": the live singleton FileRemover reads on every album/podcast delete,
        // kept current by DeletionSettingsCoordinator (eagerly activated at startup) and persisted on toggle.
        services.AddPluginSettings<DeletionSettings>(DeletionSettings.SectionName);
        services.AddSettingsPersistence<DeletionSettingsChangedEvent>(
            DeletionSettings.SectionName, (e, s) => s["MoveDeletedFilesToTrash"] = e.MoveDeletedFilesToTrash);
        services.AddSingleton<DeletionSettingsCoordinator>();

        // What Aurena hands to the operating system it is running on: its now-playing surface (and with it
        // the media keys) and the sleep hold, behind two platform-selected seams with only their null arms
        // wired so far. See Aurena/OsIntegration.
        services.AddOsIntegration();
    }
}