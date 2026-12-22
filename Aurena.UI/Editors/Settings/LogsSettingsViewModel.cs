// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.Core;
using Avalonia.Threading;
using ReactiveUI;

namespace Aurena.UI.Editors;

// One button: open the folder Aurena writes its logs to. It exists because the app now answers a failure
// with a plain sentence and sends the detail to the log — which was only useful to a developer sitting at
// the machine, since nothing in the app said where the log was. This is the other half of that trade.
//
// Deliberately the folder rather than the newest file: the sink rolls daily, a crash is usually read next
// to the run before it, and a folder is what someone attaches to an email.
internal sealed class LogsSettingsViewModel : ViewModelBase
{
    // Designer constructor
    public LogsSettingsViewModel() : this(Dispatcher.UIThread)
    {
    }

    public LogsSettingsViewModel(IDispatcher dispatcher) : base(dispatcher)
        => OpenLogFolderCommand = ReactiveCommand.Create(OpenLogFolder);

    public ReactiveCommand<Unit, Unit> OpenLogFolderCommand { get; }

    /// <summary>Where the logs are, shown in the button's tooltip so the path can be read without opening it.</summary>
    public string LogDirectory => AurenaPaths.LogDirectory;

    private static void OpenLogFolder()
    {
        // The sink creates the folder on its first write, so on a run that has logged nothing yet the path
        // may not exist — handing a file manager a missing folder is an error dialog, not an empty window.
        Directory.CreateDirectory(AurenaPaths.LogDirectory);
        FileUtilities.OpenFolder(AurenaPaths.LogDirectory);
    }
}
