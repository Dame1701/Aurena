// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive.Disposables;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;

namespace Aurena.UI.Editors;

internal static class DesignStubs
{
    internal static readonly IMemoryMessageBus MessageBus = new NullMessageBus();
    internal static readonly IEmailService EmailService = new NullEmailService();
    internal static readonly IDatabaseBackupService BackupService = new NullBackupService();
    internal static readonly IAppRestartService RestartService = new NullRestartService();

    private sealed class NullMessageBus : IMemoryMessageBus
    {
        public IDisposable Subscribe<T>(Action<T> handler)
            => Disposable.Empty;

        public IDisposable SubscribeAsync<T>(Func<T, Task> handler)
            => Disposable.Empty;

        public void Publish<T>(T domainEvent) where T : class
        {
        }

        public void PublishSync<T>(T domainEvent) where T : class
        {
        }
    }

    private sealed class NullEmailService : IEmailService
    {
        public bool IsConfigured => false;

        public Task<bool> SendAsync(string to, string subject, string body, string? attachmentPath = null,
            CancellationToken ct = default)
            => Task.FromResult(false);
    }

    private sealed class NullBackupService : IDatabaseBackupService
    {
        public Task<BackupFileInfo> CreateBackupAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new BackupFileInfo(string.Empty, DateTimeOffset.UtcNow, 0));

        public IReadOnlyList<BackupFileInfo> ListBackups() => [];

        public int PruneBackups(int keepCount) => 0;

        public Task ExportBackupAsync(
            string backupPath, string destinationPath, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public void StageRestore(string backupPath)
        {
        }
    }

    private sealed class NullRestartService : IAppRestartService
    {
        public void Restart()
        {
        }
    }
}