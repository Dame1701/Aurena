// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Playback;
using Aurena.Core.Reconciliation;
using Aurena.Core.Services;
using Aurena.Core.TrackIndex;
using Aurena.Infrastructure.Data.Reconciliation;
using Aurena.Infrastructure.Data.Repository;
using Aurena.Infrastructure.Data.Services;
using Aurena.Infrastructure.Data.TrackIndex;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aurena.Infrastructure.Data;

// Registers the kernel data module: the AurenaContext (MediaPools, ratings, the reconciliation queue)
// and the services over it. The context and its services are internal to Aurena.Infrastructure; the host
// opts in by calling AddAurenaData() and only ever touches the public service interfaces.
public static class AurenaDataServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public void AddAurenaData()
        {
            services
                .AddSingleton(new JsonSerializerOptions
                {
                    PropertyNameCaseInsensitive = true
                })
                .AddHttpClient()
                .AddDbContext<AurenaContext>()
                .AddUnitOfWork<AurenaContext>()
                .AddDatabaseMigrator<AurenaContext>()
                // Runs every module's schema migration before any module's data work starts.
                .AddSchemaMigrations()
                .AddScoped<IMediaPoolRepository, MediaPoolRepository>()
                .AddSingleton<IMediaPoolService, MediaPoolService>()
                .AddSingleton<IPoolStorage, FileSystemPoolStorage>()
                .AddSingleton<IDatabaseBackupService>(sp => new DatabaseBackupService(
                    AurenaPaths.DatabasePath, AurenaPaths.BackupsDirectory, AurenaPaths.PendingRestorePath,
                    sp.GetRequiredService<ILogger<DatabaseBackupService>>()))
                .AddSingleton<IRatingService, RatingService>()
                .AddSingleton<IFavouriteService, FavouriteService>()
                .AddSingleton<ILoudnessService, LoudnessService>()
                .AddSingleton<IPlayQueueStore, PlayQueueStore>()
                .AddSingleton<IRemotePlayQueueStore, RemotePlayQueueStore>()
                // The track-facet read model: write seam (ITrackIndex) for suppliers, read seam
                // (ITrackFacetReader) for the smart-playlist engine, and the play-history recorder.
                .AddSingleton<ITrackIndex, TrackIndexService>()
                .AddSingleton<ITrackFacetReader, TrackFacetReader>()
                .AddSingleton<PlaybackHistoryRecorder>()
                .AddHostedService(sp => sp.GetRequiredService<PlaybackHistoryRecorder>())
                .AddSingleton<IReconciliationQueue, ReconciliationQueue>()
                .AddSingleton<ReconciliationProcessor>()
                .AddHostedService(sp => sp.GetRequiredService<ReconciliationProcessor>())
                // Sweeps host-owned per-track metadata (ratings/favourites/loudness) whose track is gone,
                // enqueued on every track removal and drained by the processor above (retry + recovery).
                .AddSingleton<IReconciliationHandler, OrphanTrackMetadataReconciliationHandler>()
                .AddHostedService<OrphanMetadataSweepTrigger>()
                .AddHostedService<MediaPoolServiceInitializer>()
                .AddHostedService<DefaultMediaPoolSeeder>()
                // Runs after the pool cache is primed (above): mounts network pools and sets their live location.
                .AddHostedService<MediaPoolMountCoordinator>()
                .AddHostedService<RatingServiceInitializer>()
                .AddHostedService<FavouriteServiceInitializer>()
                .AddHostedService<LoudnessServiceInitializer>();

            // Network-share mounting is platform-specific, selected like IDiscService. Each desktop OS has its
            // own mounter; anything else gets the null (unsupported) impl, so a network pool simply stays
            // offline there rather than any caller having to branch on platform.
            if (OperatingSystem.IsMacOS())
            {
                services.AddSingleton<IShareMounter, MacShareMounter>();
            }
            else if (OperatingSystem.IsWindows())
            {
                services.AddSingleton<IShareMounter, WindowsShareMounter>();
            }
            else if (OperatingSystem.IsLinux())
            {
                services.AddSingleton<IShareMounter, LinuxShareMounter>();
            }
            else
            {
                services.AddSingleton<IShareMounter, NullShareMounter>();
            }

            // Deleting user content (album files, podcast downloads) goes through FileRemover, which consults
            // the user's "move deleted files to the Trash" preference and, when on, hands off to the OS trash.
            // The trash mechanism is platform-specific, selected like IShareMounter above.
            if (OperatingSystem.IsMacOS())
            {
                services.AddSingleton<ITrashService, MacTrashService>();
            }
            else if (OperatingSystem.IsWindows())
            {
                services.AddSingleton<ITrashService, WindowsTrashService>();
            }
            else if (OperatingSystem.IsLinux())
            {
                services.AddSingleton<ITrashService, LinuxTrashService>();
            }
            else
            {
                services.AddSingleton<ITrashService, NullTrashService>();
            }

            services.AddSingleton<IFileRemover, FileRemover>();

            // Deleting a whole collection goes through FolderContentRemover, which removes only the files the
            // collection owns (unless the user asked for the whole folder) so a folder shared with another
            // plugin's media, or with the user's own files, survives the delete. It removes via IFileRemover
            // above, so the Trash preference applies to every file it takes.
            services.AddSingleton<IFolderContentRemover, FolderContentRemover>();
        }
    }
}