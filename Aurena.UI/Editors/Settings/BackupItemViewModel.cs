// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.Core.Services;
using ReactiveUI;

namespace Aurena.UI.Editors;

// One row in the Backups list: the snapshot's file formatted for display, plus its own Restore / Export / Reveal
// commands. Those commands call back into the parent BackupSettingsViewModel (which owns the window-level work —
// the confirm dialog and pickers), so each row acts on itself without the view needing ancestor-command binding.
internal sealed class BackupItemViewModel : ViewModelBase
{
    public BackupItemViewModel(
        BackupFileInfo info,
        Func<BackupFileInfo, Task> onRestore,
        Func<BackupFileInfo, Task> onExport,
        Action<BackupFileInfo> onReveal)
    {
        Info = info;
        FileName = Path.GetFileName(info.Path);
        // Local time — the file name stores UTC, but the user reads this against their own clock.
        CreatedText = info.CreatedUtc.ToLocalTime().ToString("g");
        SizeText = FormatSize(info.SizeBytes);

        RestoreCommand = ReactiveCommand.CreateFromTask(() => onRestore(info));
        ExportCommand = ReactiveCommand.CreateFromTask(() => onExport(info));
        RevealCommand = ReactiveCommand.Create(() => onReveal(info));
    }

    public BackupFileInfo Info { get; }
    public string FileName { get; }
    public string CreatedText { get; }
    public string SizeText { get; }

    public ReactiveCommand<Unit, Unit> RestoreCommand { get; }
    public ReactiveCommand<Unit, Unit> ExportCommand { get; }
    public ReactiveCommand<Unit, Unit> RevealCommand { get; }

    private static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        double size = bytes;
        var unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return unit == 0 ? $"{bytes} {units[unit]}" : $"{size:0.#} {units[unit]}";
    }
}