// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.UI.Common;
using Avalonia.Threading;
using ReactiveUI;
using Serilog;

namespace Aurena.UI.Editors;

// Drives the "Backups" panel under Library: the automatic-backup schedule (auto-save, like the other settings
// sections) plus manual actions over the snapshots on disk — back up now, restore, export, reveal. Everything
// that needs a window (file/folder pickers, the restore confirmation) is raised as an event for the view to
// handle, keeping this view-model testable; the view calls back into the plain methods here (TryStageRestore,
// Restart, ExportAsync) once the user has chosen. A restore is only staged — it is applied on the next launch.
internal sealed class BackupSettingsViewModel : ViewModelBase
{
    public const int MinFrequencyDays = 1;
    public const int MaxFrequencyDays = 365;
    public const int MinRetentionCount = 0;
    public const int MaxRetentionCount = 100;

    private readonly IDatabaseBackupService _backups;
    private readonly bool _loaded;
    private readonly IMemoryMessageBus _messageBus;
    private readonly IAppRestartService _restart;

    public BackupSettingsViewModel() : this(
        DesignStubs.BackupService, DesignStubs.RestartService, DesignStubs.MessageBus, new BackupSettings(),
        Dispatcher.UIThread)
    {
    }

    public BackupSettingsViewModel(
        IDatabaseBackupService backups,
        IAppRestartService restart,
        IMemoryMessageBus messageBus,
        BackupSettings settings,
        IDispatcher dispatcher) : base(dispatcher)
    {
        _backups = backups;
        _restart = restart;
        _messageBus = messageBus;

        AutomaticBackupsEnabled = settings.AutomaticBackupsEnabled;
        FrequencyDays = settings.FrequencyDays;
        RetentionCount = settings.RetentionCount;
        _loaded = true;

        BackupNowCommand = ReactiveCommand.CreateFromTask(BackupNowAsync);
        RestoreFromFileCommand = ReactiveCommand.CreateFromTask(
            () => RestoreFromFileRequested?.Invoke() ?? Task.CompletedTask);

        RefreshBackups();
    }

    public ObservableCollection<BackupItemViewModel> Backups { get; } = [];

    public ReactiveCommand<Unit, Unit> BackupNowCommand { get; }
    public ReactiveCommand<Unit, Unit> RestoreFromFileCommand { get; }

    public bool AutomaticBackupsEnabled
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, value);
            Persist();
        }
    }

    public int FrequencyDays
    {
        get;
        set
        {
            var clamped = Math.Clamp(value, MinFrequencyDays, MaxFrequencyDays);
            if (field == clamped)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, clamped);
            Persist();
        }
    } = 1;

    public int RetentionCount
    {
        get;
        set
        {
            var clamped = Math.Clamp(value, MinRetentionCount, MaxRetentionCount);
            if (field == clamped)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref field, clamped);
            Persist();
        }
    } = 10;

    public bool IsBusy
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public string Status
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool HasBackups => Backups.Count > 0;

    // Raised for the view to service with a window (pickers / the confirm dialog); the view calls the plain
    // methods below once the user has chosen. Null when no view is attached (design time / tests). Reveal needs
    // no window, so it is handled here directly rather than as an event.
    public event Func<Task>? RestoreFromFileRequested;
    public event Func<BackupFileInfo, Task>? RestoreRequested;
    public event Func<BackupFileInfo, Task>? ExportRequested;

    // Reloads the on-disk list into the bound collection. Called after any action that changes what is on disk.
    public void RefreshBackups()
    {
        Backups.Clear();
        foreach (var backup in _backups.ListBackups())
        {
            Backups.Add(new BackupItemViewModel(backup, RaiseRestore, RaiseExport, RaiseReveal));
        }

        this.RaisePropertyChanged(nameof(HasBackups));
    }

    // Validates and stages the chosen file for restore-on-next-launch. Returns whether staging succeeded, so the
    // view only offers to restart when there is actually something staged; a rejected file leaves a message.
    public bool TryStageRestore(string path)
    {
        try
        {
            _backups.StageRestore(path);
            Status = "Restore staged — it will be applied when Aurena restarts.";
            return true;
        }
        catch (BackupRestoreException ex)
        {
            // Our own sentence, written for the reader — the file is not a backup, or it failed its
            // integrity check. Shown as it stands; FriendlyError is for the exceptions we did not write.
            Status = ex.Message;
            return false;
        }
        catch (Exception ex)
        {
            Status = $"The restore could not be staged. {FriendlyError.Describe(ex)}";
            Log.Logger.Error(ex, "Staging a restore from {Path} failed", path);
            return false;
        }
    }

    public void Restart() => _restart.Restart();

    private Task RaiseRestore(BackupFileInfo info) => RestoreRequested?.Invoke(info) ?? Task.CompletedTask;

    private Task RaiseExport(BackupFileInfo info) => ExportRequested?.Invoke(info) ?? Task.CompletedTask;

    // Opens the backups folder in the OS file manager — no window needed, so it stays in the view-model.
    private void RaiseReveal(BackupFileInfo info)
    {
        if (Path.GetDirectoryName(info.Path) is { Length: > 0 } folder)
        {
            FileUtilities.OpenFolder(folder);
        }
    }

    public async Task ExportAsync(BackupFileInfo info, string destinationPath)
    {
        try
        {
            await _backups.ExportBackupAsync(info.Path, destinationPath);
            Status = "Backup exported.";
        }
        catch (Exception ex)
        {
            Status = $"The backup could not be exported. {FriendlyError.Describe(ex)}";
            Log.Logger.Error(ex, "Exporting backup {Path} to {Destination} failed", info.Path, destinationPath);
        }
    }

    private async Task BackupNowAsync()
    {
        IsBusy = true;
        Status = "Creating backup…";
        try
        {
            await _backups.CreateBackupAsync();
            _backups.PruneBackups(RetentionCount);
            RefreshBackups();
            Status = "Backup created.";
        }
        catch (Exception ex)
        {
            Status = $"The backup could not be created. {FriendlyError.Describe(ex)}";
            Log.Logger.Error(ex, "Creating a backup failed");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Persist()
    {
        if (!_loaded)
        {
            return;
        }

        _messageBus.Publish(new BackupSettingsChangedEvent(AutomaticBackupsEnabled, FrequencyDays, RetentionCount));
    }
}