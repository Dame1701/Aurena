// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System;
using System.Windows.Input;
using Aurena.UI.Behaviors;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Xunit;

namespace Aurena.Tests.UI;

public class DoubleClickedBehaviorTests
{
    // Regression guard for the retro "phantom advance" bug (docs/bug-log.md, 2026-08-10): when an element's
    // bound Command changes from one non-null command to another — e.g. a track list view is reused and its
    // DataContext repointed to another collection's VM — the behaviour must not stack a second DoubleTapped
    // subscription. Before the fix it added a handler without removing the old one, so a single physical
    // double-click executed the current command twice (and, across a session, N times).
    [Fact]
    public void CommandChangedToAnotherCommand_StillExecutesOncePerDoubleTap()
    {
        var element = new Border();
        var firstCommand = new CountingCommand();
        var secondCommand = new CountingCommand();

        // First bind, then repoint to a different command (the DataContext-swap the leak fed on).
        DoubleClickedBehavior.SetCommand(element, firstCommand);
        DoubleClickedBehavior.SetCommand(element, secondCommand);

        element.RaiseEvent(new TappedEventArgs(InputElement.DoubleTappedEvent, null));

        // The stale command must never fire, and the live one must fire exactly once — not once per
        // accumulated handler.
        Assert.Equal(0, firstCommand.ExecuteCount);
        Assert.Equal(1, secondCommand.ExecuteCount);
    }

    private sealed class CountingCommand : ICommand
    {
        public int ExecuteCount { get; private set; }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => ExecuteCount++;

        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }
    }
}
