// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Onboarding;
using Avalonia.Controls;

namespace Aurena.Tests.UI;

// The onboarding anchor registry: setting the attached AnchorKey registers a control the overlay can Resolve
// to spotlight, changing/clearing the key moves or drops the mapping, and a stale key resolves to null. (The
// detach-from-visual-tree cleanup needs a live visual tree and is covered by the phase 6/7 manual verify.)
public sealed class OnboardingAnchorsTests
{
    [Fact]
    public void SettingAnchorKey_RegistersControlUnderThatKey()
    {
        var control = new Border();

        OnboardingAnchors.SetAnchorKey(control, "albums");

        Assert.Same(control, OnboardingAnchors.Resolve("albums"));
    }

    [Fact]
    public void UnknownKey_ResolvesToNull()
    {
        Assert.Null(OnboardingAnchors.Resolve("nothing-here"));
    }

    [Fact]
    public void ChangingKey_MovesTheMapping_AndOldKeyResolvesNull()
    {
        var control = new Border();

        OnboardingAnchors.SetAnchorKey(control, "old-key");
        OnboardingAnchors.SetAnchorKey(control, "new-key");

        Assert.Null(OnboardingAnchors.Resolve("old-key"));
        Assert.Same(control, OnboardingAnchors.Resolve("new-key"));
    }

    [Fact]
    public void ClearingKey_UnregistersTheControl()
    {
        var control = new Border();

        OnboardingAnchors.SetAnchorKey(control, "clear-me");
        OnboardingAnchors.SetAnchorKey(control, null);

        Assert.Null(OnboardingAnchors.Resolve("clear-me"));
    }

    [Fact]
    public void ReKeyingOneControl_DoesNotEvictAnotherThatClaimedItsOldKey()
    {
        var first = new Border();
        var second = new Border();

        // first takes "shared", then second takes it over; first then moves to its own key. The re-key of
        // first must not drop second's claim on "shared".
        OnboardingAnchors.SetAnchorKey(first, "shared");
        OnboardingAnchors.SetAnchorKey(second, "shared");
        OnboardingAnchors.SetAnchorKey(first, "first-only");

        Assert.Same(second, OnboardingAnchors.Resolve("shared"));
        Assert.Same(first, OnboardingAnchors.Resolve("first-only"));
    }
}