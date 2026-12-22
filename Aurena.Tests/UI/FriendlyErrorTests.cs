// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Net.Http;
using System.Net.Sockets;
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// The one place a caught exception becomes something a listener can read. The property under test is not
// the exact wording but that the sentence is ours: no framework text reaches the screen, wrappers are
// looked through, and the arms that overlap by inheritance resolve to the more specific one.
public sealed class FriendlyErrorTests
{
    [Fact]
    public void ADeniedPath_BlamesPermissions_NotTheFrameworkSentence()
    {
        var described = FriendlyError.Describe(
            new UnauthorizedAccessException("Access to the path '/Volumes/NAS/Music' is denied."));

        Assert.Contains("permissions", described, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/Volumes/NAS/Music", described);
    }

    [Fact]
    public void AFaultedTaskWrapper_DescribesTheFaultInsideIt()
    {
        // A faulted Task arrives as "One or more errors occurred. (…)", which describes the wrapping
        // rather than the failure — the reason the sentence has to come from the inner exception.
        var wrapped = new AggregateException(new UnauthorizedAccessException("denied"));

        Assert.Equal(FriendlyError.Describe(new UnauthorizedAccessException("denied")),
            FriendlyError.Describe(wrapped));
    }

    [Fact]
    public void ARequestThatRanOutOfTime_IsNotReportedAsOneTheUserStopped()
    {
        // HttpClient reports its own timeout as a cancellation with a TimeoutException inside, and
        // TaskCanceledException derives from OperationCanceledException — so the arms overlap and only
        // their order keeps "it took too long" from being read back as "you stopped it".
        var timedOut = FriendlyError.Describe(
            new TaskCanceledException("A task was canceled.", new TimeoutException()));
        var cancelled = FriendlyError.Describe(new OperationCanceledException());

        Assert.Contains("too long", timedOut, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(cancelled, timedOut);
    }

    [Fact]
    public void AShareThatHasGoneAway_IsSeparatedFromAFileThatWillNotOpen()
    {
        // DriveNotFoundException derives from IOException; an unplugged NAS and a locked file are not the
        // same problem and must not read as the same sentence.
        Assert.NotEqual(
            FriendlyError.Describe(new IOException("The process cannot access the file")),
            FriendlyError.Describe(new DriveNotFoundException()));
    }

    [Theory]
    [InlineData(typeof(HttpRequestException))]
    [InlineData(typeof(SocketException))]
    public void AnUnreachableServer_SaysSo(Type exceptionType)
    {
        var ex = (Exception)Activator.CreateInstance(exceptionType)!;

        Assert.Contains("could not be reached", FriendlyError.Describe(ex));
    }

    [Fact]
    public void AFullDisk_IsNamedRatherThanReadingAsALockedFile()
    {
        // The platform reports it as an ordinary IOException carrying its own code — 28 (ENOSPC) on
        // macOS and Linux — so without the check it would read as "it may be open in another program",
        // which is both wrong and unactionable for the rip or export that just filled the disk.
        var described = FriendlyError.Describe(new IOException("No space left on device", 28));

        Assert.Contains("no room left on the disk", described, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnExceptionWeHaveNoSentenceFor_FallsBackRatherThanLeakingItsMessage()
    {
        var described = FriendlyError.Describe(
            new InvalidProgramException("Common Language Runtime detected an invalid program."));

        Assert.Equal(FriendlyError.Unknown, described);
    }
}
